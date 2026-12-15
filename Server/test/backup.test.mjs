// The board copy: the worker keeps the server's sealed copy and sends it back after a restart.

import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { startServer, newPlayer, call, verifyOnce } from '../testkit/helpers.mjs';
import { simulate } from '../testkit/fakegame/sim.mjs';
import { createKeeper } from '../keeper.mjs';

async function server(t, opts) {
  const srv = await startServer(opts);
  t.after(() => srv.close());
  return srv;
}
const boardOf = async srv => (await call(srv, 'GET', '/api/leaderboard')).json.entries.map(e => [e.address, e.score, e.wave, e.run]);

async function withRun(t) {
  const a = await server(t);
  const p = newPlayer(a);
  const run = await p.playRun(2);
  await p.submit(run.claim);
  await verifyOnce(a, simulate);
  assert.equal((await call(a, 'POST', '/api/admin/ban', { kind: 'address', value: 'So11111111111111111111111111111111111111112', reason: 'test' }, a.admin)).status, 200);
  return a;
}

test('board copy: only the worker token reads or sends it, and a fresh server takes it back once', async t => {
  const a = await withRun(t);
  for (const h of [{}, a.admin]) assert.equal((await call(a, 'GET', '/api/backup', undefined, h)).status, 401);
  const copy = (await call(a, 'GET', '/api/backup', undefined, a.verifier)).json;
  assert.equal(copy.runs, 1);
  assert.ok(!copy.blob.includes('So111'), 'the copy is sealed');

  const b = await server(t);
  const nb = (await call(b, 'GET', '/api/backup', undefined, b.verifier)).json;
  assert.notEqual(nb.boot, copy.boot);
  assert.equal((await call(b, 'POST', '/api/backup', { blob: copy.blob }, b.admin)).status, 401);
  const r = await call(b, 'POST', '/api/backup', { blob: copy.blob }, b.verifier);
  assert.equal(r.status, 200);
  assert.deepEqual(r.json.added, { seasons: 0, runs: 1, bans: 1 });
  assert.deepEqual(await boardOf(b), await boardOf(a));
  assert.deepEqual((await call(b, 'POST', '/api/backup', { blob: copy.blob }, b.verifier)).json.added, { seasons: 0, runs: 0, bans: 0 });
});

test('board copy: a changed copy, a made-up one, or one from another key is refused', async t => {
  const a = await withRun(t);
  const blob = (await call(a, 'GET', '/api/backup', undefined, a.verifier)).json.blob;
  const b = await server(t);
  const raw = Buffer.from(blob.slice(4), 'base64');
  raw[raw.length - 3] ^= 1;
  for (const bad of ['hb1.' + raw.toString('base64'), 'hb1.AAAA', '{"runs":[]}', 42]) {
    const r = await call(b, 'POST', '/api/backup', { blob: bad }, b.verifier);
    assert.equal(r.status, 400);
    assert.equal(r.json.reason, 'bad_backup');
  }
  const other = await server(t, { key: 'another-server-key-0123456789abcdef' });
  assert.equal((await call(other, 'POST', '/api/backup', { blob }, other.verifier)).status, 400);
  assert.equal((await boardOf(b)).length, 0);
});

test('keeper: saves the copy to its file, and puts it back on a server it has not seen', async t => {
  const dir = mkdtempSync(join(tmpdir(), 'keeper-'));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const file = join(dir, 'board.txt');
  const a = await withRun(t);
  const logs = [];
  const ka = createKeeper({ server: a.url, token: 'test-verify-token-0123456789', file, log: m => logs.push(m) });
  assert.equal(await ka.tick(), 'kept');
  const saved = readFileSync(file, 'utf8');
  assert.ok(saved.startsWith('hb1.'));

  // The restart: a new server, and a new shift that finds the file the last one left.
  const b = await server(t);
  const kb = createKeeper({ server: b.url, token: 'test-verify-token-0123456789', file, log: m => logs.push(m) });
  assert.equal(await kb.tick(), 'restored');
  assert.deepEqual(await boardOf(b), await boardOf(a));
  assert.equal(await kb.tick(), 'kept');
  assert.ok(readFileSync(file, 'utf8').startsWith('hb1.'));

  // A file nobody can open does not stop the keeper: it keeps the server's own copy from then on.
  writeFileSync(file, 'hb1.AAAA');
  const c = await server(t);
  const kc = createKeeper({ server: c.url, token: 'test-verify-token-0123456789', file, log: m => logs.push(m) });
  assert.equal(await kc.tick(), 'kept');
  assert.notEqual(readFileSync(file, 'utf8'), 'hb1.AAAA');
});
