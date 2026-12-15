// The ranked flow over real HTTP: the honest path, then one test per cheat.
// The verifier here is a simulated worker (the same simulation in Node); verify.test.mjs uses real Chrome.

import test from 'node:test';
import assert from 'node:assert/strict';
import { startServer, newPlayer, call, verifyOnce, devHash, netHash, today, BUILD } from '../testkit/helpers.mjs';
import { simulate, play } from '../testkit/fakegame/sim.mjs';

async function server(t, opts) {
  const srv = await startServer(opts);
  t.after(() => srv.close());
  return srv;
}
const board = async srv => (await call(srv, 'GET', '/api/leaderboard')).json;

test('season: this UTC month, made on demand, with the rules and the active builds', async t => {
  const srv = await server(t);
  const r = await call(srv, 'GET', '/api/season');
  assert.equal(r.status, 200);
  assert.deepEqual(r.json.season, { id: '2026-12', name: 'Season 2026-12', startsAt: Date.UTC(2026, 11, 1), endsAt: Date.UTC(2027, 0, 1), frozen: false, ended: false, finalAt: Date.UTC(2027, 0, 1), daily: false });
  assert.deepEqual(r.json.rules, { version: 1, boardSize: 100, rewards: [] });
  assert.deepEqual(r.json.builds, [BUILD]);
});

test('honest run: ticket, waves, submit, pending, replay, verified, public summary', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);

  const tk = await p.ticket();
  assert.equal(tk.status, 200);
  assert.match(tk.headers.getSetCookie()[0], /^horde_sid=[0-9a-f]{32}; Path=\/; HttpOnly; SameSite=Lax/);
  assert.ok(Number.isInteger(tk.json.seed) && tk.json.seed >= 0 && tk.json.seed < 2 ** 32);
  assert.equal(tk.json.season, '2026-12');
  assert.equal(tk.json.expiresAt - tk.json.issuedAt, 3 * 3600 * 1000);
  assert.match(tk.json.sig, /^[0-9a-f]{64}$/);

  const run = await p.playRun(2);        // a second ticket; the first is given up
  const sub = await p.submit(run.claim);
  assert.equal(sub.status, 200);
  assert.equal(sub.json.status, 'pending');
  assert.match(sub.json.run, /^[0-9a-f]{24}$/);

  // Pending: listed apart from the board, no rank, not public as a run yet.
  let b = await board(srv);
  assert.deepEqual(b.entries, []);
  assert.deepEqual(b.pending, [{ address: p.address.slice(0, 4) + '..' + p.address.slice(-4), score: run.result.score, wave: run.result.wave, at: srv.clock.t }]);
  assert.equal((await call(srv, 'GET', '/api/runs/' + sub.json.run)).status, 404);

  // The verifier's job carries what a replay needs and what the player claimed.
  const v = await verifyOnce(srv, simulate);
  assert.equal(v.job.run, sub.json.run);
  assert.equal(v.job.seed, run.ticket.seed);
  assert.equal(v.job.build, BUILD);
  assert.deepEqual(v.job.rules, { version: 1, boardSize: 100 });
  assert.equal(v.job.log, run.log);
  assert.deepEqual(v.job.claimed, { wave: run.result.wave, tick: run.result.tick, score: run.result.score, hash: run.result.hash });
  assert.deepEqual(v.job.waves, run.result.waves);
  assert.deepEqual(v.answer, { status: 'verified', run: sub.json.run });

  b = await board(srv);
  assert.deepEqual(b.pending, []);
  assert.equal(b.entries[0].status, 'verified');
  assert.equal(b.entries[0].rank, 1);
  assert.equal(b.entries[0].run, sub.json.run);
  assert.equal(b.cutoff, 0);

  const pub = await call(srv, 'GET', '/api/runs/' + sub.json.run);
  assert.equal(pub.status, 200);
  assert.equal(pub.json.score, run.result.score);
  assert.equal(pub.json.address, p.address.slice(0, 4) + '..' + p.address.slice(-4));
  assert.equal(pub.json.waves.length, run.result.waves.length);
  assert.deepEqual(pub.json.result, { ok: true, wave: run.result.wave, tick: run.result.tick, score: run.result.score, hash: run.result.hash, detail: '' });
  assert.equal(pub.json.log, undefined);
  assert.equal((await call(srv, 'GET', '/api/runs/' + sub.json.run + '?log=1')).json.log, run.log);

  // A result for a run that is no longer pending is refused.
  const again = await call(srv, 'POST', '/api/verify/result', { run: sub.json.run, ok: true, wave: 1, tick: 1, score: 1, hash: 'x' }, srv.verifier);
  assert.equal(again.status, 409);
});

test('cheat: forged signature', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);
  const run = await p.playRun(1);
  const [id, tag] = run.claim.ticket.split('.');
  const flip = s => (s[0] === '0' ? '1' : '0') + s.slice(1);

  // A ticket string whose tag is wrong, one made up from nothing, the bare id, and a wrong sig field.
  for (const ticket of [id + '.' + flip(tag), flip(id) + '.' + tag, 'f'.repeat(32) + '.' + 'f'.repeat(32), id]) {
    const r = await p.submit({ ...run.claim, ticket });
    assert.deepEqual(r.json, { status: 'rejected', reason: 'bad_signature' });
  }
  const r = await p.submit({ ...run.claim, sig: flip(run.ticket.sig) });
  assert.deepEqual(r.json, { status: 'rejected', reason: 'bad_signature' });
  const w = await p.call('POST', '/api/ranked/wave', { ticket: id + '.' + flip(tag), wave: 9, tick: 9999, hash: 'aa', score: 1 });
  assert.equal(w.status, 403);
  assert.equal(w.json.reason, 'bad_signature');

  // None of that spent the real ticket: the honest submit, with the right sig, still goes through.
  assert.equal((await p.submit({ ...run.claim, sig: run.ticket.sig })).json.status, 'pending');
  assert.equal(srv.store.countRows('runs'), 1);
});

test("cheat: another session's ticket", async t => {
  const srv = await server(t);
  const owner = newPlayer(srv), thief = newPlayer(srv);
  const run = await owner.playRun(1);
  await thief.ticket();                                   // the thief has a session of its own

  assert.deepEqual((await thief.submit(run.claim)).json, { status: 'rejected', reason: 'wrong_session' });
  const w = await thief.call('POST', '/api/ranked/wave', { ticket: run.claim.ticket, wave: run.result.wave, tick: run.result.tick, hash: 'aa', score: run.result.score });
  assert.equal(w.json.reason, 'wrong_session');
  // No cookie at all is no better.
  assert.deepEqual((await call(srv, 'POST', '/api/ranked/submit', run.claim)).json, { status: 'rejected', reason: 'wrong_session' });

  assert.equal(srv.store.countRows('runs'), 0);
  assert.equal((await owner.submit(run.claim)).json.status, 'pending');
});

test('cheat: expired ticket', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);
  const run = await p.playRun(1);
  srv.clock.advance(3 * 3600 * 1000);                     // a run cannot take longer than the ticket's life
  assert.deepEqual((await p.submit(run.claim)).json, { status: 'rejected', reason: 'expired' });
  assert.equal(srv.store.countRows('runs'), 0);

  // Wave reports stop at the same moment.
  const q = newPlayer(srv);
  const tk = await q.ticket();
  srv.clock.advance(3 * 3600 * 1000 + 1);
  const w = await q.call('POST', '/api/ranked/wave', { ticket: tk.json.ticket, wave: 1, tick: 150, hash: 'aa', score: 300 });
  assert.equal(w.status, 409);
  assert.equal(w.json.reason, 'expired');
});

test('cheat: second submit on one ticket', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);
  const run = await p.playRun(2);
  assert.equal((await p.submit(run.claim)).json.status, 'pending');
  assert.deepEqual((await p.submit(run.claim)).json, { status: 'rejected', reason: 'already_submitted' });
  assert.deepEqual((await p.submit({ ...run.claim, score: run.claim.score + 1 })).json, { status: 'rejected', reason: 'already_submitted' });
  assert.equal(srv.store.countRows('runs'), 1);

  // A ticket whose submit failed a check is spent too.
  const q = newPlayer(srv);
  const r2 = await q.playRun(1);
  assert.deepEqual((await q.submit({ ...r2.claim, log: 'not a log' })).json, { status: 'rejected', reason: 'bad_log' });
  assert.deepEqual((await q.submit(r2.claim)).json, { status: 'rejected', reason: 'already_submitted' });
  assert.equal(srv.store.countRows('runs'), 1);
});

test('cheat: edited score (the replay says different)', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);
  const run = await p.playRun(2);
  const sub = await p.submit({ ...run.claim, score: run.claim.score + 5000 });
  assert.equal(sub.json.status, 'pending');
  assert.equal((await board(srv)).pending[0].score, run.claim.score + 5000);      // shown as waiting, not on the board

  const v = await verifyOnce(srv, simulate);
  assert.equal(v.replayed.score, run.result.score);
  assert.deepEqual(v.answer, { status: 'rejected', run: sub.json.run });
  assert.deepEqual([(await board(srv)).entries, (await board(srv)).pending], [[], []]);   // a rejected run never appears
  assert.equal((await call(srv, 'GET', '/api/runs/' + sub.json.run)).status, 404);
  const kept = srv.store.run(sub.json.run);                                        // kept as evidence
  assert.equal(kept.status, 'rejected');
  assert.equal(kept.v_score, run.result.score);
  assert.ok(kept.detail.length > 0);
});

test('cheat: edited log (orders that were never given)', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);
  const run = await p.playRun(1);
  // Keep the honest claim but slip extra fire orders into the log.
  const lines = run.log.split('\n');
  lines.splice(3, 0, lines[3].split(',')[0] + ',1,5');
  const sub = await p.submit({ ...run.claim, log: lines.join('\n') });
  assert.equal(sub.json.status, 'pending');
  const v = await verifyOnce(srv, simulate);
  assert.notEqual(v.replayed.hash, run.result.hash);
  assert.equal(v.answer.status, 'rejected');
  assert.deepEqual((await board(srv)).entries, []);

  // And the other way round: an honest log under a claim from a better run.
  const q = newPlayer(srv);
  const weak = await q.playRun(1);
  const strong = play(weak.ticket.seed, 3).result;
  const sub2 = await q.submit({ ...weak.claim, score: strong.score, hash: strong.hash });
  assert.equal(sub2.json.status, 'pending');
  assert.equal((await verifyOnce(srv, simulate)).answer.status, 'rejected');
});

test('cheat: more ticks than the server clock allows', async t => {
  const srv = await server(t);

  // A wave report ahead of the clock: 450 ticks one second after the ticket (at most 394 by then).
  const p = newPlayer(srv);
  const tk = (await p.ticket()).json;
  const { result } = play(tk.seed, 1);
  srv.clock.advance(1000);
  const send = w => p.call('POST', '/api/ranked/wave', { ticket: tk.ticket, wave: w.wave, tick: w.tick, hash: w.hash, score: w.score });
  assert.equal((await send(result.waves[0])).status, 200);
  assert.equal((await send(result.waves[1])).status, 200);
  const fast = await send(result.waves[2]);
  assert.equal(fast.status, 409);
  assert.equal(fast.json.reason, 'too_fast');

  // A final claim ahead of the clock: the reports were in time, the end is an hour of play ten seconds later.
  const q = newPlayer(srv);
  const tk2 = (await q.ticket()).json;
  const r2 = play(tk2.seed, 0).result;
  srv.clock.advance(5000);
  const w = r2.waves[0];
  assert.equal((await q.call('POST', '/api/ranked/wave', { ticket: tk2.ticket, wave: w.wave, tick: w.tick, hash: w.hash, score: w.score })).status, 200);
  srv.clock.advance(5000);
  const sub = await q.submit({ ticket: tk2.ticket, wave: 2, tick: 108000, score: 999999, hash: 'abcd', log: '' });
  assert.deepEqual(sub.json, { status: 'rejected', reason: 'too_fast' });
  assert.equal(srv.store.countRows('runs'), 0);

  // The same claim is fine once the wall clock has had time for it (it would then fail the replay).
  const z = newPlayer(srv);
  const tk3 = (await z.ticket()).json;
  srv.clock.advance(1150 * 1000);                         // 1150 s * 94.5 + 300 = 108,975 ticks at most
  assert.equal((await z.submit({ ticket: tk3.ticket, wave: 1, tick: 108000, score: 999999, hash: 'abcd', log: '' })).json.status, 'pending');
});

test('cheat: malformed log', async t => {
  const srv = await server(t);
  const logs = [
    'hello', '5', '5,', ',1', '5,1,', '5,1,,2', '1.5,1', '-5,1', '5,1 ', '5,0x1', '5,1\r\n6,1', '5,1\n\n6,1',
    '9,1,1\n8,1,1',                       // ticks going backwards
    '5,1,99999999999',                    // more than 10 digits
    '5,1,3000000000',                     // past 32 bits
    '5,' + Array(40).fill('1').join(','), // too many arguments
    '5,1,--2', '5,1,2-',
  ];
  let n = 0;
  for (const log of logs) {
    const p = newPlayer(srv, { ip: `10.1.${n++}.1` });
    const tk = (await p.ticket()).json;
    srv.clock.advance(60000);
    const r = await p.submit({ ticket: tk.ticket, wave: 1, tick: 100, score: 10, hash: 'abcd', log });
    assert.deepEqual(r.json, { status: 'rejected', reason: 'bad_log' }, JSON.stringify(log));
  }
  // Well-formed, but the claim ends before the last order.
  const p = newPlayer(srv, { ip: '10.2.0.1' });
  const tk = (await p.ticket()).json;
  srv.clock.advance(60000);
  assert.deepEqual((await p.submit({ ticket: tk.ticket, wave: 1, tick: 100, score: 10, hash: 'abcd', log: '50,1,2\n101,1,2' })).json, { status: 'rejected', reason: 'tick_before_log' });
  // A log that is not a string is a bad request, not a run.
  const q = newPlayer(srv, { ip: '10.2.1.1' });
  const tk2 = (await q.ticket()).json;
  assert.equal((await q.submit({ ticket: tk2.ticket, wave: 1, tick: 100, score: 10, hash: 'abcd', log: ['5,1'] })).status, 400);
  assert.equal(srv.store.countRows('runs'), 0);
});

test('cheat: wave reports out of order, repeated, or not matching the claim', async t => {
  const srv = await server(t);
  const p = newPlayer(srv);
  const tk = (await p.ticket()).json;
  srv.clock.advance(120000);
  const wave = (wave, tick, score = 100) => p.call('POST', '/api/ranked/wave', { ticket: tk.ticket, wave, tick, hash: 'h' + wave, score });
  assert.equal((await wave(2, 300)).json.reason, 'wave_order');        // wave 1 first
  assert.equal((await wave(1, 150)).status, 200);
  assert.equal((await wave(1, 150)).status, 200);                      // the same report again: a retry
  assert.equal((await wave(1, 160)).json.reason, 'wave_order');        // a different wave 1
  assert.equal((await wave(3, 450)).json.reason, 'wave_order');        // skipping wave 2
  assert.equal((await wave(2, 150)).json.reason, 'wave_order');        // the tick must grow
  assert.equal((await wave(2, 300, 500)).status, 200);
  assert.equal(srv.store.countRows('wave_reports'), 2);
  assert.equal((await wave(0, 1)).status, 400);
  assert.equal((await wave(3, 1.5)).status, 400);

  // The claim says wave 5 with two waves reported.
  assert.deepEqual((await p.submit({ ticket: tk.ticket, wave: 5, tick: 900, score: 9000, hash: 'abcd', log: '' })).json, { status: 'rejected', reason: 'wave_mismatch' });

  // A final score under the last reported one, and a final tick before it.
  const q = newPlayer(srv);
  const tk2 = (await q.ticket()).json;
  srv.clock.advance(120000);
  const rep = { ticket: tk2.ticket, wave: 1, tick: 150, hash: 'h1', score: 500 };
  assert.equal((await q.call('POST', '/api/ranked/wave', rep)).status, 200);
  assert.deepEqual((await q.submit({ ticket: tk2.ticket, wave: 2, tick: 200, score: 400, hash: 'abcd', log: '' })).json, { status: 'rejected', reason: 'wave_score' });
  const z = newPlayer(srv);
  const tk3 = (await z.ticket()).json;
  srv.clock.advance(120000);
  assert.equal((await z.call('POST', '/api/ranked/wave', { ...rep, ticket: tk3.ticket })).status, 200);
  assert.deepEqual((await z.submit({ ticket: tk3.ticket, wave: 1, tick: 140, score: 600, hash: 'abcd', log: '' })).json, { status: 'rejected', reason: 'wave_tick' });
});

test('below the cutoff: dropped, no run row, only counters; the cutoff is the lowest verified score', async t => {
  const srv = await server(t, { boardSize: 2 });
  assert.equal((await call(srv, 'GET', '/api/season')).json.rules.boardSize, 2);
  const a = newPlayer(srv), b = newPlayer(srv), c = newPlayer(srv), d = newPlayer(srv);
  const ra = await a.playRun(1), rb = await b.playRun(2);
  const ida = (await a.submit(ra.claim)).json.run;
  assert.equal((await b.submit(rb.claim)).json.status, 'pending');
  // Two runs are waiting and none is verified: the board is not full and there is no cutoff yet.
  assert.equal((await board(srv)).cutoff, 0);
  await verifyOnce(srv, simulate);
  await verifyOnce(srv, simulate);
  const cutoff = Math.min(ra.result.score, rb.result.score);
  assert.equal(cutoff, ra.result.score);
  assert.equal((await board(srv)).cutoff, cutoff);

  // A weaker run against a full board.
  const rc = await c.playRun(0);
  assert.ok(rc.result.score < cutoff);
  const tickets = srv.store.countRows('tickets'), waves = srv.store.countRows('wave_reports');
  const sub = await c.submit(rc.claim);
  assert.deepEqual(sub.json, { status: 'below', cutoff });
  assert.equal(srv.store.countRows('runs'), 2);
  assert.equal(srv.store.countRows('run_logs'), 2);
  assert.equal(srv.store.countRows('tickets'), tickets - 1);                       // the ticket is gone too
  assert.equal(srv.store.countRows('wave_reports'), waves - rc.result.waves.length);
  assert.deepEqual((await c.submit(rc.claim)).json, { status: 'rejected', reason: 'no_ticket' });
  assert.equal(srv.store.count('below:d', devHash(c.device), today(srv)), 1);                // what is kept: the counters
  assert.equal(srv.store.count('below:n', netHash('10.0.0.0/24'), today(srv)), 1);

  // Equal to the cutoff is still below. One point more is taken for replay, and changes nothing until it is verified.
  const rd = await d.playRun(1);
  assert.deepEqual((await d.submit({ ...rd.claim, score: cutoff })).json, { status: 'below', cutoff });
  const e = newPlayer(srv);
  const re = await e.playRun(3);
  assert.ok(re.result.score > cutoff);
  assert.equal((await e.submit(re.claim)).json.status, 'pending');
  let brd = await board(srv);
  assert.deepEqual([brd.entries.length, brd.pending.length, brd.cutoff], [2, 1, cutoff]);
  // Verified, it pushes the lowest entry off the board and the cutoff rises.
  assert.equal((await verifyOnce(srv, simulate)).answer.status, 'verified');
  brd = await board(srv);
  assert.equal(brd.entries.length, 2);
  assert.ok(!brd.entries.some(x => x.run === ida));
  assert.equal(brd.cutoff, Math.min(rb.result.score, re.result.score));
  assert.equal(srv.store.countRows('runs'), 3);                                     // the one pushed off is history
});

test('one entry per address: only a higher verified score replaces it, and a claim under the same address does not hide it', async t => {
  const srv = await server(t);
  const address = newPlayer(srv).address;
  const a = newPlayer(srv, { address });
  const first = await a.playRun(1);
  const id = (await a.submit(first.claim)).json.run;
  assert.equal((await verifyOnce(srv, simulate)).answer.status, 'verified');

  // The same address again with less: dropped.
  const lower = await a.playRun(0);
  assert.ok(lower.result.score < first.result.score);
  assert.deepEqual((await a.submit(lower.claim)).json, { status: 'below', cutoff: first.result.score, reason: 'own_best' });
  assert.equal(srv.store.countRows('runs'), 1);

  // Somebody else types this address and claims a huge score: it waits beside the board, the verified
  // entry stays where it is, and the claim is gone once it is rejected.
  const rival = newPlayer(srv, { address, ip: '10.9.9.9' });
  const fake = await rival.playRun(1);
  const sub = await rival.submit({ ...fake.claim, score: 99999 });
  assert.equal(sub.json.status, 'pending');
  let b = await board(srv);
  assert.deepEqual(b.entries.map(e => [e.status, e.score, e.rank, e.run]), [['verified', first.result.score, 1, id]]);
  assert.deepEqual(b.pending.map(e => e.score), [99999]);
  assert.equal((await verifyOnce(srv, simulate)).answer.status, 'rejected');
  b = await board(srv);
  assert.deepEqual([b.entries[0].status, b.entries[0].score, b.entries[0].rank, b.pending.length], ['verified', first.result.score, 1, 0]);

  // With more: the entry is replaced once it is verified, not before.
  const better = await a.playRun(3);
  assert.ok(better.result.score > first.result.score);
  assert.equal((await a.submit(better.claim)).json.status, 'pending');
  assert.equal((await board(srv)).entries[0].score, first.result.score);
  assert.equal((await verifyOnce(srv, simulate)).answer.status, 'verified');
  b = await board(srv);
  assert.equal(b.entries.length, 1);
  assert.equal(b.entries[0].score, better.result.score);
});

test('board order among verified entries: score, then the earlier submission; waiting runs are listed apart, oldest first', async t => {
  const srv = await server(t);
  // Three runs that do nothing all end on 300 points; a fourth scores more and is submitted last.
  const ps = [newPlayer(srv), newPlayer(srv), newPlayer(srv), newPlayer(srv)];
  const ids = [];
  for (let i = 0; i < 4; i++) {
    const run = await ps[i].playRun(i < 3 ? 0 : 1);
    assert.equal(run.result.score > 300, i === 3);
    srv.clock.advance(1000);
    ids.push((await ps[i].submit(run.claim)).json.run);
  }
  // Waiting: in the order they came in, without rank or run id.
  let b = await board(srv);
  const shortOf = p => p.address.slice(0, 4) + '..' + p.address.slice(-4);
  assert.deepEqual(b.pending.map(e => e.address), ps.map(shortOf));
  assert.ok(b.pending.every(e => !('rank' in e) && !('run' in e) && !('status' in e)));
  assert.deepEqual(b.entries, []);

  for (let i = 0; i < 4; i++) assert.equal((await verifyOnce(srv, simulate)).answer.status, 'verified');
  b = await board(srv);
  assert.deepEqual(b.entries.map(e => e.run), [ids[3], ids[0], ids[1], ids[2]]);
  assert.deepEqual(b.entries.map(e => e.rank), [1, 2, 3, 4]);
  assert.deepEqual(b.entries.slice(1).map(e => e.score), [300, 300, 300]);
  assert.ok(b.entries[1].at < b.entries[2].at && b.entries[2].at < b.entries[3].at);
  // The export ranks the tie the same way.
  const ex = (await call(srv, 'GET', '/api/admin/export', undefined, srv.admin)).json;
  assert.deepEqual(ex.entries.map(e => e.run), [ids[3], ids[0], ids[1], ids[2]]);
});

test('verifier queue: a claim lasts five minutes and the run\'s replay budget, then the run comes back', async t => {
  const srv = await server(t);
  const a = newPlayer(srv), b = newPlayer(srv);
  const ra = await a.playRun(1);
  const ida = (await a.submit(ra.claim)).json.run;
  srv.clock.advance(1000);
  const rb = await b.playRun(1);
  const idb = (await b.submit(rb.claim)).json.run;

  const next = () => call(srv, 'POST', '/api/verify/next', undefined, srv.verifier);
  const first = await next();
  assert.equal(first.json.run, ida);
  assert.equal(first.json.attempt, 1);
  assert.equal(first.json.budgetMs, 60000 + Math.ceil(ra.result.tick / 150 * 1000));   // a minute and 150 ticks a second
  const second = await next();
  assert.equal(second.json.run, idb);
  assert.equal((await next()).status, 204);
  // The run with the shorter budget comes back first, and not a millisecond early.
  const sooner = first.json.budgetMs <= second.json.budgetMs ? first.json : second.json;
  srv.clock.advance(5 * 60 * 1000 + sooner.budgetMs);
  assert.equal((await next()).status, 204);                // still held
  srv.clock.advance(1);
  const again = await next();
  assert.equal(again.json.run, sooner.run);                // nobody answered: it is handed out again
  assert.equal(again.json.attempt, 2);

  assert.equal((await call(srv, 'POST', '/api/verify/next')).status, 401);
  assert.equal((await call(srv, 'POST', '/api/verify/next', undefined, srv.admin)).status, 401);   // the admin token is not the verifier's
  assert.equal((await call(srv, 'POST', '/api/verify/result', { run: ida, ok: true }, srv.verifier)).status, 400);
  assert.equal((await call(srv, 'POST', '/api/verify/result', { run: 'nope', judged: false }, srv.verifier)).status, 400);
  assert.equal((await call(srv, 'POST', '/api/verify/result', { run: 'f'.repeat(24), judged: false }, srv.verifier)).status, 404);
});

test('CORS: only the page itself, localhost, or the listed origins', async t => {
  const srv = await server(t);
  const from = (origin, method = 'GET') => call(srv, method, '/api/season', undefined, { Origin: origin });
  assert.equal((await from('https://evil.example')).status, 403);
  const local = await from('http://localhost:5173');
  assert.equal(local.status, 200);
  assert.equal(local.headers.get('access-control-allow-origin'), 'http://localhost:5173');
  assert.equal((await from(srv.url)).status, 200);                                 // same origin
  assert.equal((await from('http://localhost.evil.example')).status, 403);
  const pre = await call(srv, 'OPTIONS', '/api/ranked/ticket', undefined, { Origin: 'http://localhost:5173', 'Access-Control-Request-Method': 'POST' });
  assert.equal(pre.status, 204);
  assert.equal((await call(srv, 'OPTIONS', '/api/ranked/ticket', undefined, { Origin: 'https://evil.example' })).status, 403);
  const post = await call(srv, 'POST', '/api/ranked/ticket', { address: 'x', device: 'y', build: BUILD }, { Origin: 'https://evil.example' });
  assert.equal(post.status, 403);

  const listed = await server(t, { origins: ['https://horde.example'] });
  assert.equal((await call(listed, 'GET', '/api/season', undefined, { Origin: 'https://horde.example' })).status, 200);
  assert.equal((await call(listed, 'GET', '/api/season', undefined, { Origin: 'http://localhost:5173' })).status, 403);
});

test('unknown paths and methods', async t => {
  const srv = await server(t);
  assert.equal((await call(srv, 'GET', '/api/nothing')).status, 404);
  assert.equal((await call(srv, 'GET', '/api/ranked/ticket')).status, 405);
  assert.equal((await call(srv, 'POST', '/api/leaderboard', {})).status, 405);
  assert.equal((await call(srv, 'GET', '/api/leaderboard?season=nope')).status, 404);
  assert.equal((await call(srv, 'GET', "/api/leaderboard?season=' OR 1=1 --")).status, 400);
  assert.equal((await call(srv, 'GET', '/api/runs/zzz')).status, 404);
  assert.equal((await call(srv, 'POST', '/api/ranked/ticket', '{not json')).status, 400);
  assert.equal((await call(srv, 'POST', '/api/ranked/ticket', '[1,2]')).status, 400);
  assert.equal((await call(srv, 'GET', '/somewhere-else')).status, 404);
});

test('verified only when wave, tick, score and hash all equal the claim exactly', async t => {
  const srv = await server(t);
  const post = (run, r) => call(srv, 'POST', '/api/verify/result', { run, ok: true, detail: '', ...r }, srv.verifier);
  // One field off at a time, then ok:false with everything equal: each is a rejection.
  const wrong = [r => ({ ...r, wave: r.wave + 1 }), r => ({ ...r, tick: r.tick + 1 }), r => ({ ...r, score: r.score - 1 }),
    r => ({ ...r, hash: r.hash.slice(0, -1) + (r.hash.endsWith('0') ? '1' : '0') }), r => ({ ...r, hash: r.hash.toUpperCase() + 'x' }), r => ({ ...r, ok: false })];
  for (const change of wrong) {
    const p = newPlayer(srv);
    const run = await p.playRun(1);
    const id = (await p.submit(run.claim)).json.run;
    const job = (await call(srv, 'POST', '/api/verify/next', undefined, srv.verifier)).json;
    assert.equal(job.run, id);
    const res = await post(id, change({ wave: run.result.wave, tick: run.result.tick, score: run.result.score, hash: run.result.hash }));
    assert.deepEqual(res.json, { status: 'rejected', run: id });
    assert.equal(srv.store.run(id).status, 'rejected');
  }
  assert.deepEqual((await board(srv)).entries, []);
  // And the same shape with nothing off is verified.
  const p = newPlayer(srv);
  const run = await p.playRun(1);
  const id = (await p.submit(run.claim)).json.run;
  await call(srv, 'POST', '/api/verify/next', undefined, srv.verifier);
  assert.deepEqual((await post(id, { wave: run.result.wave, tick: run.result.tick, score: run.result.score, hash: run.result.hash })).json, { status: 'verified', run: id });
});

test('daily boards: one per UTC day, a run started before the cut counts for its day, yesterday stays readable', async t => {
  const srv = await server(t, { period: 'day' });
  const H3 = 3 * 3600000;
  srv.clock.t = Date.UTC(2026, 11, 9, 23, 59, 56);
  const s = (await call(srv, 'GET', '/api/season')).json;
  assert.deepEqual(s.season, { id: '2026-12-09', name: 'Day 2026-12-09', startsAt: Date.UTC(2026, 11, 9), endsAt: Date.UTC(2026, 11, 10),
    frozen: false, ended: false, finalAt: Date.UTC(2026, 11, 10) + H3, daily: true });
  assert.deepEqual(s.rules.rewards, []);                              // INVASION: no prizes unless HORDE_REWARDS
  assert.equal(s.previous, null);

  // Four seconds before the cut: the ticket lives its full three hours and the run lands on the 9th.
  const p = newPlayer(srv);
  const issued = srv.clock.t;
  const run = await p.playRun(0);
  assert.equal(run.ticket.expiresAt, issued + H3);
  assert.equal(run.ticket.season, '2026-12-09');
  assert.ok(srv.clock.t > Date.UTC(2026, 11, 10));                    // the eight-second run ends after the cut
  const sub = await p.submit(run.claim);
  assert.equal(sub.json.status, 'pending');
  assert.equal(srv.store.run(sub.json.run).season, '2026-12-09');

  // The 10th is its own, empty board; the 9th is named as the previous day.
  const s2 = (await call(srv, 'GET', '/api/season')).json;
  assert.equal(s2.season.id, '2026-12-10');
  assert.equal(s2.previous.id, '2026-12-09');
  assert.equal(s2.previous.ended, true);
  const b = (await call(srv, 'GET', '/api/leaderboard')).json;
  assert.equal(b.season.id, '2026-12-10');
  assert.equal(b.rewards.length, 0);
  assert.equal(b.entries.length, 0);
});
