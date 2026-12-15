// ranked.mjs - the ranked API: season, ticket, wave report, submit, board, runs, verifier, admin.
// Nothing here trusts the browser: a claim only decides whether a replay is worth doing.
// Nothing here touches money: an address is a string the player typed.

import { hmac, safeEqual, randomId, isInt, send, readBody, parseCookies, bearer, clientIp, netPrefix } from './util.mjs';
import { createLimiter } from './ratelimit.mjs';
import { randomInt, createHash, randomBytes, createCipheriv, createDecipheriv } from 'node:crypto';
import { gzipSync, gunzipSync } from 'node:zlib';
import {
  isAddress, isDevice, isBuildId, isSeasonId, isRunId, normHash, ticketToken, ticketId, signTicket,
  checkTicket, checkAlive, checkWave, checkLog, checkSubmit, pauseIn, replayBudgetMs,
  TICKET_LIFE_MS, INT_MAX, WAVE_MAX, SCORE_MAX,
} from './checks.mjs';

// ---- sizes and limits ----
export const BODY_CAP = 64 * 1024;             // every POST body
export const BACKUP_CAP = 8 * 1024 * 1024;     // the board copy sent back after a restart
export const BACKUP_DAYS = 8;                  // seasons that ended longer ago than this are left out of the copy
export const SUBMIT_CAP = 3 * 1024 * 1024;     // except the submit, which carries the order log
// Tickets per UTC day: per session, and per device hash on one network (the device string is the
// client's to choose, so it is never the only key of a limit).
export const DAILY_TICKETS = { session: 10, device: 10 };
// Tickets per hour and network. 'fresh' is what costs nothing to make: no cookie yet, or a session
// younger than a day or without a finished run. Sessions past that share the wider 'known' count,
// so a flood of new sessions does not shut out the players already there.
// 'pendingSession' and 'pendingNetwork': runs not judged yet (waiting or stuck) one session and one network may have.
export const LIMITS = { fresh: 6, known: 60, pendingSession: 2, pendingNetwork: 8 };
export const PENDING_SHOWN = 20;               // waiting runs listed under the board
export const HOUR_MS = 3600000;
// Token buckets: [burst, refill per minute] per session and per device; a network gets NETWORK_FACTOR times both.
// 'log' is the download of a run's order log (up to 3 MB each).
export const RATE = { read: [60, 120], log: [5, 10], ticket: [6, 6], wave: [30, 60], submit: [4, 6], auth: [10, 10] };
export const NETWORK_FACTOR = 4;
export const RULES_VERSION = 1;
export const BOARD_SIZE = 100;
export const BOARD_CACHE_MS = 3000;
// The verifier holds a run for its replay budget (checks.mjs, by the claimed ticks) plus this for loading the build.
export const CLAIM_SLACK_MS = 5 * 60 * 1000;
export const STRIKES_TO_FLAG = 3;
export const STUCK_ATTEMPTS = 3;               // tries without a verdict before a run is parked for the admin
export const BUILD_GRACE_MS = 24 * 60 * 60 * 1000;
export const DAY_MS = 86400000;
// The daily prize, in SOL, by place: shown with every season answer. Paid by hand by the owner.
// HORDE_REWARDS is a comma list (0.8,0.5,...); unset or empty means no prizes, and the page then shows none.
export const REWARDS = String(process.env.HORDE_REWARDS ?? '').split(',').map(v => v.trim()).filter(Boolean).map(Number).filter(v => v > 0);
const COOKIE = 'horde_sid';

// cfg: { store, key, adminToken, verifyToken, now, origins (array or null), trustProxy (true or a count), builds (array), boardSize, rate, limits, log,
//        period ('day': one board per UTC day; anything else: one per UTC month) }
export function createRanked(cfg) {
  const { store, key, now } = cfg;
  const rate = { ...RATE, ...(cfg.rate || {}) };
  const lim = { ...LIMITS, ...(cfg.limits || {}) };
  const limiter = createLimiter(now);
  const log = cfg.log || (() => {});
  const boardSize = isInt(cfg.boardSize, 1, 1000) ? cfg.boardSize : BOARD_SIZE;
  const daily = cfg.period === 'day';
  // Proxies in front: true or 1 is one; a larger number is that many.
  const hops = cfg.trustProxy === true ? 1 : Math.max(0, Number.parseInt(cfg.trustProxy, 10) || 0);
  let boardVersion = 0;                        // bumped whenever a run enters, leaves or changes state
  const boardCache = new Map();

  seedBuilds();
  housekeeping();                              // at start too: a server restarted often never reaches the hourly one

  // ---- builds: the env list is the active set; a build dropped from it is in grace for a day ----
  function seedBuilds() {
    const t = now(), want = cfg.builds || [];
    store.tx(() => {
      if (want.length) {
        for (const b of store.builds()) if (b.state === 'active' && !want.includes(b.id)) store.setBuild(b.id, 'grace', t);
        for (const id of want) store.setBuild(id, 'active', t);
      } else if (store.builds().length === 0) {
        store.setBuild('dev', 'active', t);
        log('HORDE_BUILDS not set: build "dev" is active (development only)');
      }
    });
  }
  function buildState(id) {
    const b = store.build(id);
    if (!b) return null;
    return b.state === 'grace' && now() - b.changed_at > BUILD_GRACE_MS ? 'retired' : b.state;
  }

  // ---- seasons: one per UTC day (period 'day') or UTC month, made when first asked for, unless an admin
  // made one that covers now ----
  // Only ever a season whose dates include now; null when none can be made (answered as 503 no_season).
  // A daily season's runs are the ones whose ticket was taken that day: a run started before the cut
  // still counts for that day when it comes in up to TICKET_LIFE_MS later, so the day's list is final then.
  function autoSeason(t) {
    const d = new Date(t), y = d.getUTCFullYear(), m = d.getUTCMonth(), dd = d.getUTCDate();
    if (daily) {
      const id = `${y}-${String(m + 1).padStart(2, '0')}-${String(dd).padStart(2, '0')}`;
      return { id, name: `Day ${id}`, starts_at: Date.UTC(y, m, dd), ends_at: Date.UTC(y, m, dd + 1) };
    }
    const id = `${y}-${String(m + 1).padStart(2, '0')}`;
    return { id, name: `Season ${id}`, starts_at: Date.UTC(y, m, 1), ends_at: Date.UTC(y, m + 1, 1) };
  }
  function currentSeason() {
    const t = now();
    let s = store.seasonAt(t);
    if (s) return s;
    const a = autoSeason(t);
    // The period's own id may be taken by a season made by hand with other dates: then '-auto' is added.
    for (const id of [a.id, a.id + '-auto']) {
      store.addSeason({ ...a, id, rules_version: RULES_VERSION, board_size: boardSize });
      s = store.seasonAt(t);
      if (s) return s;
    }
    return null;
  }
  // The automatic season before the current one, when this server still holds it (a restart loses it).
  function previousSeason(cur) {
    const p = store.season(autoSeason(cur.starts_at - 1).id);
    return p && p.id !== cur.id ? p : null;
  }
  // A season is closed to new runs when the admin froze it or its end has passed.
  const ended = s => now() >= s.ends_at;
  const seasonOut = s => ({ id: s.id, name: s.name, startsAt: s.starts_at, endsAt: s.ends_at, frozen: s.state !== 'open' || ended(s), ended: ended(s),
    finalAt: daily ? s.ends_at + TICKET_LIFE_MS : s.ends_at, daily });
  const noSeason = ctx => bad(ctx, 'no_season', 503);
  const rulesOut = s => ({ version: s.rules_version, boardSize: s.board_size, rewards: REWARDS });

  // ---- the board (a query over runs, cached for a few seconds) ----
  // Rows, places and the cutoff come from verified runs only. Runs still waiting are listed beside it.
  function board(season) {
    const t = now(), c = boardCache.get(season.id);
    if (c && c.version === boardVersion && t >= c.at && t - c.at < BOARD_CACHE_MS) return c;
    const rows = store.board(season.id, season.board_size);
    const full = rows.length >= season.board_size;
    const v = { at: t, version: boardVersion, rows, full, cutoff: full ? rows[rows.length - 1].score : 0,
      pending: store.pendingList(season.id, PENDING_SHOWN) };
    boardCache.set(season.id, v);
    return v;
  }
  const short = a => a.slice(0, 4) + '..' + a.slice(-4);     // the public form of an address

  // ---- identity ----
  const day = () => Math.floor(now() / DAY_MS);
  const hour = () => Math.floor(now() / HOUR_MS);
  const BAN_TEXT = {
    device: 'This device is banned from ranked play.',
    network: 'This network is banned from ranked play.',
    address: 'This address is banned from ranked play.',
  };
  function banned(device, network, address) {
    if (device && store.ban('device', device)) return 'device';
    if (network && store.ban('network', network)) return 'network';
    if (address && store.ban('address', address)) return 'address';
    return null;
  }

  // Take one token from each bucket named; answers 429 and returns true when one is empty.
  function limited(ctx, cls, who) {
    const [burst, perMin] = rate[cls];
    const wanted = [];
    if (who.network) wanted.push([`${cls}:n:${who.network}`, burst * NETWORK_FACTOR, perMin * NETWORK_FACTOR]);
    if (who.session) wanted.push([`${cls}:s:${who.session}`, burst, perMin]);
    // A device's bucket is that device on the caller's network: the string alone could be anybody's.
    if (who.device) wanted.push([`${cls}:d:${who.device}:${ctx.network}`, burst, perMin]);
    const wait = limiter.take(wanted);
    if (wait === 0) return false;
    send(ctx.res, 429, { ok: false, reason: 'rate_limited', retryAfter: wait }, { 'Retry-After': String(wait) });
    return true;
  }

  // Read and parse a JSON object body; answers the error and returns null when it is not one.
  async function body(ctx, cap) {
    const b = await readBody(ctx.req, cap);
    if (b.aborted) { ctx.res.destroy(); return null; }
    if (b.tooLarge) {
      send(ctx.res, 413, { ok: false, reason: 'too_large', limit: cap }, { Connection: 'close' });
      if (b.cut) ctx.res.once('finish', () => ctx.req.destroy());
      return null;
    }
    let v;
    try { v = JSON.parse(b.text); } catch { v = null; }
    if (v === null || typeof v !== 'object' || Array.isArray(v)) { send(ctx.res, 400, { ok: false, reason: 'bad_json' }); return null; }
    return v;
  }
  const bad = (ctx, reason, status = 400, extra = {}, headers = {}) => send(ctx.res, status, { ok: false, reason, ...extra }, headers);

  // ---- CORS: the listed origins, or by default the page's own origin and http://localhost:* ----
  function originAllowed(req) {
    const o = req.headers.origin;
    if (typeof o !== 'string' || o.length > 200) return false;
    if (cfg.origins) return cfg.origins.includes(o);
    if (/^http:\/\/localhost(:\d{1,5})?$/.test(o)) return true;
    const host = req.headers.host;
    return typeof host === 'string' && (o === 'http://' + host || o === 'https://' + host);
  }

  // =====================================================================================
  // Public endpoints
  // =====================================================================================

  function getSeason(ctx) {
    if (limited(ctx, 'read', ctx)) return;
    const s = currentSeason();
    if (!s) return noSeason(ctx);
    send(ctx.res, 200, {
      season: seasonOut(s), rules: rulesOut(s), previous: (p => p ? seasonOut(p) : null)(previousSeason(s)),
      builds: store.builds().filter(b => b.state === 'active').map(b => b.id),
    });
  }

  async function postTicket(ctx) {
    if (limited(ctx, 'ticket', ctx)) return;
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    if (!isAddress(b.address)) return bad(ctx, 'bad_address');
    if (!isDevice(b.device)) return bad(ctx, 'bad_device');
    if (!isBuildId(b.build)) return bad(ctx, 'bad_build');
    const device = hmac(key, 'dev:' + b.device);
    if (limited(ctx, 'ticket', { device })) return;

    const kind = banned(device, ctx.network, b.address);
    if (kind) return bad(ctx, 'banned', 403, { kind, message: BAN_TEXT[kind] });
    if (buildState(b.build) !== 'active') return bad(ctx, 'build_not_active', 409);
    const season = currentSeason();
    if (!season) return noSeason(ctx);
    if (season.state !== 'open') return bad(ctx, 'season_frozen', 409);

    // No new run while this session or this network has its share of runs waiting for a verdict.
    const waiting = store.waitingOf(ctx.session || '', ctx.network);
    if (waiting.session >= lim.pendingSession || waiting.network >= lim.pendingNetwork)
      return bad(ctx, 'pending_limit', 429, { retryAfter: 60 }, { 'Retry-After': '60' });

    // Limits count on the session, on the device as seen from this network, and on the network; never on the address.
    const d = day(), h = hour(), t = now();
    const known = ctx.session && ctx.sessionRow.runs > 0 && t - ctx.sessionRow.created_at >= DAY_MS;
    const deviceHere = device + ':' + ctx.network;
    const netKind = known ? 'h:ticket:known' : 'h:ticket:fresh';
    const over = (ctx.session && store.count('ticket:s', ctx.session, d) >= DAILY_TICKETS.session) ? 'session_limit'
      : store.count('ticket:dn', deviceHere, d) >= DAILY_TICKETS.device ? 'device_limit'
      : store.count(netKind, ctx.network, h) >= (known ? lim.known : lim.fresh) ? 'network_limit' : null;
    if (over) {
      // The network's count starts again with the hour, the others with the UTC day.
      const wait = Math.ceil((over === 'network_limit' ? (h + 1) * HOUR_MS - t : (d + 1) * DAY_MS - t) / 1000);
      return bad(ctx, over, 429, { retryAfter: wait }, { 'Retry-After': String(wait) });
    }

    // The session cookie is made here, on the first ticket, so a flood of cookieless requests makes no rows.
    let cookie = null;
    if (!ctx.session) {
      const sid = randomId(16);
      ctx.session = hmac(key, 'sid:' + sid);
      cookie = `${COOKIE}=${sid}; Path=/; HttpOnly; SameSite=Lax; Max-Age=31536000${ctx.secure ? '; Secure' : ''}`;
    }
    const id = randomId(16);
    const out = {
      ticket: ticketToken(key, id), seed: randomInt(0, 2 ** 32), season: season.id, rules: season.rules_version,
      // A ticket does not outlive its season: a run must be in before the season's end.
      issuedAt: t, expiresAt: daily ? t + TICKET_LIFE_MS : Math.min(t + TICKET_LIFE_MS, season.ends_at), build: b.build, address: b.address,
    };
    store.tx(() => {
      if (cookie) store.addSession(ctx.session, t); else store.touchSession(ctx.session, t);
      // One active ticket per session: asking again gives up the old one. It was counted when it was issued.
      store.abandonTickets(ctx.session);
      store.addTicket({ id, session: ctx.session, device, network: ctx.network, address: b.address, build: b.build,
        season: season.id, seed: out.seed, rules: season.rules_version, issued_at: t, expires_at: out.expiresAt });
      store.bump('ticket:s', ctx.session, d);
      store.bump('ticket:dn', deviceHere, d);
      store.bump(netKind, ctx.network, h);
      for (const [kind, k] of [['address', b.address], ['device', device], ['network', ctx.network]]) store.ticketIssued(season.id, kind, k);
    });
    send(ctx.res, 200, { ...out, rules: rulesOut(season), sig: signTicket(key, out) }, cookie ? { 'Set-Cookie': cookie } : {});
  }

  // The stored ticket for a ticket string and (if sent) its signature, with the reason it may not be used.
  function findTicket(ctx, b) {
    const id = ticketId(key, b.ticket);
    if (!id) return { reason: 'bad_signature' };
    const t = store.ticket(id);
    const sigOk = !t || b.sig === undefined || safeEqual(b.sig, signTicket(key, {
      ticket: b.ticket, seed: t.seed, season: t.season, rules: t.rules, issuedAt: t.issued_at, expiresAt: t.expires_at, build: t.build, address: t.address }));
    return { t, reason: checkTicket(t, { session: ctx.session, sigOk }) };
  }

  async function postWave(ctx) {
    if (limited(ctx, 'wave', ctx)) return;
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    const hash = normHash(b.hash);
    if (!isInt(b.wave, 1, WAVE_MAX) || !isInt(b.tick, 1, INT_MAX) || !isInt(b.score, 0, SCORE_MAX) || hash === null) return bad(ctx, 'bad_request');
    const { t, reason } = findTicket(ctx, b);
    if (reason) return bad(ctx, reason, reason === 'no_ticket' ? 404 : 403);
    const tnow = now();
    // The same report again (a retry after a lost answer) is fine; anything else must be the next wave.
    if (b.wave === t.last_wave) {
      const w = store.wave(t.id, b.wave);
      if (w && w.tick === b.tick && w.hash === hash && w.score === b.score) return send(ctx.res, 200, { ok: true });
    }
    const why = checkAlive(t, { now: tnow, buildState: buildState(t.build) }) || checkWave(t, b, tnow);
    if (why) return bad(ctx, why, 409);
    if (limited(ctx, 'wave', { device: t.device })) return;      // only a report that is in order takes a device token
    const paused = t.paused_ms + pauseIn(t, b.tick, tnow);
    store.tx(() => store.addWave({ ticket: t.id, wave: b.wave, tick: b.tick, hash, score: b.score, at: tnow }, paused));
    send(ctx.res, 200, { ok: true });
  }

  async function postSubmit(ctx) {
    if (limited(ctx, 'submit', ctx)) return;
    const b = await body(ctx, SUBMIT_CAP);
    if (!b) return;
    const hash = normHash(b.hash);
    if (!isInt(b.wave, 0, WAVE_MAX) || !isInt(b.tick, 0, INT_MAX) || !isInt(b.score, 0, SCORE_MAX) || hash === null || typeof b.log !== 'string')
      return bad(ctx, 'bad_request');
    const rejected = reason => send(ctx.res, 200, { status: 'rejected', reason });

    const { t, reason } = findTicket(ctx, b);
    if (reason) return rejected(reason);                    // not this caller's ticket to use: it is left as it was
    if (limited(ctx, 'submit', { device: t.device })) return;

    // From here the ticket is spent, whatever the answer: one submit per ticket, ever.
    const tnow = now(), d = day();
    const season = store.season(t.season);
    const why = checkAlive(t, { now: tnow, buildState: buildState(t.build) })
      || (banned(t.device, t.network, t.address) ? 'banned' : null)
      || (season.state !== 'open' ? 'season_frozen' : null)
      || checkSubmit(t, b, checkLog(b.log), tnow);
    if (why) {
      store.tx(() => {
        store.setTicket(t.id, 'rejected', why, null);
        spent(t);
        store.bump('rejected:s', t.session, d); store.bump('rejected:d', t.device, d); store.bump('rejected:n', t.network, d);
      });
      return rejected(why);
    }

    // The cutoff: a full board is only entered by beating its lowest score, and an address only by
    // beating its own best verified run. Below that nothing is kept but the counters.
    // Both are verified scores: a claim nobody has replayed keeps nobody out.
    const brd = board(season);
    const own = store.bestVerified(season.id, t.address);
    const belowBoard = brd.full && b.score <= brd.cutoff, belowOwn = own !== null && b.score <= own;
    if (belowBoard || belowOwn) {
      store.tx(() => {
        store.dropTicket(t.id);
        spent(t);
        store.sessionRan(t.session);
        store.bump('below:s', t.session, d); store.bump('below:d', t.device, d); store.bump('below:n', t.network, d);
      });
      return send(ctx.res, 200, { status: 'below', cutoff: Math.max(brd.cutoff, own ?? 0), ...(belowBoard ? {} : { reason: 'own_best' }) });
    }

    // The queue takes only so many unjudged runs from one session and from one network.
    const waiting = store.waitingOf(t.session, t.network);
    if (waiting.session >= lim.pendingSession || waiting.network >= lim.pendingNetwork) {
      store.tx(() => { store.setTicket(t.id, 'rejected', 'pending_limit', null); spent(t); });
      return rejected('pending_limit');
    }

    const run = randomId(12);
    store.tx(() => {
      store.addRun({ id: run, ticket: t.id, season: t.season, address: t.address, session: t.session, device: t.device, network: t.network,
        build: t.build, seed: t.seed, rules: t.rules, wave: b.wave, tick: b.tick, score: b.score, hash, submitted_at: tnow, issued_at: t.issued_at },
        b.log, createHash('sha256').update(b.log).digest('hex'));
      store.setTicket(t.id, 'submitted', null, run);
      spent(t);
      store.sessionRan(t.session);
    });
    boardVersion++;
    send(ctx.res, 200, { status: 'pending', run, cutoff: brd.cutoff });
  }

  // A ticket used up by a submit, for the season's ticket counts (the export's fishing report).
  function spent(t) {
    for (const [kind, k] of [['address', t.address], ['device', t.device], ['network', t.network]]) store.ticketSpent(t.season, kind, k);
  }

  function getLeaderboard(ctx) {
    if (limited(ctx, 'read', ctx)) return;
    const id = ctx.url.searchParams.get('season');
    if (id !== null && !isSeasonId(id)) return bad(ctx, 'bad_season');
    const season = id === null ? currentSeason() : store.season(id);
    if (!season) return id === null ? noSeason(ctx) : bad(ctx, 'no_season', 404);
    const brd = board(season);
    // Every entry has been replayed. Runs still waiting are listed apart, oldest first, with what
    // they claim: they hold no rank and take no place.
    const entries = brd.rows.map((r, i) => ({ rank: i + 1, address: short(r.address), score: r.score, wave: r.wave, at: r.submitted_at, status: r.status, run: r.id }));
    const pending = brd.pending.map(r => ({ address: short(r.address), score: r.score, wave: r.wave, at: r.submitted_at }));
    send(ctx.res, 200, { season: seasonOut(season), rewards: REWARDS, entries, pending, cutoff: brd.cutoff },
      { 'Cache-Control': `public, max-age=${Math.floor(BOARD_CACHE_MS / 1000)}` });
  }

  function getRun(ctx, id) {
    const wantLog = ctx.url.searchParams.get('log') === '1';
    if (limited(ctx, wantLog ? 'log' : 'read', ctx)) return;
    const r = isRunId(id) ? store.run(id) : null;
    if (!r || r.status !== 'verified') return bad(ctx, 'no_run', 404);
    send(ctx.res, 200, {
      run: r.id, season: r.season, address: short(r.address), score: r.score, wave: r.wave, tick: r.tick, hash: r.hash,
      build: r.build, seed: r.seed, rules: r.rules, submittedAt: r.submitted_at, verifiedAt: r.verified_at, status: r.status,
      waves: store.waves(r.ticket),
      result: { ok: r.v_ok === 1, wave: r.v_wave, tick: r.v_tick, score: r.v_score, hash: r.v_hash, detail: r.detail || '' },
      ...(wantLog ? { log: store.runLog(r.id) } : {}),
    });
  }

  // =====================================================================================
  // Verifier and admin: a bearer token in the Authorization header, nowhere else
  // =====================================================================================

  function authed(ctx, token) {
    const got = bearer(ctx.req);
    if (got !== null && safeEqual(got, token)) return true;
    // Wrong or missing tokens are rate limited per network.
    if (limited(ctx, 'auth', { network: ctx.network })) return false;
    send(ctx.res, 401, { ok: false, reason: 'unauthorized' }, { 'WWW-Authenticate': 'Bearer' });
    return false;
  }

  // Park every pending run that has used up its attempts and is held by nobody: off the queue and the
  // pending list, flagged for the admin with the last reason the worker gave. Call inside a transaction.
  function parkSpent(t) {
    let n = 0;
    for (const r of store.spentRuns(t, STUCK_ATTEMPTS)) {
      store.parkRun(r.id);
      store.addFlag({ season: r.season, kind: 'run', key: r.id, run: r.id, at: t,
        reason: `not judged after ${STUCK_ATTEMPTS} attempts` + (r.detail ? ': ' + r.detail : ': the worker took it and never answered') });
      n++;
    }
    if (n) boardVersion++;
    return n;
  }

  function verifyNext(ctx) {
    const t = now();
    const r = store.tx(() => {
      parkSpent(t);
      const r = store.nextPending(t, STUCK_ATTEMPTS);
      // Held for as long as the replay may take; the worker is told the same budget.
      if (r) store.claimRun(r.id, t, t + CLAIM_SLACK_MS + replayBudgetMs(r.tick));
      return r;
    });
    if (!r) { ctx.res.writeHead(204, { 'Cache-Control': 'no-store' }); return ctx.res.end(); }
    const season = store.season(r.season);
    send(ctx.res, 200, {
      run: r.id, seed: r.seed, build: r.build, rules: { version: r.rules, boardSize: season.board_size }, log: store.runLog(r.id),
      claimed: { wave: r.wave, tick: r.tick, score: r.score, hash: r.hash },
      waves: store.waves(r.ticket).map(w => ({ wave: w.wave, tick: w.tick, hash: w.hash, score: w.score })),
      budgetMs: replayBudgetMs(r.tick), attempt: r.attempts + 1,
    });
  }

  async function verifyResult(ctx) {
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    const detail = typeof b.detail === 'string' ? b.detail.slice(0, 2000) : '';
    const t = now();

    // "Could not judge" (a timeout, a crash, no build to load): nobody is blamed. The run goes back
    // to the queue behind the ones not tried yet, and is parked once its attempts are used up.
    if (b.judged === false) {
      if (!isRunId(b.run)) return bad(ctx, 'bad_request');
      const r = store.run(b.run);
      if (!r) return bad(ctx, 'no_run', 404);
      if (r.status !== 'pending') return bad(ctx, 'not_pending', 409, { status: r.status });
      store.tx(() => { store.unclaimRun(r.id, detail || 'the worker could not judge it'); parkSpent(t); });
      return send(ctx.res, 200, { status: store.run(r.id).status, run: r.id });
    }

    const ok = b.ok === true;
    const hash = normHash(b.hash) ?? '';
    if (!isRunId(b.run) || typeof b.ok !== 'boolean' || !isInt(b.wave, 0, WAVE_MAX) || !isInt(b.tick, 0, INT_MAX) || !isInt(b.score, 0, SCORE_MAX)
      || (ok && hash === '')) return bad(ctx, 'bad_request');
    const r = store.run(b.run);
    if (!r) return bad(ctx, 'no_run', 404);
    // A verdict that arrives after the run was parked (a replay slower than its claim) still counts.
    if (r.status !== 'pending' && r.status !== 'stuck') return bad(ctx, 'not_pending', 409, { status: r.status });

    // Verified only when the clean replay ends exactly where the player said it did.
    const same = ok && b.wave === r.wave && b.tick === r.tick && b.score === r.score && hash === r.hash;
    const status = same ? 'verified' : 'rejected';
    const why = same ? detail : (detail || (ok ? 'the replay ended elsewhere than the claim' : 'the replay failed'));
    store.tx(() => {
      store.resolveRun(r.id, status, { ok, wave: b.wave, tick: b.tick, score: b.score, hash, detail: why }, t);
      if (!same) {
        // A strike for the session, the device and the network; three in a season is a flag for the admin, not a ban.
        for (const [kind, k] of [['session', r.session], ['device', r.device], ['network', r.network]])
          if (store.strike(r.season, kind, k) === STRIKES_TO_FLAG)
            store.addFlag({ season: r.season, kind, key: k, run: r.id, reason: `${STRIKES_TO_FLAG} rejected runs this season`, at: t });
      }
    });
    boardVersion++;
    send(ctx.res, 200, { status, run: r.id });
  }

  const audit = (ctx, action, detail) => store.adminLog(now(), action, JSON.stringify(detail), ctx.network);

  // CSV cell: quoted when needed; text that a spreadsheet would run as a formula gets a leading quote mark.
  const cell = v => {
    let s = v === null || v === undefined ? '' : String(v);
    if (typeof v === 'string' && /^[=+\-@\t\r]/.test(s)) s = "'" + s;
    return /[",\r\n]/.test(s) ? '"' + s.replace(/"/g, '""') + '"' : s;
  };

  function adminExport(ctx) {
    const id = ctx.url.searchParams.get('season'), format = ctx.url.searchParams.get('format') || 'json';
    if ((id !== null && !isSeasonId(id)) || (format !== 'csv' && format !== 'json')) return bad(ctx, 'bad_request');
    const season = id === null ? currentSeason() : store.season(id);
    if (!season) return id === null ? noSeason(ctx) : bad(ctx, 'no_season', 404);
    // The verified board, and apart from it every run of the season that has no verdict yet. The
    // list is final only when the season is closed and nothing is waiting: until then a replay can
    // still change who is first.
    const rows = store.board(season.id, season.board_size);
    const open = store.unsettled(season.id);
    const unsettled = { pending: open.filter(r => r.status === 'pending').map(r => r.id), stuck: open.filter(r => r.status === 'stuck').map(r => r.id) };
    // A daily season also waits out the tickets taken before its cut (seasonOut's finalAt).
    const final = (season.state !== 'open' || ended(season)) && open.length === 0 && (!daily || now() >= seasonOut(season).finalAt);
    const others = [...rows, ...open];
    const entries = rows.map((r, i) => ({
      rank: i + 1, address: r.address, score: r.score, wave: r.wave, run: r.id, submittedAt: r.submitted_at, verifiedAt: r.verified_at,
      review: r.review || '', device: r.device, network: r.network,
      // The overlap report: the other entries and waiting runs from the same device hash or the same
      // network. 'shared' says which: a device hash alone is weak (the page sends it), with the network it is not.
      overlaps: others.filter(o => o.id !== r.id && (o.device === r.device || o.network === r.network)).map(o => ({
        address: o.address, run: o.id, score: o.score, status: o.status,
        shared: [o.device === r.device ? 'device' : null, o.network === r.network ? 'network' : null].filter(Boolean),
      })),
      // The fishing report: this season's tickets for the address, the device hash and the network, and how many of
      // them were spent on a submit. Many more issued than submitted is seeds thrown away or runs played side by side.
      tickets: Object.fromEntries(['address', 'device', 'network'].map(kind => [kind, store.ticketCounts(season.id, kind, r[kind])])),
    }));
    audit(ctx, 'export', { season: season.id, format, entries: entries.length, final });
    if (format === 'json') return send(ctx.res, 200, { season: seasonOut(season), final, unsettled, entries });
    const head = ['rank', 'address', 'score', 'wave', 'run', 'submitted_at', 'verified_at', 'review', 'device', 'network', 'overlaps',
      'tickets_address', 'tickets_device', 'tickets_network'];
    const lines = [head.join(',')].concat(entries.map(e => [
      e.rank, e.address, e.score, e.wave, e.run, new Date(e.submittedAt).toISOString(), new Date(e.verifiedAt).toISOString(), e.review, e.device, e.network,
      e.overlaps.map(o => `${o.address} run ${o.run} ${o.status} ${o.score} (${o.shared.join('+')})`).join(' | '),
      ...['address', 'device', 'network'].map(k => `${e.tickets[k].issued} issued / ${e.tickets[k].submitted} submitted`),
    ].map(cell).join(',')));
    const text = lines.join('\r\n') + '\r\n';
    ctx.res.writeHead(200, { 'Content-Type': 'text/csv; charset=utf-8', 'Content-Length': Buffer.byteLength(text), 'Cache-Control': 'no-store',
      'Content-Disposition': `attachment; filename="horde-${season.id}.csv"`,
      'X-Horde-Final': String(final), 'X-Horde-Unsettled': String(open.length) });
    ctx.res.end(text);
  }

  async function adminBan(ctx) {
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    const reason = typeof b.reason === 'string' ? b.reason.slice(0, 500) : '';
    const t = now();
    if (b.run !== undefined) {
      // By run: its device and its network are banned and its entry leaves the board.
      const r = isRunId(b.run) ? store.run(b.run) : null;
      if (!r) return bad(ctx, 'no_run', 404);
      store.tx(() => {
        store.addBan('device', r.device, reason, t);
        store.addBan('network', r.network, reason, t);
        store.removeRun(r.id);
        audit(ctx, 'ban', { run: r.id, device: r.device, network: r.network, reason });
      });
      boardVersion++;
      return send(ctx.res, 200, { ok: true, banned: ['device', 'network'], removed: r.id });
    }
    // By value: an address as typed, or a device or network hash as the export and the flags show it.
    const okValue = b.kind === 'address' ? isAddress(b.value)
      : (b.kind === 'device' || b.kind === 'network') ? (typeof b.value === 'string' && /^[0-9a-f]{64}$/.test(b.value)) : false;
    if (!okValue) return bad(ctx, 'bad_request');
    store.tx(() => { store.addBan(b.kind, b.value, reason, t); audit(ctx, 'ban', { kind: b.kind, value: b.value, reason }); });
    send(ctx.res, 200, { ok: true, banned: [b.kind] });
  }

  async function adminReview(ctx) {
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    if (!isRunId(b.run) || !['ok', 'remove', 'retry'].includes(b.verdict)) return bad(ctx, 'bad_request');
    const note = typeof b.note === 'string' ? b.note.slice(0, 2000) : '';
    const r = store.run(b.run);
    if (!r) return bad(ctx, 'no_run', 404);
    // 'retry' sends a stuck run round again with its attempts back at zero.
    if (b.verdict === 'retry' && r.status !== 'stuck') return bad(ctx, 'not_stuck', 409, { status: r.status });
    store.tx(() => {
      if (b.verdict === 'retry') store.requeueRun(b.run); else store.reviewRun(b.run, b.verdict, note);
      if (b.verdict === 'remove') store.removeRun(b.run);
      audit(ctx, 'review', { run: b.run, verdict: b.verdict, note });
    });
    boardVersion++;
    send(ctx.res, 200, { ok: true, run: b.run, verdict: b.verdict });
  }

  async function adminFreeze(ctx) {
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    if (!isSeasonId(b.season)) return bad(ctx, 'bad_request');
    if (!store.season(b.season)) return bad(ctx, 'no_season', 404);
    store.tx(() => { store.freezeSeason(b.season); audit(ctx, 'season/freeze', { season: b.season }); });
    boardVersion++;
    send(ctx.res, 200, { ok: true, season: seasonOut(store.season(b.season)) });
  }

  // Put a saved board back after a restart: the free host keeps no disk, so a restart or redeploy starts empty. The body
  // is the season id and the entries of GET /api/admin/export; each goes back as a verified run. Runs this server
  // already holds are left alone, so sending the same board twice is harmless.
  async function adminRestore(ctx) {
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    const str = v => typeof v === 'string' && v.length > 0 && v.length <= 128;
    const time = v => typeof v === 'number' && Number.isFinite(v) && v > 0;
    if (!isSeasonId(b.season) || !Array.isArray(b.entries) || b.entries.length > 500) return bad(ctx, 'bad_request');
    for (const e of b.entries)
      if (!e || !isRunId(e.run) || !isAddress(e.address) || !isInt(e.score, 0, SCORE_MAX) || !isInt(e.wave, 0, WAVE_MAX) ||
          !time(e.submittedAt) || !(e.verifiedAt == null || time(e.verifiedAt)) || !str(e.device) || !str(e.network) ||
          !(e.build == null || isBuildId(e.build)) || !(e.review == null || typeof e.review === 'string' && e.review.length <= 64))
        return bad(ctx, 'bad_request');
    currentSeason();
    if (!store.season(b.season)) {
      // A past automatic season that this server lost: made again from the first run's time.
      const a = b.entries.length ? autoSeason(b.entries[0].submittedAt) : null;
      if (!a || a.id !== b.season) return bad(ctx, 'no_season', 404);
      store.addSeason({ ...a, rules_version: RULES_VERSION, board_size: boardSize });
    }
    let added = 0;
    store.tx(() => {
      for (const e of b.entries)
        added += store.restoreRun({ id: e.run, season: b.season, address: e.address, device: e.device, network: e.network,
          build: e.build || 'restored', wave: e.wave, score: e.score, submitted_at: e.submittedAt, verified_at: e.verifiedAt || e.submittedAt,
          review: e.review || null });
      audit(ctx, 'restore', { season: b.season, entries: b.entries.length, added });
    });
    boardVersion++;
    send(ctx.res, 200, { ok: true, season: b.season, added });
  }

  // ---- the board copy ----
  // The free host keeps no disk: every restart or redeploy starts with an empty database. The replay worker, which
  // runs all day anyway, asks for this copy every minute and keeps the last one; when it sees a new boot id it sends
  // the copy back. The copy is sealed with a key made from the server's own key (AES-256-GCM): the worker can keep it
  // and send it back, but not read it or put anything into it.
  const boot = randomBytes(8).toString('hex');
  const sealKey = createHash('sha256').update('horde-backup:' + key).digest();
  function seal(obj) {
    const iv = randomBytes(12), c = createCipheriv('aes-256-gcm', sealKey, iv);
    const body = Buffer.concat([c.update(gzipSync(JSON.stringify(obj))), c.final()]);
    return 'hb1.' + Buffer.concat([iv, c.getAuthTag(), body]).toString('base64');
  }
  function unseal(text) {
    if (typeof text !== 'string' || !text.startsWith('hb1.')) return null;
    try {
      const raw = Buffer.from(text.slice(4), 'base64');
      const d = createDecipheriv('aes-256-gcm', sealKey, raw.subarray(0, 12));
      d.setAuthTag(raw.subarray(12, 28));
      return JSON.parse(gunzipSync(Buffer.concat([d.update(raw.subarray(28)), d.final()])).toString('utf8'));
    } catch { return null; }
  }
  function getBackup(ctx) {
    const since = now() - BACKUP_DAYS * 86400000;
    const copy = { v: 1, at: now(), seasons: store.seasonsSince(since), runs: store.verifiedSince(since), bans: store.bans() };
    send(ctx.res, 200, { ok: true, boot, at: copy.at, runs: copy.runs.length, blob: seal(copy) });
  }
  async function putBackup(ctx) {
    const b = await body(ctx, BACKUP_CAP);
    if (!b) return;
    const copy = unseal(b.blob);
    if (!copy || copy.v !== 1 || !Array.isArray(copy.seasons) || !Array.isArray(copy.runs) || !Array.isArray(copy.bans)) return bad(ctx, 'bad_backup');
    currentSeason();
    const added = { seasons: 0, runs: 0, bans: 0 };
    store.tx(() => {
      for (const s of copy.seasons) added.seasons += store.restoreSeason(s);
      for (const r of copy.runs) added.runs += store.restoreRun({ ...r, review: r.review || null });
      for (const x of copy.bans) added.bans += store.restoreBan(x);
      audit(ctx, 'backup/restore', { at: copy.at, ...added });
    });
    boardVersion++;
    send(ctx.res, 200, { ok: true, boot, added });
  }

  // Make a season by hand (other dates than a calendar month, or another board size).
  async function adminSeason(ctx) {
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    const name = typeof b.name === 'string' && b.name.length >= 1 && b.name.length <= 80 ? b.name : null;
    const size = b.boardSize === undefined ? boardSize : b.boardSize;
    if (!isSeasonId(b.id) || !name || !isInt(b.startsAt, 0, 8.64e15) || !isInt(b.endsAt, b.startsAt + 1, 8.64e15) || !isInt(size, 1, 1000))
      return bad(ctx, 'bad_request');
    const made = store.tx(() => {
      const n = store.addSeason({ id: b.id, name, starts_at: b.startsAt, ends_at: b.endsAt, rules_version: RULES_VERSION, board_size: size, manual: true });
      if (n) audit(ctx, 'season', { id: b.id, name, startsAt: b.startsAt, endsAt: b.endsAt, boardSize: size });
      return n;
    });
    if (!made) return bad(ctx, 'season_exists', 409);
    boardVersion++;
    send(ctx.res, 200, { ok: true, season: seasonOut(store.season(b.id)) });
  }

  // Move a build between active, grace and retired by hand.
  async function adminBuild(ctx) {
    const b = await body(ctx, BODY_CAP);
    if (!b) return;
    if (!isBuildId(b.build) || !['active', 'grace', 'retired'].includes(b.state)) return bad(ctx, 'bad_request');
    store.tx(() => { store.setBuild(b.build, b.state, now()); audit(ctx, 'build', { build: b.build, state: b.state }); });
    send(ctx.res, 200, { ok: true, build: b.build, state: b.state });
  }

  function adminFlags(ctx) {
    audit(ctx, 'flags', {});
    send(ctx.res, 200, { flags: store.flags().map(({ networks, ...f }) => ({ ...f, banned: f.banned > 0, ...(networks === null ? {} : { networks }) })) });
  }

  // =====================================================================================
  // Routing
  // =====================================================================================

  const ROUTES = {
    'GET /api/season': [null, getSeason],
    'POST /api/ranked/ticket': [null, postTicket],
    'POST /api/ranked/wave': [null, postWave],
    'POST /api/ranked/submit': [null, postSubmit],
    'GET /api/leaderboard': [null, getLeaderboard],
    'POST /api/verify/next': ['verify', verifyNext],
    'POST /api/verify/result': ['verify', verifyResult],
    'GET /api/backup': ['verify', getBackup],
    'POST /api/backup': ['verify', putBackup],
    'GET /api/admin/export': ['admin', adminExport],
    'GET /api/admin/flags': ['admin', adminFlags],
    'POST /api/admin/ban': ['admin', adminBan],
    'POST /api/admin/review': ['admin', adminReview],
    'POST /api/admin/season/freeze': ['admin', adminFreeze],
    'POST /api/admin/season': ['admin', adminSeason],
    'POST /api/admin/build': ['admin', adminBuild],
    'POST /api/admin/restore': ['admin', adminRestore],
  };
  const PATHS = new Set(Object.keys(ROUTES).map(k => k.split(' ')[1]));

  // Handle one /api request.
  async function handle(req, res, url) {
    res.setHeader('X-Content-Type-Options', 'nosniff');
    const hasOrigin = req.headers.origin !== undefined, allowed = hasOrigin && originAllowed(req);
    if (allowed) {
      res.setHeader('Access-Control-Allow-Origin', req.headers.origin);
      res.setHeader('Access-Control-Allow-Credentials', 'true');
    }
    res.setHeader('Vary', 'Origin');
    if (req.method === 'OPTIONS') {
      if (!allowed) return send(res, 403, { ok: false, reason: 'origin' });
      res.writeHead(204, { 'Access-Control-Allow-Methods': 'GET, POST', 'Access-Control-Allow-Headers': 'Content-Type, Authorization', 'Access-Control-Max-Age': '600' });
      return res.end();
    }
    // A browser page from somewhere else may read nothing and change nothing.
    if (hasOrigin && !allowed) return send(res, 403, { ok: false, reason: 'origin' });

    const path = url.pathname;
    let route = ROUTES[`${req.method} ${path}`], arg;
    if (!route && req.method === 'GET' && path.startsWith('/api/runs/')) { route = [null, getRun]; arg = path.slice(10); }
    if (!route) {
      const known = PATHS.has(path) || path.startsWith('/api/runs/');
      return send(res, known ? 405 : 404, { ok: false, reason: known ? 'method' : 'not_found' });
    }

    const ctx = { req, res, url, session: null, secure: false };
    ctx.network = hmac(key, 'net:' + netPrefix(clientIp(req, hops)));
    ctx.secure = hops > 0 && req.headers['x-forwarded-proto'] === 'https';
    const sid = parseCookies(req)[COOKIE];
    if (typeof sid === 'string' && /^[0-9a-f]{32}$/.test(sid)) {
      const s = hmac(key, 'sid:' + sid);
      const row = store.session(s);
      if (row) { ctx.session = s; ctx.sessionRow = row; }      // only ids this server issued count
    }
    if (route[0] && !authed(ctx, route[0] === 'admin' ? cfg.adminToken : cfg.verifyToken)) return;
    await route[1](ctx, arg);
  }

  // Housekeeping, at start and every hour: old rows go, spent runs are parked, the database's size is logged.
  function housekeeping() {
    try {
      const t = now();
      store.tx(() => { store.sweep(t); parkSpent(t); });
      limiter.sweep();
      log(`database: ${Math.round(store.size() / 1024)} KB`);
    } catch (e) { log('housekeeping failed: ' + e.message); }
  }
  const timer = setInterval(housekeeping, HOUR_MS);
  timer.unref();

  return { handle, close: () => clearInterval(timer), currentSeason };
}
