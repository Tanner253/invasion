// keeper.mjs - keeps the server's sealed board copy (GET /api/backup) and sends it back after a restart.
// The free host keeps no disk, so a restart or redeploy starts with an empty board. The replay worker runs this beside
// its queue: every minute it fetches the copy and writes it to a file (the workflow keeps that file between shifts);
// when the server answers with a boot id it has not seen, it first sends the last copy back. Runs, seasons and bans the
// server already holds are left alone, so sending a copy twice changes nothing.

import { existsSync, readFileSync, writeFileSync, renameSync } from 'node:fs';

export const KEEP_MS = 60000;

// opts: { server, token, file, log, everyMs }
export function createKeeper(opts) {
  const log = opts.log || (m => console.log('[keeper] ' + m));
  const base = opts.server.replace(/\/+$/, '');
  const headers = { Authorization: `Bearer ${opts.token}`, 'Content-Type': 'application/json' };
  let blob = null, boot = null, timer = null;
  if (opts.file && existsSync(opts.file)) blob = readFileSync(opts.file, 'utf8').trim() || null;
  if (blob) log(`loaded the last board copy from ${opts.file}`);

  async function fetchCopy() {
    const res = await fetch(base + '/api/backup', { headers });
    const a = await res.json().catch(() => ({}));
    if (!res.ok || typeof a.blob !== 'string' || typeof a.boot !== 'string') throw new Error(`the server answered ${res.status} to backup`);
    return a;
  }

  // One look. Returns 'kept' or 'restored'.
  async function tick() {
    let cur = await fetchCopy();
    let did = 'kept';
    if (blob && cur.boot !== boot) {
      const res = await fetch(base + '/api/backup', { method: 'POST', headers, body: JSON.stringify({ blob }) });
      const a = await res.json().catch(() => ({}));
      if (res.ok) {
        log(`server ${cur.boot}: put back ${a.added.runs} runs, ${a.added.seasons} seasons, ${a.added.bans} bans`);
        did = 'restored';
        cur = await fetchCopy();
      } else if (res.status === 400) {
        // A copy the server cannot open (its key changed): there is nothing to put back, so keep the new one from now on.
        log(`server ${cur.boot} cannot open the last copy (${a.reason || res.status}); keeping its own from now on`);
      } else {
        throw new Error(`the server answered ${res.status} to the restore`);   // try again next minute, the copy kept
      }
    }
    boot = cur.boot;
    if (cur.blob !== blob) {
      blob = cur.blob;
      if (opts.file) { writeFileSync(opts.file + '.tmp', blob); renameSync(opts.file + '.tmp', opts.file); }
    }
    return did;
  }

  function start() {
    const go = () => tick().catch(e => log(e.message));
    go();
    timer = setInterval(go, opts.everyMs ?? KEEP_MS);
    timer.unref?.();
  }
  function stop() { if (timer) clearInterval(timer); timer = null; }

  return { tick, start, stop };
}
