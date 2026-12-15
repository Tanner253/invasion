// verify.mjs - the verifier worker. Takes pending runs from the server, replays each in a real
// headless Chrome on the exact build the ticket named, and posts what the clean replay produced.
// One run at a time. Talks Chrome DevTools Protocol over the global WebSocket: no puppeteer.
//
//   node Server/verify.mjs          (environment: see README.md)

import { spawn } from 'node:child_process';
import { createServer } from 'node:net';
import { existsSync, mkdtempSync, rmSync, readdirSync, statSync } from 'node:fs';
import { rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { normHash, INT_MAX, WAVE_MAX, SCORE_MAX } from './checks.mjs';
import { createKeeper } from './keeper.mjs';

export const LOAD_TIMEOUT_MS = 180000;        // the real build is about 70 MB
export const BUDGET_MS = 20 * 60 * 1000;      // wall clock for one replay when the server names none (it does: by the run's ticks)
export const POLL_MS = 5000;                  // pause when the queue is empty
const WAVES_MAX = 100000;
const PROFILE_PREFIX = 'horde-verify-';

const sleep = ms => new Promise(r => setTimeout(r, ms));
// The same, for the losing side of a race: it does not keep the process alive once the race is over.
const guard = ms => new Promise(r => setTimeout(r, ms).unref());

// The worker cannot work at all (no Chrome, the server refuses it). No run is taken and nothing is posted.
export class InfraError extends Error {}
// This one run could not be judged: no build to load, no answer in time, a crash, a dialog, an answer
// that is no result. Posted as { judged: false }: nobody gets a strike, the server counts the attempt
// and parks the run for the admin after a few.
export class Unjudged extends Error {}
class CdpError extends Unjudged {}            // Chrome's own answer to one call

// ---- finding and starting Chrome ----

export function findChrome(env = process.env) {
  if (env.HORDE_CHROME) return existsSync(env.HORDE_CHROME) ? env.HORDE_CHROME : null;
  const places = [
    'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
    'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
    env.LOCALAPPDATA ? join(env.LOCALAPPDATA, 'Google', 'Chrome', 'Application', 'chrome.exe') : null,
    '/usr/bin/google-chrome', '/usr/bin/google-chrome-stable', '/usr/bin/chromium', '/usr/bin/chromium-browser', '/snap/bin/chromium',
    '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome', '/Applications/Chromium.app/Contents/MacOS/Chromium',
  ];
  return places.find(p => p && existsSync(p)) || null;
}

function freePort() {
  return new Promise((ok, fail) => {
    const s = createServer();
    s.once('error', fail);
    s.listen(0, '127.0.0.1', () => { const { port } = s.address(); s.close(() => ok(port)); });
  });
}

// Profiles left behind by a verifier that was killed hard (older than a day) are removed at the next start.
function clearOldProfiles() {
  try {
    for (const name of readdirSync(tmpdir())) {
      if (!name.startsWith(PROFILE_PREFIX)) continue;
      const dir = join(tmpdir(), name);
      try { if (Date.now() - statSync(dir).mtimeMs > 86400000) rmSync(dir, { recursive: true, force: true }); } catch { /* in use */ }
    }
  } catch { /* no temp dir listing: nothing to clear */ }
}

// Does a DevTools endpoint answer on this port?
async function answers(port) {
  try {
    const r = await fetch(`http://127.0.0.1:${port}/json/version`, { signal: AbortSignal.timeout(3000) });
    await r.arrayBuffer();
    return r.ok;
  } catch { return false; }
}

// Start a headless Chrome with a throwaway profile. software = true forces SwiftShader for WebGL.
export async function launchChrome(chrome, { software = false } = {}) {
  clearOldProfiles();
  const port = await freePort();
  const profile = mkdtempSync(join(tmpdir(), PROFILE_PREFIX));
  const args = [
    '--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`,
    '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--disable-sync', '--mute-audio',
    '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows',
    '--window-size=960,540',
    ...(software ? ['--enable-unsafe-swiftshader', '--use-angle=swiftshader'] : []),
    'about:blank',
  ];
  const child = spawn(chrome, args, { stdio: 'ignore' });
  // Chrome goes when this process goes (not when it is killed hard: then a headless Chrome stays behind).
  const onExit = () => { try { child.kill(); } catch { /* already gone */ } };
  process.once('exit', onExit);
  let exited = false;
  const gone = new Promise(r => { child.once('exit', r); child.once('error', r); });
  // The profile is removed once, when Chrome has gone: on close(), and also when it dies by itself.
  // Chrome's child processes hold it a while longer (ten seconds on a busy Windows machine), so this
  // tries for half a minute without blocking; after that it is left to clearOldProfiles.
  let cleaning = null;
  const cleanup = () => cleaning ??= (async () => {
    process.removeListener('exit', onExit);
    for (let i = 0; i < 150; i++) {
      try { await rm(profile, { recursive: true, force: true }); return; } catch { await sleep(200); }
    }
  })();
  gone.then(() => { exited = true; return cleanup(); });
  // Kill Chrome. The promise resolves when its profile is gone too; nobody has to wait for that.
  const close = async () => {
    if (!exited) { try { child.kill(); } catch { /* already gone */ } await Promise.race([gone, guard(5000)]); }
    await cleanup();
  };
  // Wait for the DevTools endpoint (about four seconds on this machine).
  for (let i = 0; i < 150 && !exited; i++) {
    if (await answers(port)) return { port, software, close, alive: async () => !exited && await answers(port) };
    await sleep(200);
  }
  await close();
  throw new InfraError('Chrome did not start');
}

// ---- driving Chrome over CDP ----


// One CDP connection: cdp(method, params) -> result, on(listener) for events, gone rejects when it closes.
async function connect(url) {
  const ws = new WebSocket(url);
  await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = () => fail(new Unjudged('CDP socket failed')); });
  let id = 0;
  const pending = new Map(), listeners = new Set();
  let lost;
  const gone = new Promise((_, fail) => { lost = fail; });
  gone.catch(() => {});
  ws.onmessage = e => {
    const m = JSON.parse(e.data);
    if (m.id) { const p = pending.get(m.id); pending.delete(m.id); if (p) m.error ? p.fail(new CdpError('CDP: ' + m.error.message)) : p.ok(m.result); }
    else for (const l of listeners) l(m);
  };
  ws.onclose = () => {
    const err = new Unjudged('CDP socket closed');
    for (const p of pending.values()) p.fail(err);
    pending.clear();
    lost(err);
  };
  const cdp = (method, params = {}) => new Promise((ok, fail) => {
    const i = ++id;
    pending.set(i, { ok, fail });
    try { ws.send(JSON.stringify({ id: i, method, params })); } catch { pending.delete(i); fail(new Unjudged('CDP socket closed')); }
  });
  return { cdp, on: l => listeners.add(l), gone, close: () => { try { ws.close(); } catch { /* already closed */ } } };
}

// A tab in a browser context of its own: its localStorage, IndexedDB, caches and cookies start empty
// and are deleted with it, so nothing one replay leaves behind is there for the next.
async function openPage(port) {
  let browser, context = null, page = null;
  try {
    const version = await (await fetch(`http://127.0.0.1:${port}/json/version`, { signal: AbortSignal.timeout(5000) })).json();
    browser = await connect(version.webSocketDebuggerUrl);
  } catch (e) { throw e instanceof Unjudged ? e : new Unjudged('Chrome does not answer: ' + e.message); }
  const close = async () => {
    if (page) page.close();
    // A Chrome too busy to answer this is killed by the worker, and the context goes with it.
    if (context) await Promise.race([browser.cdp('Target.disposeBrowserContext', { browserContextId: context }).catch(() => {}), guard(3000)]);
    browser.close();
  };
  try {
    context = (await browser.cdp('Target.createBrowserContext', { disposeOnDetach: true })).browserContextId;
    const { targetId } = await browser.cdp('Target.createTarget', { url: 'about:blank', browserContextId: context });
    page = await connect(`ws://127.0.0.1:${port}/devtools/page/${targetId}`);
  } catch (e) { await close(); throw e; }
  // Evaluate in the page; returns { value } or { threw: text }.
  const evaluate = async expression => {
    const r = await page.cdp('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
    if (r.exceptionDetails) return { threw: String(r.exceptionDetails.exception?.description || r.exceptionDetails.text).slice(0, 500) };
    return { value: r.result?.value };
  };
  return { cdp: page.cdp, evaluate, on: page.on, gone: page.gone, close };
}

// Does this Chrome give a page a WebGL context?
async function hasWebGL(port) {
  const page = await openPage(port);
  try {
    const r = await Promise.race([guard(10000).then(() => ({})),
      page.evaluate("(() => { try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch (e) { return false; } })()")]);
    return r.value === true;
  } finally { await page.close(); }
}

// Hardware WebGL when the machine has it, SwiftShader when not. mode: 'auto' | 'hardware' | 'software'.
export async function startChrome(chrome, mode = 'auto') {
  if (mode === 'software') return launchChrome(chrome, { software: true });
  const c = await launchChrome(chrome);
  if (mode === 'hardware') return c;
  let gl = false;
  try { gl = await hasWebGL(c.port); } catch { /* treat as none */ }
  if (gl) return c;
  await c.close();
  return launchChrome(chrome, { software: true });
}

// ---- comparing the replay with what the player reported ----

const isCount = (v, max) => Number.isSafeInteger(v) && v >= 0 && v <= max;

// The game's answer, checked for shape. Returns the result or null.
// A failed replay ({ ok: false }) needs nothing else with it. A good one must be complete and inside
// what the server takes (its ranges, its hash alphabet), or it is no result.
export function parseResult(raw) {
  let r;
  try { r = JSON.parse(raw); } catch { return null; }
  if (r === null || typeof r !== 'object' || Array.isArray(r) || typeof r.ok !== 'boolean') return null;
  if (!r.ok) {
    return { ok: false, wave: isCount(r.wave, WAVE_MAX) ? r.wave : 0, tick: isCount(r.tick, INT_MAX) ? r.tick : 0,
      score: isCount(r.score, SCORE_MAX) ? r.score : 0, hash: normHash(r.hash) ?? '', waves: [], error: typeof r.error === 'string' ? r.error.slice(0, 300) : '' };
  }
  if (!isCount(r.wave, WAVE_MAX) || !isCount(r.tick, INT_MAX) || !isCount(r.score, SCORE_MAX)) return null;
  const hash = normHash(r.hash);
  if (hash === null) return null;
  const waves = r.waves === undefined ? [] : r.waves;
  if (!Array.isArray(waves) || waves.length > WAVES_MAX) return null;
  for (const w of waves) if (w === null || typeof w !== 'object' || !isCount(w.wave, WAVE_MAX) || !isCount(w.tick, INT_MAX) || !isCount(w.score, SCORE_MAX)) return null;
  return { ok: true, wave: r.wave, tick: r.tick, score: r.score, hash, waves, error: '' };
}

// The first wave where the replay and the player's report part ways, as text; null when none do.
export function firstWaveMismatch(reported, replayed) {
  const byWave = new Map(replayed.map(w => [w.wave, w]));
  for (const r of reported) {
    const p = byWave.get(r.wave);
    if (!p) return `wave ${r.wave}: reported by the player, never reached in the replay`;
    if (String(p.hash) !== String(r.hash)) return `wave ${r.wave}: hash reported ${r.hash}, replay ${p.hash}`;
    if (p.tick !== r.tick) return `wave ${r.wave}: tick reported ${r.tick}, replay ${p.tick}`;
    if (p.score !== r.score) return `wave ${r.wave}: score reported ${r.score}, replay ${p.score}`;
  }
  return null;
}

// Replay one job in a tab of its own. Returns the verdict to post: { ok, wave, tick, score, hash, detail }.
// Throws Unjudged when there is no verdict. Never waits on the page without a deadline: the load has
// loadTimeoutMs and the replay has budgetMs, whatever the page does (busy for ever, a dialog, silence).
export async function replay(port, job, buildUrl, { budgetMs = BUDGET_MS, loadTimeoutMs = LOAD_TIMEOUT_MS } = {}) {
  const failed = (detail, r) => ({ ok: false, wave: r?.wave ?? 0, tick: r?.tick ?? 0, score: r?.score ?? 0, hash: r?.hash ?? '', detail });
  const page = await openPage(port);
  const timers = [];
  // A promise that rejects when the time is up.
  const deadline = (ms, text) => {
    const p = new Promise((_, fail) => timers.push(setTimeout(() => fail(new Unjudged(text)), ms)));
    p.catch(() => {});
    return p;
  };
  try {
    // A crash, or a dialog (the Unity loader reports its errors with alert(), which blocks the page).
    const trouble = new Promise((_, fail) => page.on(m => {
      if (m.method === 'Inspector.targetCrashed') fail(new Unjudged('the page crashed'));
      if (m.method === 'Page.javascriptDialogOpening') {
        page.cdp('Page.handleJavaScriptDialog', { accept: false }).catch(() => {});
        fail(new Unjudged('the page opened a dialog: ' + String(m.params.message).slice(0, 200)));
      }
    }));
    trouble.catch(() => {});
    const done = new Promise(ok => page.on(m => { if (m.method === 'Runtime.bindingCalled' && m.params.name === '__hordeDone') ok(m.params.payload); }));

    // ---- load: until the game offers its replay entry ----
    const loading = deadline(loadTimeoutMs, `the game did not offer hordeReplayStart within ${Math.round(loadTimeoutMs / 1000)} s`);
    const load = p => Promise.race([p, page.gone, trouble, loading]);
    await load(page.cdp('Page.enable'));
    await load(page.cdp('Runtime.enable'));
    await load(page.cdp('Runtime.addBinding', { name: '__hordeDone' }));
    const url = buildUrl.replace(/\/+$/, '') + '/index.html?replay=1&nopause=1';
    const nav = await load(page.cdp('Page.navigate', { url }));
    if (nav.errorText) throw new Unjudged(`build not reachable at ${url}: ${nav.errorText}`);
    for (;;) {
      let ready = false;
      try { ready = (await load(page.evaluate("typeof window.hordeReplayStart === 'function'"))).value === true; }
      catch (e) { if (!(e instanceof CdpError) || !/context|navigat/i.test(e.message)) throw e; }     // the page is still loading
      if (ready) break;
      await load(sleep(250));
    }
    clearTimeout(timers.pop());

    // ---- replay: the budget runs from before the game is called ----
    const budget = deadline(budgetMs, `no result within the budget of ${Math.round(budgetMs / 1000)} s`);
    const run = p => Promise.race([p, page.gone, trouble, budget]);
    // The game is called from a timer task, so this evaluate returns at once whether hordeReplayStart
    // works through the whole log before it returns or only starts it. The answer, or what the call
    // threw, comes back through the binding.
    // until: the tick the player claims the run ended at. The game stops the replay one tick past it with a failure
    // (a run still going there cannot be the one claimed), so a short claim cannot keep the worker busy for the
    // half hour of game a log may run on for. A build older than this field ignores it, and the budget still holds.
    const until = Number.isSafeInteger(job.claimed?.tick) && job.claimed.tick > 0 ? job.claimed.tick : 0;
    const payload = JSON.stringify({ seed: job.seed, rules: job.rules, log: job.log, until });
    await run(page.evaluate(`window.hordeReplayResult = function (s) { window.__hordeDone('R' + String(s)); };
      setTimeout(function () { try { window.hordeReplayStart(${JSON.stringify(payload)}); } catch (e) { window.__hordeDone('E' + String(e && e.stack || e)); } }, 0); true`));
    const raw = String(await run(done));
    if (raw[0] === 'E') return failed('the game refused the log: ' + raw.slice(1, 500));
    const r = parseResult(raw.slice(1));
    if (!r) throw new Unjudged('the game returned a result that is not in the agreed shape');
    if (!r.ok) return failed('the game reported the replay as failed' + (r.error ? ': ' + r.error : ''), r);
    const detail = firstWaveMismatch(job.waves || [], r.waves);
    return { ok: !detail, wave: r.wave, tick: r.tick, score: r.score, hash: r.hash, detail: detail || '' };
  } finally {
    for (const t of timers) clearTimeout(t);
    await page.close();
  }
}

// ---- the worker ----

// "id=url,id=url" -> { id: url }
export function parseBuildUrls(text) {
  const out = {};
  for (const part of String(text || '').split(',')) {
    const i = part.indexOf('=');
    if (i > 0) out[part.slice(0, i).trim()] = part.slice(i + 1).trim();
  }
  return out;
}

// opts: { server, token, buildUrls, chrome, gl, budgetMs, loadTimeoutMs, log }
// budgetMs overrides the budget the server names for each run; leave it unset outside tests.
export function createVerifier(opts) {
  const log = opts.log || (m => console.log('[verify] ' + m));
  const base = opts.server.replace(/\/+$/, '');
  const headers = { Authorization: `Bearer ${opts.token}`, 'Content-Type': 'application/json' };
  let chrome = null, stopped = false;
  const leaving = new Set();                         // Chromes being killed and cleaned up behind the worker's back

  // Kill the current Chrome without waiting for it: the next run starts a new one meanwhile.
  function dropChrome() {
    const c = chrome;
    chrome = null;
    if (!c) return;
    const done = c.close().catch(() => {});
    leaving.add(done);
    done.then(() => leaving.delete(done));
  }

  async function browser() {
    if (chrome && await chrome.alive()) return chrome;
    dropChrome();                                    // it died by itself: its profile and its listener go too
    const path = opts.chrome || findChrome();
    if (!path) throw new InfraError('no Chrome found: set HORDE_CHROME');
    chrome = await startChrome(path, opts.gl || 'auto');
    log(`Chrome started on port ${chrome.port}` + (chrome.software ? ' (software WebGL)' : ''));
    return chrome;
  }

  async function post(body) {
    const res = await fetch(base + '/api/verify/result', { method: 'POST', headers, body: JSON.stringify(body) });
    return { ok: res.ok, status: res.status, answer: await res.json().catch(() => ({})) };
  }

  // Take one run and deal with it. Returns 'idle' | 'verified' | 'rejected' | 'unjudged' | 'stuck'.
  // Throws InfraError when the worker itself cannot work; then no run was taken, or nothing could be posted.
  async function step() {
    const c = await browser();                       // before taking a run: a worker with no Chrome takes none
    const next = await fetch(base + '/api/verify/next', { method: 'POST', headers });
    if (next.status === 204) return 'idle';
    if (!next.ok) { await next.arrayBuffer(); throw new InfraError(`the server answered ${next.status} to verify/next`); }
    const job = await next.json();
    const t0 = Date.now();
    let result;
    try {
      const url = opts.buildUrls[job.build];
      if (!url) throw new Unjudged(`no URL for build "${job.build}" in HORDE_BUILD_URLS`);
      try {
        result = await replay(c.port, job, url, { budgetMs: opts.budgetMs ?? job.budgetMs, loadTimeoutMs: opts.loadTimeoutMs });
      } catch (e) {
        dropChrome();                                // whatever went wrong in there, the next run gets a new Chrome
        throw e;
      }
    } catch (e) {
      result = { judged: false, detail: String(e && e.message || e).slice(0, 500) };
    }
    let posted = await post({ run: job.run, ...result });
    if (!posted.ok && result.judged !== false) {
      // A verdict the server does not take is no verdict.
      result = { judged: false, detail: `the server answered ${posted.status} to the verdict` };
      posted = await post({ run: job.run, ...result });
    }
    if (!posted.ok) throw new InfraError(`the server answered ${posted.status} to verify/result for run ${job.run}`);
    const status = result.judged === false ? (posted.answer.status === 'stuck' ? 'stuck' : 'unjudged') : posted.answer.status;
    log(`run ${job.run}: ${status} in ${Date.now() - t0} ms` + (result.detail ? ` (${result.detail})` : ''));
    return status;
  }

  // Work until stop() is called.
  async function run() {
    while (!stopped) {
      let s = 'error';
      try { s = await step(); } catch (e) { log(e.message); }
      if (s !== 'verified' && s !== 'rejected') await sleep(opts.pollMs ?? POLL_MS);
    }
  }

  // Stop, and wait until every Chrome this worker started is gone with its profile.
  async function close() {
    stopped = true;
    dropChrome();
    await Promise.all([...leaving]);
  }

  return { step, run, close };
}

// Run directly: work the queue with the environment's settings until Ctrl+C.
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const env = process.env;
  if (!env.HORDE_VERIFY_TOKEN) { console.error('[verify] HORDE_VERIFY_TOKEN is not set'); process.exit(1); }
  const v = createVerifier({
    server: env.HORDE_SERVER || 'http://127.0.0.1:8787',
    token: env.HORDE_VERIFY_TOKEN,
    buildUrls: parseBuildUrls(env.HORDE_BUILD_URLS),
    chrome: env.HORDE_CHROME ? findChrome(env) : undefined,
    gl: env.HORDE_GL,
    budgetMs: env.HORDE_VERIFY_BUDGET_MS ? Number(env.HORDE_VERIFY_BUDGET_MS) : undefined,
  });
  // HORDE_BACKUP_FILE: keep the server's board copy in this file and put it back after a restart (keeper.mjs).
  const keeper = env.HORDE_BACKUP_FILE ? createKeeper({ server: env.HORDE_SERVER || 'http://127.0.0.1:8787', token: env.HORDE_VERIFY_TOKEN, file: env.HORDE_BACKUP_FILE }) : null;
  keeper?.start();
  const stop = () => { keeper?.stop(); return v.close().then(() => process.exit(0)); };
  process.on('SIGINT', stop);
  process.on('SIGTERM', stop);
  console.log('[verify] working the queue at ' + (env.HORDE_SERVER || 'http://127.0.0.1:8787'));
  await v.run();
}
