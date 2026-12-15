// store.mjs - storage on node:sqlite. Every statement is prepared; no SQL is built from input.
// Device, network and session columns hold keyed hashes, never the raw values.

import { DatabaseSync } from 'node:sqlite';
import { mkdirSync } from 'node:fs';
import { dirname } from 'node:path';

const SCHEMA = `
CREATE TABLE IF NOT EXISTS sessions (id TEXT PRIMARY KEY, created_at INTEGER NOT NULL, last_seen INTEGER NOT NULL, runs INTEGER NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS seasons (
  id TEXT PRIMARY KEY, name TEXT NOT NULL, starts_at INTEGER NOT NULL, ends_at INTEGER NOT NULL,
  rules_version INTEGER NOT NULL, board_size INTEGER NOT NULL, state TEXT NOT NULL DEFAULT 'open', manual INTEGER NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS builds (id TEXT PRIMARY KEY, state TEXT NOT NULL, added_at INTEGER NOT NULL, changed_at INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS tickets (
  id TEXT PRIMARY KEY, session TEXT NOT NULL, device TEXT NOT NULL, network TEXT NOT NULL, address TEXT NOT NULL,
  build TEXT NOT NULL, season TEXT NOT NULL, seed INTEGER NOT NULL, rules INTEGER NOT NULL,
  issued_at INTEGER NOT NULL, expires_at INTEGER NOT NULL, state TEXT NOT NULL DEFAULT 'active', reason TEXT,
  last_wave INTEGER NOT NULL DEFAULT 0, last_tick INTEGER NOT NULL DEFAULT 0, last_score INTEGER NOT NULL DEFAULT 0, run TEXT,
  last_at INTEGER, paused_ms INTEGER NOT NULL DEFAULT 0);
CREATE INDEX IF NOT EXISTS tickets_session ON tickets (session, state);
CREATE TABLE IF NOT EXISTS wave_reports (
  ticket TEXT NOT NULL, wave INTEGER NOT NULL, tick INTEGER NOT NULL, hash TEXT NOT NULL, score INTEGER NOT NULL,
  at INTEGER NOT NULL, PRIMARY KEY (ticket, wave));
CREATE TABLE IF NOT EXISTS runs (
  id TEXT PRIMARY KEY, ticket TEXT NOT NULL UNIQUE, season TEXT NOT NULL, address TEXT NOT NULL,
  session TEXT NOT NULL, device TEXT NOT NULL, network TEXT NOT NULL, build TEXT NOT NULL,
  seed INTEGER NOT NULL, rules INTEGER NOT NULL,
  wave INTEGER NOT NULL, tick INTEGER NOT NULL, score INTEGER NOT NULL, hash TEXT NOT NULL,
  status TEXT NOT NULL, submitted_at INTEGER NOT NULL, issued_at INTEGER NOT NULL,
  claimed_until INTEGER, attempts INTEGER NOT NULL DEFAULT 0, verified_at INTEGER,
  v_ok INTEGER, v_wave INTEGER, v_tick INTEGER, v_score INTEGER, v_hash TEXT, detail TEXT,
  review TEXT, review_note TEXT, claimed_at INTEGER, log_sha TEXT);
CREATE INDEX IF NOT EXISTS runs_board ON runs (season, status, score);
CREATE INDEX IF NOT EXISTS runs_session ON runs (session, status);
CREATE INDEX IF NOT EXISTS runs_network ON runs (network, status);
CREATE TABLE IF NOT EXISTS run_logs (run TEXT PRIMARY KEY, log TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS ticket_counts (season TEXT NOT NULL, kind TEXT NOT NULL, key TEXT NOT NULL,
  issued INTEGER NOT NULL DEFAULT 0, submitted INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (season, kind, key));
CREATE TABLE IF NOT EXISTS counters (kind TEXT NOT NULL, key TEXT NOT NULL, day INTEGER NOT NULL, n INTEGER NOT NULL, PRIMARY KEY (kind, key, day));
CREATE TABLE IF NOT EXISTS strikes (season TEXT NOT NULL, kind TEXT NOT NULL, key TEXT NOT NULL, n INTEGER NOT NULL, PRIMARY KEY (season, kind, key));
CREATE TABLE IF NOT EXISTS flags (id INTEGER PRIMARY KEY AUTOINCREMENT, season TEXT NOT NULL, kind TEXT NOT NULL, key TEXT NOT NULL, run TEXT, reason TEXT NOT NULL, at INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS bans (kind TEXT NOT NULL, value TEXT NOT NULL, reason TEXT NOT NULL, at INTEGER NOT NULL, PRIMARY KEY (kind, value));
CREATE TABLE IF NOT EXISTS admin_log (id INTEGER PRIMARY KEY AUTOINCREMENT, at INTEGER NOT NULL, action TEXT NOT NULL, detail TEXT NOT NULL, network TEXT NOT NULL);
`;

// The columns of a run without its log.
const RUN = `id, ticket, season, address, session, device, network, build, seed, rules, wave, tick, score, hash,
  status, submitted_at, issued_at, claimed_until, attempts, verified_at, v_ok, v_wave, v_tick, v_score, v_hash, detail, review, review_note, log_sha`;

// Columns added after the first version, for a database file made before them. Names are constants, never input.
const ADDED = [
  ['sessions', 'runs', 'INTEGER NOT NULL DEFAULT 0'], ['seasons', 'manual', 'INTEGER NOT NULL DEFAULT 0'],
  ['tickets', 'last_at', 'INTEGER'], ['tickets', 'paused_ms', 'INTEGER NOT NULL DEFAULT 0'],
  ['runs', 'claimed_at', 'INTEGER'], ['runs', 'log_sha', 'TEXT'],
];

const DAY = 86400000, HOUR = 3600000;
export const REJECTED_LOG_DAYS = 14;        // how long the order log of a rejected run is kept (its row and the log's hash stay)

export function openStore(file = ':memory:') {
  if (file !== ':memory:') mkdirSync(dirname(file), { recursive: true });
  const db = new DatabaseSync(file);
  if (file !== ':memory:') db.exec('PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 3000;');
  // An older file first gets the tables it has brought up to date, so the indexes below find their columns.
  for (const [table, column, decl] of ADDED) {
    const cols = db.prepare(`PRAGMA table_info(${table})`).all();
    if (cols.length && !cols.some(c => c.name === column)) db.exec(`ALTER TABLE ${table} ADD COLUMN ${column} ${decl}`);
  }
  db.exec(SCHEMA);

  const cache = new Map();
  const st = sql => { let s = cache.get(sql); if (!s) { s = db.prepare(sql); cache.set(sql, s); } return s; };
  const get = (sql, ...a) => st(sql).get(...a);
  const all = (sql, ...a) => st(sql).all(...a);
  const run = (sql, ...a) => st(sql).run(...a);

  return {
    close() { cache.clear(); db.close(); },

    // Run fn inside one transaction.
    tx(fn) {
      db.exec('BEGIN IMMEDIATE');
      try { const v = fn(); db.exec('COMMIT'); return v; }
      catch (e) { db.exec('ROLLBACK'); throw e; }
    },

    // ---- sessions ----
    session: id => get('SELECT id, created_at, runs FROM sessions WHERE id = ?', id),
    sessionRan: id => run('UPDATE sessions SET runs = runs + 1 WHERE id = ?', id),
    addSession: (id, at) => run('INSERT INTO sessions (id, created_at, last_seen) VALUES (?, ?, ?)', id, at, at),
    touchSession: (id, at) => run('UPDATE sessions SET last_seen = ? WHERE id = ?', at, id),

    // ---- seasons ----
    season: id => get('SELECT * FROM seasons WHERE id = ?', id),
    // The season that covers t: one made by hand before the month's own, then the later start.
    seasonAt: t => get('SELECT * FROM seasons WHERE starts_at <= ? AND ends_at > ? ORDER BY manual DESC, starts_at DESC, id LIMIT 1', t, t),
    addSeason: s => run(`INSERT OR IGNORE INTO seasons (id, name, starts_at, ends_at, rules_version, board_size, state, manual)
      VALUES (?, ?, ?, ?, ?, ?, 'open', ?)`, s.id, s.name, s.starts_at, s.ends_at, s.rules_version, s.board_size, s.manual ? 1 : 0).changes,
    // For the board copy (GET /api/backup): the seasons that ended after t, and the verified runs and bans to keep.
    seasonsSince: t => all('SELECT * FROM seasons WHERE ends_at > ? ORDER BY starts_at, id', t),
    restoreSeason(s) {
      const added = run(`INSERT OR IGNORE INTO seasons (id, name, starts_at, ends_at, rules_version, board_size, state, manual)
        VALUES (?, ?, ?, ?, ?, ?, ?, ?)`, s.id, s.name, s.starts_at, s.ends_at, s.rules_version, s.board_size, s.state, s.manual ? 1 : 0).changes;
      if (s.state !== 'open') run("UPDATE seasons SET state = ? WHERE id = ? AND state = 'open'", s.state, s.id);
      return added;
    },
    verifiedSince: t => all(`SELECT r.id, r.season, r.address, r.device, r.network, r.build, r.wave, r.score, r.submitted_at, r.verified_at, r.review
      FROM runs r JOIN seasons s ON s.id = r.season WHERE r.status = 'verified' AND s.ends_at > ? ORDER BY r.submitted_at, r.id`, t),
    bans: () => all('SELECT kind, value, reason, at FROM bans ORDER BY kind, value'),
    restoreBan: b => run('INSERT OR IGNORE INTO bans (kind, value, reason, at) VALUES (?, ?, ?, ?)', b.kind, b.value, b.reason, b.at).changes,
    freezeSeason: id => run("UPDATE seasons SET state = 'frozen' WHERE id = ? AND state = 'open'", id).changes,

    // ---- builds ----
    build: id => get('SELECT * FROM builds WHERE id = ?', id),
    builds: () => all('SELECT * FROM builds ORDER BY added_at, id'),
    setBuild(id, state, at) {
      run(`INSERT INTO builds (id, state, added_at, changed_at) VALUES (?, ?, ?, ?)
        ON CONFLICT (id) DO UPDATE SET changed_at = CASE WHEN state = excluded.state THEN changed_at ELSE excluded.changed_at END,
        state = excluded.state`, id, state, at, at);
    },

    // ---- tickets and wave reports ----
    ticket: id => get('SELECT * FROM tickets WHERE id = ?', id),
    addTicket: t => run(`INSERT INTO tickets (id, session, device, network, address, build, season, seed, rules, issued_at, expires_at)
      VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`, t.id, t.session, t.device, t.network, t.address, t.build, t.season, t.seed, t.rules, t.issued_at, t.expires_at),
    abandonTickets: session => run("UPDATE tickets SET state = 'abandoned' WHERE session = ? AND state = 'active'", session).changes,
    setTicket: (id, state, reason, runId) => run('UPDATE tickets SET state = ?, reason = ?, run = ? WHERE id = ?', state, reason, runId, id),
    dropTicket(id) {
      run('DELETE FROM wave_reports WHERE ticket = ?', id);
      run('DELETE FROM tickets WHERE id = ?', id);
    },
    // paused: the pause the ticket has used up to this report, by the server's clock.
    addWave(w, paused) {
      run('INSERT INTO wave_reports (ticket, wave, tick, hash, score, at) VALUES (?, ?, ?, ?, ?, ?)', w.ticket, w.wave, w.tick, w.hash, w.score, w.at);
      run('UPDATE tickets SET last_wave = ?, last_tick = ?, last_score = ?, last_at = ?, paused_ms = ? WHERE id = ?', w.wave, w.tick, w.score, w.at, paused, w.ticket);
    },
    wave: (ticket, wave) => get('SELECT wave, tick, hash, score, at FROM wave_reports WHERE ticket = ? AND wave = ?', ticket, wave),
    waves: ticket => all('SELECT wave, tick, hash, score, at FROM wave_reports WHERE ticket = ? ORDER BY wave', ticket),

    // ---- tickets per season: issued, and spent on a submit (whatever its answer), per address, device hash and
    // network. Kept for the season (no sweep): many tickets and few runs is seed fishing or runs played side by side.
    ticketIssued: (season, kind, key) => run(`INSERT INTO ticket_counts (season, kind, key, issued) VALUES (?, ?, ?, 1)
      ON CONFLICT (season, kind, key) DO UPDATE SET issued = issued + 1`, season, kind, key),
    ticketSpent: (season, kind, key) => run(`INSERT INTO ticket_counts (season, kind, key, submitted) VALUES (?, ?, ?, 1)
      ON CONFLICT (season, kind, key) DO UPDATE SET submitted = submitted + 1`, season, kind, key),
    ticketCounts: (season, kind, key) => get('SELECT issued, submitted FROM ticket_counts WHERE season = ? AND kind = ? AND key = ?', season, kind, key)
      ?? { issued: 0, submitted: 0 },

    // ---- counters (per UTC day; kinds that start with 'h:' per hour) ----
    count: (kind, key, day) => get('SELECT n FROM counters WHERE kind = ? AND key = ? AND day = ?', kind, key, day)?.n ?? 0,
    bump: (kind, key, day) => run(`INSERT INTO counters (kind, key, day, n) VALUES (?, ?, ?, 1)
      ON CONFLICT (kind, key, day) DO UPDATE SET n = n + 1`, kind, key, day),

    // ---- runs ----
    run: id => get(`SELECT ${RUN} FROM runs WHERE id = ?`, id),
    runLog: id => get('SELECT log FROM run_logs WHERE run = ?', id)?.log ?? '',
    addRun(r, log, sha) {
      run(`INSERT INTO runs (id, ticket, season, address, session, device, network, build, seed, rules, wave, tick, score, hash, status, submitted_at, issued_at, log_sha)
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 'pending', ?, ?, ?)`,
        r.id, r.ticket, r.season, r.address, r.session, r.device, r.network, r.build, r.seed, r.rules, r.wave, r.tick, r.score, r.hash, r.submitted_at, r.issued_at, sha);
      run('INSERT INTO run_logs (run, log) VALUES (?, ?)', r.id, log);
    },
    // A run from a saved board (POST /api/admin/restore): already verified, so it goes straight onto the board. A run
    // this server already holds is left as it is. Returns 1 when the run was added.
    restoreRun: r => run(`INSERT OR IGNORE INTO runs (id, ticket, season, address, session, device, network, build, seed, rules,
        wave, tick, score, hash, status, submitted_at, issued_at, verified_at, review)
      VALUES (?, ?, ?, ?, 'restored', ?, ?, ?, 0, 0, ?, 0, ?, '', 'verified', ?, ?, ?, ?)`,
      r.id, 'restored-' + r.id, r.season, r.address, r.device, r.network, r.build, r.wave, r.score, r.submitted_at, r.submitted_at,
      r.verified_at, r.review).changes,
    // Runs not judged yet (waiting or parked) from one session, from one network.
    waitingOf: (session, network) => ({
      session: get("SELECT COUNT(*) AS n FROM runs WHERE session = ? AND status IN ('pending', 'stuck')", session).n,
      network: get("SELECT COUNT(*) AS n FROM runs WHERE network = ? AND status IN ('pending', 'stuck')", network).n,
    }),
    // The next run to replay: one nobody holds, tried the fewest times; then the network that was
    // served longest ago, so one source cannot keep the worker to itself; then the oldest.
    nextPending: (t, maxAttempts) => get(`SELECT ${RUN} FROM runs AS r WHERE status = 'pending' AND attempts < ? AND (claimed_until IS NULL OR claimed_until < ?)
      ORDER BY attempts, COALESCE((SELECT MAX(o.claimed_at) FROM runs AS o WHERE o.network = r.network), 0), submitted_at, rowid LIMIT 1`, maxAttempts, t),
    claimRun: (id, at, until) => run('UPDATE runs SET claimed_at = ?, claimed_until = ?, attempts = attempts + 1 WHERE id = ?', at, until, id),
    // The worker could not judge it: the claim is given back and the reason kept.
    unclaimRun: (id, detail) => run("UPDATE runs SET claimed_until = NULL, detail = ? WHERE id = ? AND status = 'pending'", detail, id).changes,
    // Pending runs that have used up their attempts and are held by nobody.
    spentRuns: (t, maxAttempts) => all(`SELECT id, season, detail FROM runs WHERE status = 'pending' AND attempts >= ?
      AND (claimed_until IS NULL OR claimed_until < ?)`, maxAttempts, t),
    parkRun: id => run("UPDATE runs SET status = 'stuck', claimed_until = NULL WHERE id = ? AND status = 'pending'", id).changes,
    requeueRun: id => run("UPDATE runs SET status = 'pending', attempts = 0, claimed_until = NULL WHERE id = ? AND status = 'stuck'", id).changes,
    resolveRun: (id, status, v, at) => run(`UPDATE runs SET status = ?, verified_at = ?, claimed_until = NULL,
      v_ok = ?, v_wave = ?, v_tick = ?, v_score = ?, v_hash = ?, detail = ? WHERE id = ? AND status IN ('pending', 'stuck')`,
      status, at, v.ok ? 1 : 0, v.wave, v.tick, v.score, v.hash, v.detail, id).changes,
    removeRun: id => run("UPDATE runs SET status = 'removed', claimed_until = NULL WHERE id = ? AND status IN ('pending', 'verified', 'stuck')", id).changes,
    reviewRun: (id, verdict, note) => run('UPDATE runs SET review = ?, review_note = ? WHERE id = ?', verdict, note, id).changes,
    bestVerified: (season, address) => get("SELECT MAX(score) AS score FROM runs WHERE season = ? AND address = ? AND status = 'verified'", season, address)?.score ?? null,

    // The board: each address's best verified run, best first, earlier submission first on a tie.
    // Only replayed runs are in it: a claim nobody has replayed takes no place and hides nothing.
    board: (season, size) => all(`SELECT id, address, score, wave, submitted_at, verified_at, status, device, network, review FROM (
        SELECT id, address, score, wave, submitted_at, verified_at, status, device, network, review, rowid AS n,
          ROW_NUMBER() OVER (PARTITION BY address ORDER BY score DESC, submitted_at ASC, rowid ASC) AS place
        FROM runs WHERE season = ? AND status = 'verified')
      WHERE place = 1 ORDER BY score DESC, submitted_at ASC, n ASC LIMIT ?`, season, size),
    // Runs waiting for their replay, in the order they came in.
    pendingList: (season, limit) => all(`SELECT address, score, wave, submitted_at FROM runs
      WHERE season = ? AND status = 'pending' ORDER BY submitted_at, rowid LIMIT ?`, season, limit),
    // Every run of a season that is not judged yet, waiting or parked, for the export.
    unsettled: season => all(`SELECT id, address, score, status, device, network FROM runs
      WHERE season = ? AND status IN ('pending', 'stuck') ORDER BY submitted_at, rowid LIMIT 5000`, season),

    // ---- strikes, flags, bans, admin log ----
    strike(season, kind, key) {
      run(`INSERT INTO strikes (season, kind, key, n) VALUES (?, ?, ?, 1)
        ON CONFLICT (season, kind, key) DO UPDATE SET n = n + 1`, season, kind, key);
      return get('SELECT n FROM strikes WHERE season = ? AND kind = ? AND key = ?', season, kind, key).n;
    },
    addFlag: f => run('INSERT INTO flags (season, kind, key, run, reason, at) VALUES (?, ?, ?, ?, ?, ?)', f.season, f.kind, f.key, f.run, f.reason, f.at),
    // networks: for a flag on a device hash, how many networks its rejected runs came from (the device
    // string is the client's to choose, so one hash seen from many networks may be many people).
    flags: () => all(`SELECT f.id, f.season, f.kind, f.key, f.run, f.reason, f.at, COALESCE(s.n, 0) AS strikes,
        (SELECT COUNT(*) FROM bans b WHERE b.kind = f.kind AND b.value = f.key) AS banned,
        (SELECT r.status FROM runs r WHERE r.id = f.run) AS runStatus,
        CASE WHEN f.kind = 'device' THEN (SELECT COUNT(DISTINCT r.network) FROM runs r
          WHERE r.season = f.season AND r.device = f.key AND r.status = 'rejected') END AS networks
      FROM flags f LEFT JOIN strikes s ON s.season = f.season AND s.kind = f.kind AND s.key = f.key ORDER BY f.id DESC LIMIT 500`),
    ban: (kind, value) => get('SELECT kind, value, reason, at FROM bans WHERE kind = ? AND value = ?', kind, value),
    addBan: (kind, value, reason, at) => run(`INSERT INTO bans (kind, value, reason, at) VALUES (?, ?, ?, ?)
      ON CONFLICT (kind, value) DO UPDATE SET reason = excluded.reason, at = excluded.at`, kind, value, reason, at),
    adminLog: (at, action, detail, network) => run('INSERT INTO admin_log (at, action, detail, network) VALUES (?, ?, ?, ?)', at, action, detail, network),
    adminLogRows: () => all('SELECT id, at, action, detail FROM admin_log ORDER BY id'),

    // ---- housekeeping: tickets that never became a run, old counters, idle sessions, logs of rejected runs ----
    sweep(t) {
      const old = t - 2 * DAY;
      run('DELETE FROM wave_reports WHERE ticket IN (SELECT id FROM tickets WHERE issued_at < ? AND run IS NULL)', old);
      run('DELETE FROM tickets WHERE issued_at < ? AND run IS NULL', old);
      // Counters of kind 'h:...' count by the hour, the others by the day.
      run("DELETE FROM counters WHERE kind NOT LIKE 'h:%' AND day < ?", Math.floor(t / DAY) - 7);
      run("DELETE FROM counters WHERE kind LIKE 'h:%' AND day < ?", Math.floor(t / HOUR) - 48);
      run('DELETE FROM sessions WHERE last_seen < ?', t - 400 * DAY);
      // A rejected run stays as evidence (its row, the replay's result, the hash of its log); the log itself goes.
      run("DELETE FROM run_logs WHERE run IN (SELECT id FROM runs WHERE status = 'rejected' AND verified_at < ?)", t - REJECTED_LOG_DAYS * DAY);
    },
    // Bytes the database takes.
    size: () => get('SELECT page_count * page_size AS n FROM pragma_page_count(), pragma_page_size()').n,

    // For tests and the README's "what is kept" claim.
    countRows: table => {
      const sql = { runs: 'SELECT COUNT(*) AS n FROM runs', tickets: 'SELECT COUNT(*) AS n FROM tickets',
        run_logs: 'SELECT COUNT(*) AS n FROM run_logs', wave_reports: 'SELECT COUNT(*) AS n FROM wave_reports',
        sessions: 'SELECT COUNT(*) AS n FROM sessions' }[table];
      if (!sql) throw new Error('unknown table');
      return get(sql).n;
    },
  };
}
