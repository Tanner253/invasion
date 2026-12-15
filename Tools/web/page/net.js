// net.js - INVASION: everything the page says to the server.
//
//   Ranked   fetch to the API of Server/README.md: ticket, wave reports (queued, in order, retried),
//            submit, season and leaderboard.
//   Co-op    one WebSocket to the relay of Server/RELAY.md.
//
// The screens are in overlay.js; this file draws nothing. It defines window.HordeNet and the functions
// the game calls: hordeWave, hordeCoopSend, hordeCoopHash, hordeCoopAsk.
//
// No wallet, no key, no seed phrase, no tokens: an address is a string the player typed.
(function () {
  'use strict';

  var cfg = window.HORDE || { api: null, relay: '', build: 'dev' };
  var ON = typeof cfg.api === 'string';                 // api null: this copy has no online play
  var API = ON ? cfg.api.replace(/\/+$/, '') : '';
  var BUILD = String(cfg.build || 'dev');

  // ---- small things ----
  var now = function () { return Date.now(); };
  function read(kind, key) { try { var v = window[kind].getItem(key); return v ? JSON.parse(v) : null; } catch (e) { return null; } }
  function write(kind, key, val) {
    try { if (val === null) window[kind].removeItem(key); else window[kind].setItem(key, JSON.stringify(val)); return true; } catch (e) { return false; }
  }
  function isInt(v) { return typeof v === 'number' && isFinite(v) && Math.floor(v) === v; }
  function listeners() {
    var fns = [];
    return {
      add: function (fn) { fns.push(fn); },
      emit: function (type, data) { for (var i = 0; i < fns.length; i++) { try { fns[i](type, data || {}); } catch (e) { console.error(e); } } }
    };
  }

  // Page to game. False when the game is not there (not loaded yet, or a test page without one).
  function game(method, arg) {
    try {
      if (window.game && typeof window.game.SendMessage === 'function') {
        window.game.SendMessage('Game', method, arg === undefined || arg === null ? '' : String(arg));
        return true;
      }
    } catch (e) { console.error('HORDE: SendMessage ' + method + ' failed', e); }
    return false;
  }

  // ---- the address: base58, 32 bytes ----
  var B58 = '123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz';
  // { ok } or { ok: false, why: 'empty' | 'char' | 'short' | 'long' | 'bytes', ch, len }
  function checkAddress(s) {
    s = String(s || '');
    if (!s) return { ok: false, why: 'empty' };
    for (var i = 0; i < s.length; i++) if (B58.indexOf(s.charAt(i)) < 0) return { ok: false, why: 'char', ch: s.charAt(i) };
    if (s.length < 32) return { ok: false, why: 'short', len: s.length };
    if (s.length > 44) return { ok: false, why: 'long', len: s.length };
    // Decode and count the bytes.
    var bytes = [0];
    for (var k = 0; k < s.length; k++) {
      var carry = B58.indexOf(s.charAt(k));
      for (var j = 0; j < bytes.length; j++) { carry += bytes[j] * 58; bytes[j] = carry & 255; carry >>= 8; }
      while (carry) { bytes.push(carry & 255); carry >>= 8; }
    }
    var n = bytes.length;
    if (n === 1 && bytes[0] === 0) n = 0;
    for (var z = 0; z < s.length && s.charAt(z) === '1'; z++) n++;
    return n === 32 ? { ok: true } : { ok: false, why: 'bytes', len: n };
  }
  var shortAddress = function (a) { a = String(a || ''); return a.length > 10 ? a.slice(0, 4) + '..' + a.slice(-4) : a; };

  // ---- SHA-256 (the browser's, or this one where the page is not a secure context) ----
  function sha256js(bytes) {
    var K = [], H = [], i, n = 2, c = 0;
    while (c < 64) {
      var prime = true;
      for (i = 2; i * i <= n; i++) if (n % i === 0) { prime = false; break; }
      if (prime) { if (c < 8) H[c] = (Math.pow(n, 1 / 2) * 4294967296) | 0; K[c++] = (Math.pow(n, 1 / 3) * 4294967296) | 0; }
      n++;
    }
    var l = bytes.length, words = [];
    for (i = 0; i < l; i++) words[i >> 2] |= bytes[i] << (24 - (i % 4) * 8);
    words[l >> 2] |= 0x80 << (24 - (l % 4) * 8);
    var total = (((l + 8) >> 6) + 1) * 16;
    for (i = 0; i < total; i++) words[i] = words[i] | 0;
    words[total - 2] = Math.floor(l / 536870912) | 0;
    words[total - 1] = (l << 3) | 0;
    var rot = function (x, r) { return (x >>> r) | (x << (32 - r)); };
    for (var o = 0; o < total; o += 16) {
      var w = words.slice(o, o + 16), a = H[0], b = H[1], cc = H[2], d = H[3], e = H[4], f = H[5], g = H[6], h = H[7];
      for (i = 0; i < 64; i++) {
        if (i >= 16) {
          var x = w[i - 15], y = w[i - 2];
          w[i] = (w[i - 16] + (rot(x, 7) ^ rot(x, 18) ^ (x >>> 3)) + w[i - 7] + (rot(y, 17) ^ rot(y, 19) ^ (y >>> 10))) | 0;
        }
        var t1 = (h + (rot(e, 6) ^ rot(e, 11) ^ rot(e, 25)) + ((e & f) ^ (~e & g)) + K[i] + w[i]) | 0;
        var t2 = ((rot(a, 2) ^ rot(a, 13) ^ rot(a, 22)) + ((a & b) ^ (a & cc) ^ (b & cc))) | 0;
        h = g; g = f; f = e; e = (d + t1) | 0; d = cc; cc = b; b = a; a = (t1 + t2) | 0;
      }
      H[0] = (H[0] + a) | 0; H[1] = (H[1] + b) | 0; H[2] = (H[2] + cc) | 0; H[3] = (H[3] + d) | 0;
      H[4] = (H[4] + e) | 0; H[5] = (H[5] + f) | 0; H[6] = (H[6] + g) | 0; H[7] = (H[7] + h) | 0;
    }
    var hex = '';
    for (i = 0; i < 8; i++) hex += ('00000000' + (H[i] >>> 0).toString(16)).slice(-8);
    return hex;
  }
  function utf8(s) {
    if (window.TextEncoder) return new TextEncoder().encode(s);
    var e = unescape(encodeURIComponent(s)), out = new Uint8Array(e.length);
    for (var i = 0; i < e.length; i++) out[i] = e.charCodeAt(i);
    return out;
  }
  function sha256(text) {
    var bytes = utf8(text);
    if (window.crypto && window.crypto.subtle && window.crypto.subtle.digest) {
      return window.crypto.subtle.digest('SHA-256', bytes).then(function (buf) {
        var v = new Uint8Array(buf), hex = '';
        for (var i = 0; i < v.length; i++) hex += (v[i] < 16 ? '0' : '') + v[i].toString(16);
        return hex;
      }, function () { return sha256js(bytes); });
    }
    return Promise.resolve(sha256js(bytes));
  }

  // ---- the device string ----
  // A hash of things that differ between machines and stay the same on one. It is what the server's
  // limits count on (together with the session and the network). Computed once, kept in memory only,
  // sent only with a ticket request. Left out on purpose, because they change on one machine: a canvas
  // read back (privacy browsers add noise to it each session), the audio output (it follows the headset
  // plugged in) and the screen size (it follows the monitor and, in Firefox, the zoom).
  var devicePromise = null;
  function device() {
    if (devicePromise) return devicePromise;
    var parts = [];
    try {
      var gc = document.createElement('canvas');
      var gl = gc.getContext('webgl') || gc.getContext('experimental-webgl');
      if (gl) {
        var info = gl.getExtension('WEBGL_debug_renderer_info');
        parts.push(String(gl.getParameter(info ? info.UNMASKED_VENDOR_WEBGL : gl.VENDOR)) + '|' +
          String(gl.getParameter(info ? info.UNMASKED_RENDERER_WEBGL : gl.RENDERER)));
        var lose = gl.getExtension('WEBGL_lose_context');
        if (lose) lose.loseContext();
      } else parts.push('gl:none');
    } catch (e) { parts.push('gl:none'); }
    try { parts.push(String(screen.colorDepth)); } catch (e) { parts.push('screen:none'); }
    try { parts.push(Intl.DateTimeFormat().resolvedOptions().timeZone || ''); } catch (e) { parts.push(''); }
    parts.push(String(navigator.language || ''));
    parts.push(String(navigator.hardwareConcurrency || 0));
    parts.push(String(navigator.platform || '') + '|' + String(navigator.maxTouchPoints || 0) + '|' + String(navigator.deviceMemory || 0));
    devicePromise = sha256(parts.join('\n'));
    return devicePromise;
  }

  // ---- one HTTP call ----
  // Never rejects: { status, json, retryAfter } with status 0 when the request did not get through.
  function call(method, path, body, ms) {
    var ctl = window.AbortController ? new AbortController() : null;
    var timer = ctl ? setTimeout(function () { ctl.abort(); }, ms || 15000) : 0;
    var opt = { method: method, credentials: 'include', cache: 'no-store', headers: {} };
    if (body !== undefined) { opt.headers['Content-Type'] = 'application/json'; opt.body = JSON.stringify(body); }
    if (ctl) opt.signal = ctl.signal;
    var done = function (r) { clearTimeout(timer); return r; };
    try {
      return fetch(API + path, opt).then(function (res) {
        return res.text().then(function (text) {
          var json = null;
          try { json = JSON.parse(text); } catch (e) { /* not JSON */ }
          var ra = parseInt(res.headers.get('Retry-After'), 10);
          if (!isFinite(ra)) ra = json && isInt(json.retryAfter) ? json.retryAfter : 0;
          return done({ status: res.status, json: json, retryAfter: ra });
        });
      }).catch(function () { return done({ status: 0, json: null, retryAfter: 0 }); });
    } catch (e) { return Promise.resolve(done({ status: 0, json: null, retryAfter: 0 })); }
  }
  // Worth trying again as it is: nothing came back, the server stumbled, or it asked us to slow down.
  var again = function (r) { return r.status === 0 || r.status >= 500 || (r.status === 429 && (!r.json || r.json.reason === 'rate_limited')); };
  var reasonOf = function (r) { return r.status === 0 ? 'offline' : (r.json && typeof r.json.reason === 'string' ? r.json.reason : 'http_' + r.status); };
  var BACKOFF = [1000, 2000, 4000, 8000, 15000];
  var waitFor = function (r, tries) { return r.retryAfter > 0 ? Math.min(r.retryAfter, 120) * 1000 : BACKOFF[Math.min(tries, BACKOFF.length - 1)]; };

  // =====================================================================================
  // Ranked
  // =====================================================================================
  var KEY_R = 'horde.ranked', KEY_ADDR = 'horde.address';
  var rankedEvents = listeners();
  // The run in hand. 'queue' is the wave reports not yet taken by the server, oldest first.
  var R = { ticket: null, seed: 0, expiresAt: 0, address: '', queue: [], refused: null, end: null };
  var lost = null;          // a run that was in hand when the page went away: { wave, ended }
  var job = null;           // the submit in progress or the last one: { state, tries, result, score, wave, address }
  var pumping = false, pumpTimer = 0, pumpTries = 0, gen = 0;   // gen: which run the request in flight belongs to

  function keep() {
    if (!R.ticket) { write('sessionStorage', KEY_R, lost ? { lost: lost } : null); return; }
    // The order log can be megabytes. If it does not fit, keep the rest: a reload then says the run was lost.
    if (!write('sessionStorage', KEY_R, R)) {
      var slim = {}; for (var k in R) slim[k] = R[k];
      if (slim.end) slim.end = { wave: R.end.wave, score: R.end.score, nolog: true };
      write('sessionStorage', KEY_R, slim);
    }
  }

  function clearRun() {
    R = { ticket: null, seed: 0, expiresAt: 0, address: '', queue: [], refused: null, end: null };
    clearTimeout(pumpTimer); pumpTries = 0; pumping = false; gen++;
    keep();
  }

  // Send the wave reports one at a time, oldest first. A report the network dropped is sent again;
  // a report the server refuses ends the run on its side, so the rest are not sent.
  function pump() {
    if (pumping || !R.ticket) return;
    if (!R.queue.length || R.refused) { if (job && job.state === 'waves') sendEnd(); return; }
    pumping = true;
    var mine = gen, head = R.queue[0];
    call('POST', '/api/ranked/wave', { ticket: R.ticket, wave: head.wave, tick: head.tick, hash: head.hash, score: head.score }).then(function (r) {
      if (mine !== gen) return;                         // another run began meanwhile: this answer is nobody's
      pumping = false;
      if (r.status === 200) {
        R.queue.shift(); pumpTries = 0; keep();
        rankedEvents.emit('waves', { waiting: R.queue.length, failing: false });
        return pump();
      }
      if (again(r)) {
        pumpTries++;
        rankedEvents.emit('waves', { waiting: R.queue.length, failing: pumpTries >= 2 });
        if (job && job.state === 'waves') { job.tries = pumpTries; rankedEvents.emit('end', job); }
        clearTimeout(pumpTimer);
        pumpTimer = setTimeout(pump, waitFor(r, pumpTries - 1));
        return;
      }
      R.refused = reasonOf(r); R.queue = []; keep();
      rankedEvents.emit('refused', { reason: R.refused });
      pump();
    });
  }

  // The game: the end of a wave of a ranked run.
  window.hordeWave = function (json) {
    var m;
    try { m = typeof json === 'string' ? JSON.parse(json) : json; } catch (e) { m = null; }
    if (!m || !R.ticket || R.end || !isInt(m.wave) || !isInt(m.tick) || !isInt(m.score)) return;
    R.queue.push({ wave: m.wave, tick: m.tick, hash: typeof m.hash === 'number' ? m.hash : String(m.hash), score: m.score });
    keep();
    pump();
  };

  // The final claim, once every wave report is in (or the run was refused on the way).
  function sendEnd() {
    if (!job || !R.end || job.busy) return;
    job.busy = true;
    job.state = job.tries ? 'retry' : 'sending';
    job.since = now();
    rankedEvents.emit('end', job);
    var mine = gen, e = R.end;
    call('POST', '/api/ranked/submit', { ticket: R.ticket, wave: e.wave, tick: e.tick, score: e.score, hash: e.hash, log: e.log }, 90000).then(function (r) {
      if (mine !== gen || !job) return;
      job.busy = false;
      if (again(r)) {
        // Nothing came back, or a gateway gave up: the request may have arrived and only the answer got lost.
        // Only a 429 is known not to have been taken.
        if (r.status === 0 || r.status >= 500) job.maybeSent = true;
        job.tries++; job.state = 'retry';
        rankedEvents.emit('end', job);
        clearTimeout(pumpTimer);
        pumpTimer = setTimeout(sendEnd, waitFor(r, job.tries - 1));
        return;
      }
      var j = r.json || {}, res;
      if (r.status === 200 && (j.status === 'pending' || j.status === 'below' || j.status === 'rejected')) {
        res = { status: j.status, run: typeof j.run === 'string' ? j.run : null, cutoff: isInt(j.cutoff) ? j.cutoff : 0, reason: typeof j.reason === 'string' ? j.reason : null };
      } else res = { status: 'rejected', run: null, cutoff: 0, reason: reasonOf(r) };
      // A second try after a lost answer hears what the first one left behind. "Already submitted": the run
      // was taken (waiting, or turned down by the first checks); the board tells which. "No ticket": the run
      // was below the board, whose tickets the server deletes.
      if (res.status === 'rejected' && res.reason === 'already_submitted' && job.maybeSent && !R.refused) res.status = 'sent';
      else if (res.status === 'rejected' && res.reason === 'no_ticket' && job.maybeSent) res = { status: 'below', run: null, cutoff: 0, reason: 'answer_lost' };
      else if (res.status === 'rejected' && R.refused) res.reason = R.refused;   // the wave report that ended it says why
      finish(res);
    });
  }
  function finish(res) {
    job.result = res; job.state = 'done';
    clearRun();
    rankedEvents.emit('end', job);
  }

  // The game: a ranked run ended. Returns the job; listen to 'end' for its progress.
  function endRun(m) {
    // The same end told twice (an end screen entered again): it is the run already being sent, not a new one.
    var sig = [m.wave, m.tick, m.score, m.hash].join('|');
    if (job && job.sig === sig) return job;
    if (job && job.state !== 'done' && R.end) return job;
    job = { sig: sig, state: 'waves', tries: 0, result: null, maybeSent: false, score: isInt(m.score) ? m.score : 0, wave: isInt(m.wave) ? m.wave : 0, address: R.address || read('localStorage', KEY_ADDR) || '' };
    if (!R.ticket) { job.state = 'done'; job.result = { status: 'rejected', run: null, cutoff: 0, reason: 'not_started_here' }; rankedEvents.emit('end', job); return job; }
    if (!R.end) {
      R.end = { wave: job.wave, tick: isInt(m.tick) ? m.tick : 0, score: job.score, hash: typeof m.hash === 'number' ? m.hash : String(m.hash), log: typeof m.log === 'string' ? m.log : '' };
      keep();
    }
    rankedEvents.emit('end', job);
    pump();                                            // drains the queue, then sends the claim
    return job;
  }

  // Ask for a ticket. { ok: true, seed, ticket, expiresAt } or { ok: false, reason, retryAfter, message }.
  function ticket(address) {
    if (!ON) return Promise.resolve({ ok: false, reason: 'off' });
    if (job && job.state !== 'done') return Promise.resolve({ ok: false, reason: 'unsent' });
    return device().then(function (dev) {
      return call('POST', '/api/ranked/ticket', { address: address, device: dev, build: BUILD });
    }).then(function (r) {
      var j = r.json;
      if (r.status === 200 && j && typeof j.ticket === 'string' && isInt(j.seed)) {
        lost = null;
        clearRun();
        R = { ticket: j.ticket, seed: j.seed, expiresAt: isInt(j.expiresAt) ? j.expiresAt : 0, address: address, queue: [], refused: null, end: null };
        keep();
        return { ok: true, seed: j.seed, ticket: j.ticket, expiresAt: R.expiresAt };
      }
      return { ok: false, reason: reasonOf(r), retryAfter: r.retryAfter, message: j && typeof j.message === 'string' ? j.message : '' };
    });
  }

  // Season and board, each kept for a few seconds so that opening a screen twice costs one request.
  var cache = {};
  function cached(path, ms, force) {
    var c = cache[path];
    if (c && !force && now() - c.at < ms) return c.promise;
    var p = call('GET', path).then(function (r) {
      if (r.status === 200 && r.json) return { ok: true, data: r.json, at: now() };
      if (cache[path] && cache[path].promise === p) delete cache[path];
      return { ok: false, reason: reasonOf(r), retryAfter: r.retryAfter };
    });
    cache[path] = { at: now(), promise: p };
    return p;
  }
  function season(force) { return ON ? cached('/api/season', 30000, force) : Promise.resolve({ ok: false, reason: 'off' }); }
  // 'id': another season's board (the previous day); none for the current one.
  function board(force, id) { return ON ? cached('/api/leaderboard' + (id ? '?season=' + encodeURIComponent(id) : ''), 4000, force) : Promise.resolve({ ok: false, reason: 'off' }); }

  // Where a run would stand among the verified scores (an earlier run wins a tie).
  function placeOf(entries, score) {
    var n = 1;
    for (var i = 0; i < entries.length; i++) if (entries[i].score >= score) n++;
    return n;
  }

  // Watch a submitted run until the replay check has judged it, for up to five minutes.
  // cb({ state: 'pending', place } | { state: 'verified', rank } | { state: 'verified_off' } | { state: 'rejected' } | { state: 'timeout' }
  //    | { state: 'looking' } | { state: 'unknown' })   (the last two only for a run whose id was lost with its answer)
  // Returns a function that stops the watch.
  function watch(run, cb) {
    var stopped = false, timer = 0, started = now(), gone = 0, mine = shortAddress(run.address);
    function stop() { stopped = true; clearTimeout(timer); }
    function next() { if (!stopped) timer = setTimeout(look, 5000); }
    function look() {
      if (stopped) return;
      if (now() - started > 5 * 60 * 1000) { stop(); cb({ state: 'timeout' }); return; }
      board(true).then(function (b) {
        if (stopped) return;
        if (!b.ok) return next();
        var entries = b.data.entries || [], pending = b.data.pending || [], i;
        for (i = 0; i < entries.length; i++) {
          // Without a run id (the first answer was lost on the way) the run is known by what it claimed.
          var same = run.run ? entries[i].run === run.run : entries[i].address === mine && entries[i].score === run.score && entries[i].wave === run.wave;
          if (same) { stop(); cb({ state: 'verified', rank: entries[i].rank }); return; }
        }
        var waiting = false;
        for (i = 0; i < pending.length; i++) if (pending[i].address === mine && pending[i].score === run.score && pending[i].wave === run.wave) waiting = true;
        // The list shows the 20 oldest: a run not on it yet may simply be further back in the queue.
        if (waiting || pending.length >= 20) { gone = 0; cb({ state: 'pending', place: placeOf(entries, run.score) }); return next(); }
        if (!run.run) {
          // Known only by what it claimed, and neither waiting nor on the board: turned down by the first
          // checks, or judged and kept off by better runs. Without its id the page cannot tell which.
          if (++gone >= 3) { stop(); cb({ state: 'unknown' }); return; }
          cb({ state: 'looking' });
          return next();
        }
        // Neither waiting nor on the board: judged. A verified run can be read; a rejected one cannot.
        call('GET', '/api/runs/' + encodeURIComponent(run.run)).then(function (r) {
          if (stopped) return;
          if (r.status === 200) { stop(); cb({ state: 'verified_off' }); return; }
          if (r.status === 404 && ++gone >= 2) { stop(); cb({ state: 'rejected' }); return; }
          next();
        });
      });
    }
    look();
    return stop;
  }

  // What the last visit left behind.
  (function restore() {
    var s = read('sessionStorage', KEY_R);
    if (!s || typeof s !== 'object') return;
    if (s.lost) { lost = s.lost; return; }
    if (typeof s.ticket !== 'string' || !s.ticket) return;
    if (ON && s.end && typeof s.end.log === 'string') {
      // The run had ended and its claim was still on the way: carry on sending it.
      R = { ticket: s.ticket, seed: s.seed | 0, expiresAt: +s.expiresAt || 0, address: String(s.address || ''), queue: Array.isArray(s.queue) ? s.queue : [], refused: s.refused || null, end: s.end };
      job = { state: 'waves', tries: 0, result: null, maybeSent: true, score: R.end.score | 0, wave: R.end.wave | 0, address: R.address, resumed: true };
      setTimeout(pump, 0);
      return;
    }
    // A run was being played (or its log was too large to keep). Ranked has no resume: it is gone.
    var w = 0;
    if (Array.isArray(s.queue) && s.queue.length) w = s.queue[s.queue.length - 1].wave | 0;
    lost = { wave: s.end ? s.end.wave | 0 : w, ended: !!s.end };
    write('sessionStorage', KEY_R, { lost: lost });
  })();
  window.addEventListener('online', function () {
    if (!R.ticket) return;
    clearTimeout(pumpTimer);
    if (job && job.state === 'retry') sendEnd(); else pump();
  });

  // =====================================================================================
  // Co-op
  // =====================================================================================
  var KEY_C = 'horde.coop';
  var CMD = /^[0-9,-]{1,200}$/;
  var REJOIN_MS = 60000;
  var coopEvents = listeners();
  var C = {
    ws: null, up: false, want: false,
    phase: 'none',            // 'none' | 'lobby' | 'match' | 'ended'
    room: null,               // { code, you, host, players, open, max, key }
    set: null,                // { seed, ticksPerTurn, delay } of the match
    next: 0, held: {}, heldN: 0, heldTimer: 0, endAt: null,
    over: false,              // the game said the run ended: no more turns go to it
    stop: null,               // why the relay stopped the match: { why: 'desync', tick } or { why: 'time' | 'log' }
    paused: false,
    out: [],                  // orders given while the socket was down
    asks: [],                 // pause or rematch asked for while the socket was down, sent once the seat is back
    rtt: 0, pingTimer: 0, pongAt: 0,
    downSince: 0, tries: 0, retryTimer: 0, fresh: false,
    waiters: []               // things to send once the socket is open
  };

  function relayUrl() {
    var r = typeof cfg.relay === 'string' ? cfg.relay : '';
    if (/^wss?:\/\//i.test(r)) return r;
    if (/^https?:\/\//i.test(r)) return r.replace(/^http/i, 'ws');
    return (location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + '/relay';
  }
  function tx(obj) {
    if (!C.up || !C.ws) return false;
    try { C.ws.send(JSON.stringify(obj)); return true; } catch (e) { return false; }
  }
  function cleanPlayers(list) {
    var out = [];
    if (Array.isArray(list)) for (var i = 0; i < list.length && out.length < 8; i++) {
      var p = list[i];
      if (p && isInt(p.id)) out.push({ id: p.id, name: String(p.name === undefined ? '' : p.name).slice(0, 32), ready: !!p.ready, here: p.here !== false });
    }
    return out;
  }
  var linkState = function () {
    return { up: C.up, rtt: Math.round(C.rtt), reconnecting: !!C.downSince, phase: C.phase, over: C.over, paused: C.paused };
  };
  var seated = function () { return C.room && (C.phase === 'match' || C.phase === 'ended'); };
  function saveSeat() {
    write('sessionStorage', KEY_C, C.room ? { code: C.room.code, you: C.room.you, key: C.room.key, match: C.phase === 'match' } : null);
  }
  function tellPlayers() {
    game('CoopPlayers', JSON.stringify(C.room.players.map(function (p) { return { id: p.id, name: p.name, here: p.here }; })));
  }

  function connect() {
    if (C.ws || !ON) return;
    var ws;
    try { ws = new WebSocket(relayUrl()); } catch (e) { setTimeout(function () { closed(0); }, 0); return; }
    C.ws = ws;
    ws.onopen = function () {
      if (C.ws !== ws) return;
      C.up = true; C.pongAt = now();
      clearInterval(C.pingTimer);
      C.pingTimer = setInterval(ping, 4000);
      ping();
      var seat = C.room || read('sessionStorage', KEY_C);
      if ((seated() || C.fresh) && seat) {
        tx({ t: 'rejoin', code: seat.code, id: seat.you, key: seat.key, from: C.fresh ? 0 : C.next });
      } else {
        var w = C.waiters; C.waiters = [];
        for (var i = 0; i < w.length; i++) w[i]();
      }
      coopEvents.emit('link', linkState());
    };
    ws.onmessage = function (e) {
      if (C.ws !== ws || typeof e.data !== 'string') return;
      var m;
      try { m = JSON.parse(e.data); } catch (x) { return; }
      if (m && typeof m.t === 'string') message(m);
    };
    ws.onclose = function (e) { if (C.ws === ws) { C.ws = null; closed(e.code); } };
    ws.onerror = function () {};
  }
  // Let go of the socket now, without waiting for the browser to notice that it is dead.
  function cut(code) {
    var ws = C.ws;
    if (!ws) return;
    C.ws = null;
    ws.onopen = ws.onmessage = ws.onclose = ws.onerror = null;
    try { ws.close(); } catch (e) { /* already gone */ }
    closed(code || 0);
  }
  function ping() {
    // No answer for three pings: the line is dead even if the browser has not said so.
    if (C.up && now() - C.pongAt > 13000) return cut(0);
    tx({ t: 'ping', at: Math.round(performance.now()) });
  }

  function closed(code) {
    var was = C.up;
    C.up = false; C.rtt = 0;
    clearInterval(C.pingTimer);
    if (seated() || C.fresh) {
      if (code === 4000) return gone('taken');           // a newer tab took the seat: do not fight it
      if (!C.downSince) { C.downSince = now(); C.tries = 0; }
      if (now() - C.downSince > REJOIN_MS) return gone('lost');
      coopEvents.emit('link', linkState());
      clearTimeout(C.retryTimer);
      C.retryTimer = setTimeout(connect, [300, 700, 1500, 3000, 5000][Math.min(C.tries++, 4)]);
      return;
    }
    var waiting = C.waiters.length > 0;
    C.waiters = [];
    if (C.phase === 'lobby') {
      // The relay gives a lobby seat away the moment its socket closes.
      var code = C.room ? C.room.code : '';
      C.room = null; C.phase = 'none'; saveSeat();
      coopEvents.emit('dropped', { code: code });
    } else if (waiting || (C.want && !was)) coopEvents.emit('error', { code: 'offline' });
    coopEvents.emit('link', linkState());
    if (C.want) { clearTimeout(C.retryTimer); C.retryTimer = setTimeout(connect, 3000); }
  }
  // The seat in a match is lost for good.
  function gone(why) {
    var inMatch = C.phase === 'match';
    clearTimeout(C.retryTimer);
    C.room = null; C.phase = 'none'; C.downSince = 0; C.fresh = false; C.out = []; C.asks = [];
    saveSeat();
    if (inMatch) game('CoopEnd', '');
    coopEvents.emit('link', linkState());
    coopEvents.emit(why);
    if (C.ws && !C.want) cut(1000);
  }

  // Turns go to the game in order, each exactly once.
  function turn(m) {
    if (C.phase !== 'match' || !isInt(m.n) || m.n < C.next) return;
    if (m.n > C.next) {
      // A hole can only come from a broken stream: hold what came, and ask again from the hole if it stays.
      if (!C.held[m.n]) { C.held[m.n] = m; C.heldN++; }
      if (!C.heldTimer) C.heldTimer = setTimeout(function () { C.heldTimer = 0; if (C.heldN) cut(0); }, 3000);
      return;
    }
    deliver(m);
    while (C.heldN && C.held[C.next]) { var h = C.held[C.next]; delete C.held[C.next]; C.heldN--; deliver(h); }
  }
  function deliver(m) {
    var s = String(m.n);
    if (Array.isArray(m.cmds)) for (var i = 0; i < m.cmds.length; i++) {
      var c = m.cmds[i];
      if (Array.isArray(c) && isInt(c[0]) && c[0] >= 0 && c[0] < 16 && typeof c[1] === 'string' && CMD.test(c[1])) s += ';' + c[0] + ':' + c[1];
    }
    C.next = m.n + 1;
    if (!C.over) game('CoopTurn', s);
    if (C.endAt !== null && C.next >= C.endAt) relayEnded();
  }
  function relayEnded() {
    C.endAt = null;
    if (C.phase !== 'match') return;
    C.phase = 'ended'; saveSeat();
    game('CoopEnd', '');
  }
  function startMatch(seed, ticksPerTurn, delay) {
    C.phase = 'match'; C.over = false; C.paused = false; C.next = 0; C.held = {}; C.heldN = 0; C.out = []; C.endAt = null; C.stop = null;
    C.set = { seed: seed >>> 0, ticksPerTurn: isInt(ticksPerTurn) && ticksPerTurn > 0 ? ticksPerTurn : 3, delay: isInt(delay) && delay >= 0 ? delay : 2 };
    saveSeat();
    coopEvents.emit('start');                           // the screens close first
    game('CoopStart', JSON.stringify({
      seed: C.set.seed, you: C.room.you,
      players: C.room.players.map(function (p) { return { id: p.id, name: p.name }; }),
      ticksPerTurn: C.set.ticksPerTurn, delay: C.set.delay
    }));
  }

  function message(m) {
    switch (m.t) {
      case 'room': {
        var was = C.phase;
        C.room = { code: String(m.code), you: m.you | 0, host: m.host | 0, players: cleanPlayers(m.players), open: !!m.open, max: isInt(m.max) ? m.max : 4, key: String(m.key) };
        C.phase = 'lobby'; C.next = 0; C.held = {}; C.heldN = 0; C.out = []; C.asks = []; C.endAt = null; C.over = false; C.stop = null;
        saveSeat();
        if (was === 'match') game('CoopEnd', '');        // a rematch called while the match still ran
        coopEvents.emit('room', { rematch: was === 'match' || was === 'ended' });
        coopEvents.emit('link', linkState());
        break;
      }
      case 'players':
        if (!C.room) break;
        C.room.players = cleanPlayers(m.players);
        if (isInt(m.host)) C.room.host = m.host;
        if (seated()) tellPlayers();
        coopEvents.emit('players');
        break;
      case 'start':
        if (!C.room) break;
        C.room.players = cleanPlayers(m.players);
        if (isInt(m.host)) C.room.host = m.host;
        startMatch(m.seed, m.ticksPerTurn, m.delay);
        coopEvents.emit('link', linkState());
        break;
      case 'turn': turn(m); break;
      case 'paused':
        C.paused = !!m.on;
        game('CoopPaused', C.paused ? '1' : '0');
        coopEvents.emit('paused', { on: C.paused, by: m.by | 0 });
        break;
      case 'desync':
        // Kept before the game hears of it: the game ends the run at once and the result card reads this.
        C.stop = { why: 'desync', tick: isInt(m.tick) ? m.tick : 0 };
        game('CoopDesync', String(C.stop.tick));
        coopEvents.emit('desync', { tick: C.stop.tick });
        break;
      case 'end':
        // The clock stopped at 'turns'. A catch-up still on its way ends the match with its last turn.
        if (!C.stop) C.stop = { why: String(m.reason || '') };
        C.endAt = isInt(m.turns) ? m.turns : C.next;
        if (C.next >= C.endAt) relayEnded();
        coopEvents.emit('end', { reason: String(m.reason || '') });
        coopEvents.emit('link', linkState());
        break;
      case 'resume': {
        var saved = C.room || read('sessionStorage', KEY_C) || {};
        C.downSince = 0; C.tries = 0;
        C.room = { code: String(m.code), you: m.you | 0, host: m.host | 0, players: cleanPlayers(m.players), open: !!m.open, max: C.room ? C.room.max : 4, key: String(saved.key || '') };
        if (C.fresh) {
          // A reloaded page: the game starts the match again from its seed and every turn follows.
          C.fresh = false;
          startMatch(m.seed, m.ticksPerTurn, m.delay);
        }
        tellPlayers();
        C.paused = !!m.paused;
        game('CoopPaused', C.paused ? '1' : '0');
        C.endAt = m.ended ? (isInt(m.turn) ? m.turn : 0) : null;
        if (C.endAt !== null && C.next >= C.endAt) relayEnded();
        var out = C.out; C.out = [];
        for (var i = 0; i < out.length; i++) tx({ t: 'cmd', c: out[i] });
        var asks = C.asks; C.asks = [];
        for (var a = 0; a < asks.length; a++) tx(asks[a]);
        coopEvents.emit('players');
        coopEvents.emit('link', linkState());
        break;
      }
      case 'rooms': {
        var rooms = [];
        if (Array.isArray(m.rooms)) for (var k = 0; k < m.rooms.length && rooms.length < 50; k++) {
          var r = m.rooms[k];
          if (r && typeof r.code === 'string') rooms.push({ code: r.code.slice(0, 4), name: String(r.name || '').slice(0, 32), players: r.players | 0, max: r.max | 0 || 4 });
        }
        coopEvents.emit('rooms', { rooms: rooms });
        break;
      }
      case 'pong':
        if (typeof m.at === 'number') {
          var took = Math.max(0, performance.now() - m.at);
          C.rtt = C.rtt ? C.rtt * 0.5 + took * 0.5 : took;
          C.pongAt = now();
          coopEvents.emit('link', linkState());
        }
        break;
      case 'error':
        if ((C.fresh || (seated() && C.downSince)) && m.code === 'no-room') { gone('lost'); break; }   // the seat is gone
        coopEvents.emit('error', { code: String(m.code || 'bad') });
        break;
    }
  }

  function ask(obj) {
    if (tx(obj)) return true;
    if (!seated() || !C.downSince) return false;
    if (obj.t === 'pause') C.asks = C.asks.filter(function (x) { return x.t !== 'pause'; });   // the last word counts
    if (C.asks.length < 4) C.asks.push(obj);
    return 'later';
  }
  // Send once the socket is open, opening it if need be.
  function whenUp(fn) {
    if (C.up) return fn();
    C.waiters.push(fn);
    connect();
  }
  function cleanName(s) { return String(s || '').replace(/[\u0000-\u001f\u007f-\u009f\u200b-\u200f\u2028-\u202e\u2060-\u206f\ufeff]/g, '').replace(/\s+/g, ' ').trim(); }

  function leave() {
    tx({ t: 'leave' });
    C.room = null; C.phase = 'none'; C.over = false; C.downSince = 0; C.fresh = false; C.out = []; C.asks = [];
    clearTimeout(C.retryTimer);
    saveSeat();
    coopEvents.emit('link', linkState());
    if (!C.want) setTimeout(function () { if (!C.want && !C.room) cut(1000); }, 300);
  }

  var coop = {
    on: coopEvents.add,
    state: function () { var s = linkState(); s.room = C.room; s.stop = C.stop; return s; },
    cleanName: cleanName,
    // The co-op screen is open and wants a line (for the list of open matches), or no longer does.
    link: function (want) {
      C.want = !!want;
      if (C.want) connect();
      else { clearTimeout(C.retryTimer); if (!C.room && !C.fresh) setTimeout(function () { if (!C.want && !C.room && !C.fresh) cut(1000); }, 300); }
    },
    list: function () { return tx({ t: 'list' }); },
    host: function (name, open) { whenUp(function () { tx({ t: 'host', name: cleanName(name), build: BUILD, open: !!open }); }); },
    join: function (code, name) { whenUp(function () { tx({ t: 'join', code: String(code), name: cleanName(name), build: BUILD }); }); },
    ready: function (on) { return tx({ t: 'ready', on: !!on }); },
    start: function () { return tx({ t: 'start' }); },
    // True when sent, 'later' when kept until the seat is back (the line is down in a match), false otherwise.
    pause: function (on) { return ask({ t: 'pause', on: !!on }); },
    rematch: function () { return ask({ t: 'rematch' }); },
    leave: leave,
    // The game said its co-op run ended: the match's turns stop going to it.
    over: function () { C.over = true; coopEvents.emit('link', linkState()); },
    // After a reload: take the seat back if a match was running. True when it is being tried.
    restore: function () {
      var s = read('sessionStorage', KEY_C);
      if (!ON || C.room || !s || !s.match || typeof s.code !== 'string' || typeof s.key !== 'string') return false;
      C.fresh = true; C.downSince = now(); C.tries = 0;
      connect();
      coopEvents.emit('link', linkState());
      return true;
    }
  };

  // The game: one order for the relay.
  window.hordeCoopSend = function (c) {
    c = String(c);
    if (C.phase !== 'match' || !CMD.test(c)) return;
    if (!tx({ t: 'cmd', c: c }) && C.out.length < 64) C.out.push(c);
  };
  // The game: the state hash, every 30 ticks of a co-op match.
  window.hordeCoopHash = function (tick, h) {
    tick = Number(tick); h = String(h);
    if (C.phase !== 'match' || !isInt(tick) || tick < 0 || !/^[\x21-\x7e]{1,32}$/.test(h)) return;
    tx({ t: 'hash', tick: tick, h: h });
  };
  // The game: "pause", "resume", "rematch" or "leave".
  window.hordeCoopAsk = function (what) {
    if (what === 'pause') coop.pause(true);
    else if (what === 'resume') coop.pause(false);
    else if (what === 'rematch') coop.rematch();
    else if (what === 'leave') { if (C.room) leave(); }
  };

  window.addEventListener('offline', function () { if (C.up && seated()) cut(0); });
  window.addEventListener('online', function () { if (!C.ws && (seated() || C.fresh || C.want)) { clearTimeout(C.retryTimer); connect(); } });

  window.HordeNet = {
    on: ON, build: BUILD, game: game,
    checkAddress: checkAddress, shortAddress: shortAddress,
    address: function () { var a = read('localStorage', KEY_ADDR); return typeof a === 'string' && checkAddress(a).ok ? a : ''; },
    setAddress: function (a) { write('localStorage', KEY_ADDR, a || null); },
    name: function () { var n = read('localStorage', 'horde.name'); return typeof n === 'string' ? n.slice(0, 16) : ''; },
    setName: function (n) { write('localStorage', 'horde.name', n || null); },
    ranked: {
      on: rankedEvents.add,
      device: device, ticket: ticket, end: endRun, season: season, board: board, watch: watch, placeOf: placeOf,
      job: function () { return job; },
      active: function () { return !!R.ticket && !R.end; },
      // A run the last visit left unfinished, told once: { wave, ended } or null.
      lost: function () { return lost; },
      lostSeen: function () { lost = null; if (!R.ticket) write('sessionStorage', KEY_R, null); }
    },
    coop: coop,
    _sha256js: function (s) { return sha256js(utf8(s)); }
  };
})();
