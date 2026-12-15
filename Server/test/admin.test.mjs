// The admin API: token only in the Authorization header, the export and its overlap report,
// review, freeze, and the log of every action.

import test from 'node:test';
import assert from 'node:assert/strict';
import { startServer, newPlayer, newDevice, call, verifyOnce, devHash, netHash } from '../testkit/helpers.mjs';
import { simulate } from '../testkit/fakegame/sim.mjs';

async function server(t, opts) {
  const srv = await startServer(opts);
  t.after(() => srv.close());
  return srv;
}

const ADMIN = [
  ['GET', '/api/admin/export'], ['GET', '/api/admin/flags'], ['POST', '/api/admin/ban'], ['POST', '/api/admin/review'],
  ['POST', '/api/admin/season/freeze'], ['POST', '/api/admin/season'], ['POST', '/api/admin/build'], ['POST', '/api/admin/restore'],
];

test('admin without the token: 401 on every admin route, and a token in the query string is not read', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);
  const run = await p.playRun(1);
  const id = (await p.submit(run.claim)).json.run;
  const token = srv.admin.Authorization.slice(7);

  for (const [method, path] of ADMIN) {
    const body = method === 'POST' ? { run: id, verdict: 'remove', season: '2026-12', kind: 'address', value: p.address, build: 'fake-1', state: 'retired' } : undefined;
    for (const headers of [{}, { Authorization: 'Bearer wrong-token-000000000000' }, { Authorization: 'Bearer ' }, { Authorization: token },
      { Authorization: 'Basic ' + token }, srv.verifier, { Cookie: 'token=' + token }, { 'X-Admin-Token': token }]) {
      const r = await call(srv, method, path, body, headers);
      assert.equal(r.status, 401, `${method} ${path} ${JSON.stringify(headers)}`);
      assert.deepEqual(r.json, { ok: false, reason: 'unauthorized' });
    }
    const q = await call(srv, method, `${path}?token=${token}&access_token=${token}&authorization=Bearer%20${token}`, body);
    assert.equal(q.status, 401, `${method} ${path} with the token in the query string`);
  }
  // Nothing happened: the run is still waiting, the season open, the build active, nothing logged.
  assert.equal((await call(srv, 'GET', '/api/leaderboard')).json.pending.length, 1);
  assert.equal((await call(srv, 'GET', '/api/season')).json.season.frozen, false);
  assert.deepEqual((await call(srv, 'GET', '/api/season')).json.builds, ['fake-1']);
  assert.equal((await newPlayer(srv, { address: p.address }).ticket()).status, 200);
  assert.deepEqual(srv.store.adminLogRows(), []);
});

test('admin export: the verified top with full addresses, and who shares a device or a network', async t => {
  const srv = await server(t);
  const shared = newDevice();
  // A and B: one device, two networks. C: A's network, its own device. D: its own device and network.
  // E: A's device on D's network, still pending.
  const a = newPlayer(srv, { device: shared, ip: '198.51.100.10' });
  const b = newPlayer(srv, { device: shared, ip: '203.0.113.10' });
  const c = newPlayer(srv, { ip: '198.51.100.99' });
  const d = newPlayer(srv, { ip: '192.0.2.10' });
  const e = newPlayer(srv, { device: shared, ip: '192.0.2.200' });
  const ids = {}, scores = {};
  for (const [name, p, skill] of [['a', a, 3], ['b', b, 2], ['c', c, 1], ['d', d, 0]]) {
    const run = await p.playRun(skill);
    ids[name] = (await p.submit(run.claim)).json.run;
    scores[name] = run.result.score;
    assert.equal((await verifyOnce(srv, simulate)).answer.status, 'verified');
    srv.clock.advance(1000);
  }
  const runE = await e.playRun(1);
  ids.e = (await e.submit({ ...runE.claim, score: 123456 })).json.run;          // not replayed yet
  // D fishes for seeds: three more tickets, none played.
  for (let i = 0; i < 3; i++) assert.equal((await d.ticket()).status, 200);

  const r = await call(srv, 'GET', '/api/admin/export?season=2026-12&format=json', undefined, srv.admin);
  assert.equal(r.status, 200);
  const rows = r.json.entries;
  // Verified only, best first, ranked 1..n, with the full address.
  const order = ['a', 'b', 'c', 'd'].sort((x, y) => scores[y] - scores[x]);
  assert.deepEqual(rows.map(x => x.run), order.map(n => ids[n]));
  assert.deepEqual(rows.map(x => x.rank), [1, 2, 3, 4]);
  const byRun = Object.fromEntries(rows.map(x => [x.run, x]));
  const A = byRun[ids.a], B = byRun[ids.b], C = byRun[ids.c], D = byRun[ids.d];
  assert.equal(A.address, a.address);
  assert.equal(A.score, scores.a);
  assert.equal(typeof A.wave, 'number');
  assert.ok(A.submittedAt > 0 && A.verifiedAt >= A.submittedAt);
  // Hashes, never the raw device string or address of the network.
  assert.equal(A.device, devHash(shared));
  assert.equal(A.network, netHash('198.51.100.0/24'));
  assert.ok(!r.text.includes(shared) && !r.text.includes('198.51.100'));

  const overlap = x => x.overlaps.map(o => `${o.address}:${o.shared.join('+')}:${o.status}`).sort();
  assert.deepEqual(overlap(A), [`${b.address}:device:verified`, `${c.address}:network:verified`, `${e.address}:device:pending`].sort());
  assert.deepEqual(overlap(B), [`${a.address}:device:verified`, `${e.address}:device:pending`].sort());
  assert.deepEqual(overlap(C), [`${a.address}:network:verified`]);
  assert.deepEqual(overlap(D), [`${e.address}:network:pending`]);
  assert.equal(A.overlaps.find(o => o.address === b.address).run, ids.b);

  // The fishing report: the season's tickets issued and spent on a submit, by address, device hash and network.
  assert.deepEqual(A.tickets, { address: { issued: 1, submitted: 1 }, device: { issued: 3, submitted: 3 }, network: { issued: 2, submitted: 2 } });
  assert.deepEqual(D.tickets, { address: { issued: 4, submitted: 1 }, device: { issued: 4, submitted: 1 }, network: { issued: 5, submitted: 2 } });

  // The same as CSV.
  const csv = await call(srv, 'GET', '/api/admin/export?season=2026-12&format=csv', undefined, srv.admin);
  assert.equal(csv.status, 200);
  assert.match(csv.headers.get('content-type'), /^text\/csv/);
  const lines = csv.text.trim().split('\r\n');
  assert.equal(lines[0], 'rank,address,score,wave,run,submitted_at,verified_at,review,device,network,overlaps,tickets_address,tickets_device,tickets_network');
  assert.equal(lines.length, 5);
  const first = lines[1].split(',');
  assert.deepEqual(first.slice(0, 5), ['1', byRun[rows[0].run].address, String(rows[0].score), String(rows[0].wave), rows[0].run]);
  assert.match(first[5], /^2026-12-09T/);
  const lineA = lines.find(l => l.includes(a.address + ','));
  assert.ok(lineA.includes(`${b.address} run ${ids.b} verified ${scores.b} (device)`));
  assert.ok(lineA.includes(`${c.address} run ${ids.c} verified ${scores.c} (network)`));
  assert.ok(lines.find(l => l.includes(d.address + ',')).endsWith(',4 issued / 1 submitted,4 issued / 1 submitted,5 issued / 2 submitted'));

  // The default season is the current one; unknown seasons and formats are refused.
  assert.equal((await call(srv, 'GET', '/api/admin/export', undefined, srv.admin)).json.entries.length, 4);
  assert.equal((await call(srv, 'GET', '/api/admin/export?season=1999-01', undefined, srv.admin)).status, 404);
  assert.equal((await call(srv, 'GET', '/api/admin/export?format=xml', undefined, srv.admin)).status, 400);

  // Every one of those reads is in the admin log.
  assert.deepEqual(srv.store.adminLogRows().map(x => x.action), ['export', 'export', 'export']);
});

test('admin review, season freeze and season by hand; each action is logged', async t => {
  const srv = await server(t);
  const a = newPlayer(srv), b = newPlayer(srv);
  const ra = await a.playRun(2), rb = await b.playRun(1);
  const ida = (await a.submit(ra.claim)).json.run;
  const idb = (await b.submit(rb.claim)).json.run;
  await verifyOnce(srv, simulate);
  await verifyOnce(srv, simulate);
  const boardRuns = async () => (await call(srv, 'GET', '/api/leaderboard')).json.entries.map(e => e.run);
  assert.deepEqual(await boardRuns(), [ida, idb]);

  // 'ok' keeps the entry and shows in the export; 'remove' takes it off the board and out of the public runs.
  assert.equal((await call(srv, 'POST', '/api/admin/review', { run: ida, verdict: 'ok', note: 'watched the replay' }, srv.admin)).status, 200);
  assert.equal((await call(srv, 'GET', '/api/admin/export', undefined, srv.admin)).json.entries[0].review, 'ok');
  assert.equal((await call(srv, 'POST', '/api/admin/review', { run: idb, verdict: 'remove', note: 'scripted inputs' }, srv.admin)).status, 200);
  assert.deepEqual(await boardRuns(), [ida]);
  assert.equal((await call(srv, 'GET', '/api/runs/' + idb)).status, 404);
  assert.equal(srv.store.run(idb).status, 'removed');
  assert.equal((await call(srv, 'POST', '/api/admin/review', { run: ida, verdict: 'maybe' }, srv.admin)).status, 400);
  assert.equal((await call(srv, 'POST', '/api/admin/review', { run: 'f'.repeat(24), verdict: 'ok' }, srv.admin)).status, 404);

  // Freeze: the board stays readable, no ticket is issued, and a run in hand is not taken.
  const c = newPlayer(srv);
  const rc = await c.playRun(3);
  const fr = await call(srv, 'POST', '/api/admin/season/freeze', { season: '2026-12' }, srv.admin);
  assert.equal(fr.status, 200);
  assert.equal(fr.json.season.frozen, true);
  assert.equal((await call(srv, 'GET', '/api/season')).json.season.frozen, true);
  assert.equal((await newPlayer(srv).ticket()).json.reason, 'season_frozen');
  assert.deepEqual((await c.submit(rc.claim)).json, { status: 'rejected', reason: 'season_frozen' });
  assert.deepEqual(await boardRuns(), [ida]);
  assert.equal((await call(srv, 'POST', '/api/admin/season/freeze', { season: 'nope' }, srv.admin)).status, 404);

  // A season made by hand for next month, with its own board size; the old board is still there by id.
  srv.clock.advance(25 * 86400000);                                    // 3 January 2027
  const made = await call(srv, 'POST', '/api/admin/season', { id: 'launch', name: 'Launch season', startsAt: Date.UTC(2027, 0, 1), endsAt: Date.UTC(2027, 0, 15), boardSize: 5 }, srv.admin);
  assert.equal(made.status, 200);
  const now = (await call(srv, 'GET', '/api/season')).json;
  assert.equal(now.season.id, 'launch');
  assert.equal(now.rules.boardSize, 5);
  assert.equal((await newPlayer(srv).ticket()).json.season, 'launch');
  assert.equal((await call(srv, 'POST', '/api/admin/season', { id: 'launch', name: 'again', startsAt: 1, endsAt: 2 }, srv.admin)).status, 409);
  assert.equal((await call(srv, 'POST', '/api/admin/season', { id: 'x', name: 'backwards', startsAt: 5, endsAt: 5 }, srv.admin)).status, 400);
  const old = (await call(srv, 'GET', '/api/leaderboard?season=2026-12')).json;
  assert.equal(old.season.frozen, true);
  assert.equal(old.entries.length, 1);
  assert.deepEqual((await call(srv, 'GET', '/api/leaderboard')).json.entries, []);

  const log = srv.store.adminLogRows();
  assert.deepEqual(log.map(x => x.action), ['review', 'export', 'review', 'season/freeze', 'season']);
  assert.deepEqual(JSON.parse(log[2].detail), { run: idb, verdict: 'remove', note: 'scripted inputs' });
  assert.ok(log.every(x => x.at > 0));
});

test('a ban is written to the admin log with what was banned', async t => {
  const srv = await server(t);
  const p = newPlayer(srv, { ip: '198.51.100.10' });
  const run = await p.playRun(1);
  const id = (await p.submit(run.claim)).json.run;
  await call(srv, 'POST', '/api/admin/ban', { run: id, reason: 'reason text' }, srv.admin);
  const log = srv.store.adminLogRows();
  assert.equal(log.length, 1);
  assert.equal(log[0].action, 'ban');
  assert.deepEqual(JSON.parse(log[0].detail), { run: id, device: devHash(p.device), network: netHash('198.51.100.0/24'), reason: 'reason text' });
});

test('restore: an exported board goes back onto a fresh server, once, and bad entries are refused', async t => {
  const a = await server(t);
  const p = newPlayer(a);
  const run = await p.playRun(2);
  await p.submit(run.claim);
  await verifyOnce(a, simulate);
  const out = (await call(a, 'GET', '/api/admin/export', undefined, a.admin)).json;
  assert.equal(out.entries.length, 1);
  const board = (await call(a, 'GET', '/api/leaderboard')).json;

  const b = await server(t);
  assert.equal((await call(b, 'GET', '/api/leaderboard')).json.entries.length, 0);
  const body = { season: out.season.id, entries: out.entries };
  const r = await call(b, 'POST', '/api/admin/restore', body, b.admin);
  assert.equal(r.status, 200);
  assert.equal(r.json.added, 1);
  const again = await call(b, 'POST', '/api/admin/restore', body, b.admin);
  assert.equal(again.json.added, 0);
  const back = (await call(b, 'GET', '/api/leaderboard')).json;
  assert.deepEqual(back.entries.map(x => [x.address, x.score, x.wave]), board.entries.map(x => [x.address, x.score, x.wave]));

  const bad = await call(b, 'POST', '/api/admin/restore', { season: out.season.id, entries: [{ ...out.entries[0], score: -5 }] }, b.admin);
  assert.equal(bad.status, 400);
});
