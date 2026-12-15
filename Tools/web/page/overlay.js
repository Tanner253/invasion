// overlay.js - INVASION: the page's own screens, drawn over the game's canvas.
//
//   hordeMenu('ranked')   the RANKED screen: address, rules, PLAY RANKED
//   hordeMenu('board')    the LEADERBOARD
//   hordeMenu('coop')     CO-OP: host or join, then the lobby   (also a page address with ?room=CODE)
//   hordeRunEnd(json)     the result card after a ranked or a co-op run
//
// While any screen is open the game is told Overlay "1" (it stops taking keys and pointers), and "0"
// when the last one closes. Everything that came from a person or the server is put on the page as
// text, never as markup. The talking is in net.js.
(function () {
  'use strict';
  var N = window.HordeNet;
  if (!N) return;
  var doc = document;
  var coarse = window.matchMedia ? window.matchMedia('(pointer: coarse)') : { matches: false };

  // ---- building blocks ----
  function el(tag, cls, text) {
    var e = doc.createElement(tag);
    if (cls) e.className = cls;
    if (text !== undefined && text !== null) e.textContent = String(text);
    return e;
  }
  function add(parent) { for (var i = 1; i < arguments.length; i++) if (arguments[i]) parent.appendChild(arguments[i]); return parent; }
  function clear(e) { while (e.firstChild) e.removeChild(e.firstChild); }
  function button(label, cls, onClick) {
    var b = el('button', 'hx-btn hx-cut' + (cls ? ' ' + cls : ''), label);
    b.type = 'button';
    b.addEventListener('click', function () { if (!b.disabled) onClick(b); });
    return b;
  }
  function field(opts) {
    var wrap = el('div', 'hx-field hx-cut' + (opts.cls ? ' ' + opts.cls : '')), input = el('input');
    input.type = 'text'; input.autocomplete = 'off'; input.spellcheck = false;
    input.setAttribute('autocapitalize', opts.caps || 'off'); input.setAttribute('autocorrect', 'off');
    input.setAttribute('aria-label', opts.label);
    if (opts.placeholder) input.placeholder = opts.placeholder;
    if (opts.max) input.maxLength = opts.max;
    if (opts.mode) input.inputMode = opts.mode;
    if (opts.hint) input.enterKeyHint = opts.hint;
    wrap.appendChild(input);
    // Landscape keyboards can leave no empty space to tap outside the field.
    // Dismissing the keyboard must never join a room or spend an attempt.
    var done = button('✓', 'dismiss-keyboard', function () { input.blur(); });
    done.setAttribute('aria-label', HX_L.T('CLOSE'));
    done.addEventListener('pointerdown', function (e) { e.preventDefault(); });
    wrap.appendChild(done);
    return { wrap: wrap, input: input };
  }
  var isField = function (e) { return !!e && (e.tagName === 'INPUT' || e.tagName === 'TEXTAREA'); };
  var num = function (n) { return HX_L.num(n); };
  // "3 d 4 h", "2 h 15 min", "12 min", "40 s", with spaces that do not break a line.
  function span(sec) {
    sec = Math.max(0, Math.round(sec));
    var d = Math.floor(sec / 86400), h = Math.floor(sec % 86400 / 3600), m = Math.floor(sec % 3600 / 60), t;
    if (d >= 1) t = HX_L.F('{0} d {1} h', d, h);
    else if (h >= 1) t = HX_L.F('{0} h {1} min', h, m);
    else if (m >= 1) t = HX_L.F('{0} min', m);
    else t = HX_L.F('{0} s', sec);
    return t.replace(/ /g, '\u00a0');
  }
  function ago(at) {
    var s = Math.max(0, (Date.now() - at) / 1000);
    if (s < 60) return HX_L.T('just now');
    if (s < 3600) return HX_L.F('{0} min ago', Math.floor(s / 60));
    if (s < 86400) return HX_L.F('{0} h ago', Math.floor(s / 3600));
    if (s < 30 * 86400) return HX_L.F('{0} d ago', Math.floor(s / 86400));
    try { return new Date(at).toLocaleDateString(doc.documentElement.lang || undefined); } catch (e) { return ''; }
  }
  // The daily prize in SOL by place, as the server sends it (rules.rewards); this copy until it answers.
  // INVASION has no prizes yet: an empty list hides the prize box, the Prize column and every line that promises one.
  var REWARDS = [];
  function sol(v) { return HX_L.F('{0} SOL', String(Math.round(v * 1000) / 1000)); }
  function totalSol(r) { var t = 0; for (var i = 0; i < r.length; i++) t += r[i]; return Math.round(t * 1000) / 1000; }
  function seasonName(s) { return s && s.daily ? HX_L.F('Day {0}', s.id) : s ? s.name : ''; }
  // Time to the next 00:00 UTC: the daily cut, whether or not the server has answered yet.
  function toCut() { var d = new Date(); return (Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate() + 1) - d.getTime()) / 1000; }
  // The prize box: who gets what, and the countdown to the cut. Returns { el, set(rewards), tick() }.
  function prizeBox() {
    var box = el('div', 'hx-prize hx-cut'), head = el('div', 'hx-label'), list = el('ol', 'hx-prize-list'), cut = el('div', 'hx-prize-cut');
    var rewards = REWARDS;
    function set(r) {
      if (r) rewards = r;
      box.hidden = !rewards.length;
      head.textContent = HX_L.F('Daily prize: the top {0} share {1}', rewards.length, sol(totalSol(rewards)));
      clear(list);
      var i = 0;
      while (i < rewards.length) {
        var j = i;
        while (j + 1 < rewards.length && rewards[j + 1] === rewards[i]) j++;
        var li = el('li', i < 3 ? 'top' : '');
        add(li, el('span', 'p', j > i ? HX_L.F('{0}-{1}', i + 1, j + 1) : HX_L.F('#{0}', i + 1)),
          el('b', '', j > i ? HX_L.F('{0} each', sol(rewards[i])) : sol(rewards[i])));
        list.appendChild(li);
        i = j + 1;
      }
    }
    function tick() { cut.textContent = HX_L.F('Day ends in {0} (00:00 UTC). Paid by hand to the address on the run.', span(toCut())); }
    add(box, head, list, cut); set(null); tick();
    return { el: box, set: set, tick: tick, rewards: function () { return rewards; } };
  }
  function seasonLine(s) {
    if (!s) return '';
    // Past midnight before the server has been asked again: the day is over, not 'ends in 0 s'.
    if (s.daily && !s.ended && !s.frozen) return s.endsAt > Date.now() ? HX_L.F('ends in {0}', span((s.endsAt - Date.now()) / 1000)) : HX_L.T('day over');
    if (s.ended || Date.now() >= s.endsAt) return HX_L.T('season over');
    if (s.frozen) return HX_L.T('board closed');
    return HX_L.F('ends in {0}', span((s.endsAt - Date.now()) / 1000));
  }

  // ---- the layer and its screens ----
  var root = el('div', 'hx'); root.id = 'hx'; root.hidden = true;
  var strip = el('div', 'hx-strip'); strip.hidden = true; strip.setAttribute('role', 'status'); strip.setAttribute('aria-live', 'polite');
  var stack = [];          // the open screens; the last one is shown
  var top = function () { return stack[stack.length - 1] || null; };

  function Screen(name) {
    this.name = name; this.el = null; this.dead = false; this.busy = false; this.timers = []; this.stops = [];
  }
  Screen.prototype.every = function (ms, fn) { this.timers.push(setInterval(fn, ms)); };
  Screen.prototype.esc = function () { if (!this.busy) pop(); };

  function focusFirst(scr) {
    var want = scr.first ? scr.first() : null;
    if (!want || want.disabled) { var f = focusables(scr); want = f[0] || scr.el; }
    // On a touch screen a field is not focused by itself: that would raise the keyboard over the screen just opened.
    if (coarse.matches && isField(want)) want = scr.el;
    // A card the game opened by itself takes no button under the keys: Space or Enter, still held for the game,
    // would press it. The plate has the focus until the player clicks, taps or presses Tab.
    if (scr.auto) want = scr.el;
    try { want.focus({ preventScroll: true }); } catch (e) { /* not focusable */ }
    scr.placed = want;
  }
  // The main button lit up: move the focus to it, unless the player has put the focus somewhere themselves.
  function refocus(scr) {
    if (scr.dead || top() !== scr || scr.auto) return;
    var a = doc.activeElement;
    if (a === scr.placed || a === scr.el || a === doc.body || !a) focusFirst(scr);
  }
  function focusables(scr) {
    var all = scr.el.querySelectorAll('button, input, [tabindex="0"]'), out = [];
    for (var i = 0; i < all.length; i++) if (!all[i].disabled && all[i].offsetParent !== null) out.push(all[i]);
    return out;
  }
  // 'auto': the game opened it, not the player (a result card).
  var swap = -1;            // the stack index being drawn again in a new language (see relang)
  function push(scr, over, auto) {
    if (swap >= 0) {
      var old = stack[swap];
      scr.auto = old.auto; scr.el.hidden = old.el.hidden;
      stack[swap] = scr;
      root.appendChild(scr.el);
      return scr;
    }
    if (!over) while (stack.length) drop(stack.pop());
    else if (top()) top().el.hidden = true;
    scr.auto = !!auto;
    stack.push(scr);
    root.appendChild(scr.el);
    if (root.hidden) { root.hidden = false; N.game('Overlay', '1'); historyIn(); }
    layout();
    focusFirst(scr);
    return scr;
  }
  function drop(scr) {
    scr.dead = true;
    for (var i = 0; i < scr.timers.length; i++) clearInterval(scr.timers[i]);
    for (var k = 0; k < scr.stops.length; k++) { try { scr.stops[k](); } catch (e) { /* its own business */ } }
    if (scr.el.parentNode) scr.el.parentNode.removeChild(scr.el);
  }
  function pop() {
    var scr = stack.pop();
    if (!scr) return;
    drop(scr);
    if (top()) { top().el.hidden = false; if (top().shown) top().shown(); focusFirst(top()); }
    else hide();
  }
  function closeAll() {
    if (!stack.length) return;
    while (stack.length) drop(stack.pop());
    hide();
  }
  function hide() {
    if (root.hidden) return;
    root.hidden = true; root.classList.remove('kb');
    root.style.top = root.style.height = root.style.left = root.style.width = '';
    N.game('Overlay', '0');
    historyOut();
    var canvas = doc.getElementById('unity-canvas');
    if (canvas) { try { canvas.focus({ preventScroll: true }); } catch (e) { /* no canvas to give the keys back to */ } }
  }

  // A plate with a title, a line at the right of it, a close button, a body and a foot.
  function frame(name, title, closeLabel) {
    var scr = new Screen(name);
    var p = scr.el = el('section', 'hx-plate hx-cut');
    p.setAttribute('role', 'dialog'); p.setAttribute('aria-modal', 'true'); p.setAttribute('aria-label', title); p.tabIndex = -1;
    scr.head = el('header', 'hx-head');
    scr.side = el('div', 'hx-side');
    scr.x = button(closeLabel || HX_L.T('CLOSE'), 'small', function () { scr.esc(); });
    add(scr.head, el('h2', 'hx-title', title), scr.side, scr.x);
    scr.body = el('div', 'hx-body');
    scr.foot = el('footer', 'hx-foot');
    scr.msg = el('div', 'hx-msg'); scr.msg.setAttribute('role', 'status'); scr.msg.setAttribute('aria-live', 'polite');
    scr.foot.appendChild(scr.msg);
    add(p, scr.head, scr.body, scr.foot);
    scr.say = function (text, tone) { scr.msg.textContent = text || ''; scr.msg.className = 'hx-msg' + (tone ? ' ' + tone : ''); };
    scr.sideText = function (main, small) { clear(scr.side); if (main) scr.side.appendChild(doc.createTextNode(main)); if (small) scr.side.appendChild(el('small', '', small)); };
    return scr;
  }
  // A centred card: a small heading, two large numbers, a verdict, buttons.
  function card(name, kicker) {
    var scr = new Screen(name);
    var p = scr.el = el('section', 'hx-plate hx-cut card');
    p.setAttribute('role', 'dialog'); p.setAttribute('aria-modal', 'true'); p.setAttribute('aria-label', kicker); p.tabIndex = -1;
    scr.x = button(HX_L.T('CLOSE'), 'small hx-card-x', function () { scr.esc(); });
    scr.body = el('div', 'hx-body');
    scr.verdict = el('div', 'hx-verdict'); scr.verdict.setAttribute('role', 'status'); scr.verdict.setAttribute('aria-live', 'polite');
    scr.detail = el('p', 'hx-detail');
    scr.stats = el('div', 'hx-stats');
    add(scr.body, el('div', 'hx-kicker', kicker), scr.stats, scr.verdict, scr.detail);
    scr.foot = el('footer', 'hx-foot');
    add(p, scr.x, scr.body, scr.foot);
    scr.stat = function (value, label) { var s = el('div', 'hx-stat'); add(s, el('b', '', value), el('span', '', label)); scr.stats.appendChild(s); return s; };
    scr.say = function (verdict, tone, detail, detailTone) {
      scr.verdict.textContent = verdict || ''; scr.verdict.className = 'hx-verdict' + (tone ? ' ' + tone : '');
      scr.detail.textContent = detail || ''; scr.detail.className = 'hx-detail' + (detailTone ? ' ' + detailTone : '');
    };
    return scr;
  }

  // ---- the back gesture or button closes the screen on top, as Esc does ----
  // A screen that opens over the game adds one entry to the history; closing the last one takes it away.
  var pushedState = false, backing = false;
  function historyIn() {
    if (pushedState || !window.history || !history.pushState) return;
    try { history.pushState({ hx: 1 }, ''); pushedState = true; } catch (e) { /* not allowed here */ }
  }
  function historyOut() {
    if (!pushedState) return;
    pushedState = false;
    if (history.state && history.state.hx) { backing = true; history.back(); }
  }
  window.addEventListener('popstate', function () {
    if (backing) { backing = false; if (top()) historyIn(); return; }   // our own step back; a screen opened meanwhile
    pushedState = false;
    var scr = top();
    if (!scr) return;
    if (isField(doc.activeElement)) doc.activeElement.blur();
    scr.esc();
    if (top()) historyIn();                          // still a screen open (or it would not close): stay on the page
  });

  // ---- keys, focus and pointers stay in the open screen ----
  window.addEventListener('keydown', function (e) {
    var scr = top();
    if (!scr) return;
    e.stopImmediatePropagation();                 // neither the game nor the page's own key handler sees it
    if (e.isComposing || e.keyCode === 229) return; // Return accepts an IME candidate.
    if (e.key === 'Escape' || e.key === 'Esc') { e.preventDefault(); if (isField(doc.activeElement) && root.classList.contains('kb')) doc.activeElement.blur(); else scr.esc(); return; }
    if (e.key === 'Tab') {
      scr.auto = false;
      var f = focusables(scr), at = f.indexOf(doc.activeElement);
      if (!f.length) { e.preventDefault(); return; }
      if (at < 0 || (e.shiftKey && at === 0) || (!e.shiftKey && at === f.length - 1)) {
        e.preventDefault();
        f[e.shiftKey ? f.length - 1 : 0].focus();
      }
      return;
    }
    if (e.key === 'Enter' && isField(e.target)) { e.preventDefault(); if (scr.enter) scr.enter(e.target); }
  }, true);
  window.addEventListener('keypress', function (e) { if (top()) e.stopImmediatePropagation(); }, true);
  doc.addEventListener('focusin', function (e) {
    var scr = top();
    if (scr && e.target !== scr.el && !scr.el.contains(e.target)) focusFirst(scr);
    if (scr) setTimeout(layout, 0);
  });
  doc.addEventListener('focusout', function () { if (top()) setTimeout(layout, 60); });
  ['pointerdown', 'pointerup', 'pointermove', 'pointercancel', 'mousedown', 'mouseup', 'mousemove', 'click', 'dblclick', 'wheel',
    'touchstart', 'touchmove', 'touchend', 'touchcancel', 'contextmenu', 'selectstart', 'dragstart', 'gesturestart', 'paste', 'copy', 'cut'].forEach(function (n) {
    root.addEventListener(n, function (e) {
      e.stopPropagation();
      if ((n === 'pointerdown' || n === 'touchstart' || n === 'mousedown') && top()) top().auto = false;
      // The page forbids the context menu and selecting; a text field needs both to be pasted into.
      if ((n === 'contextmenu' || n === 'selectstart' || n === 'dragstart' || n === 'gesturestart') && !isField(e.target)) e.preventDefault();
    }, n === 'wheel' || n.indexOf('touch') === 0 ? { passive: true } : false);
  });

  // ---- the software keyboard ----
  // It covers half of a phone on its side. The layer follows the part of the page still in view, and
  // while a field is being typed in only that field and what belongs to it are shown.
  var vv = window.visualViewport || null, fullH = 0, fullW = 0;
  function layout() {
    if (root.hidden) return;
    var h = vv ? vv.height : window.innerHeight, w = vv ? vv.width : window.innerWidth;
    if (Math.abs(w - fullW) > 1) { fullW = w; fullH = h; }
    if (h > fullH) fullH = h;
    var a = doc.activeElement, typing = isField(a) && root.contains(a);
    // Rotation with the keyboard already open can give us a shortened first measurement.
    var kb = typing && (h < Math.max(fullH, window.innerHeight) - 80 || (coarse.matches && h < 240));
    if (vv && (kb || vv.offsetTop > 0 || vv.height < window.innerHeight - 1)) {
      root.style.top = vv.offsetTop + 'px'; root.style.left = vv.offsetLeft + 'px';
      root.style.height = h + 'px'; root.style.width = w + 'px';
    } else root.style.top = root.style.height = root.style.left = root.style.width = '';
    if (kb !== root.classList.contains('kb')) root.classList.toggle('kb', kb);
    if (kb) {
      var scr = top(), g = a;
      while (g && g !== root && !(g.classList && g.classList.contains('hx-group'))) g = g.parentNode;
      if (scr && scr.body && g && g !== root) {
        var body = scr.body.getBoundingClientRect(), field = a.getBoundingClientRect();
        if (field.top < body.top || field.bottom > body.bottom)
          scr.body.scrollTop += field.top - body.top - 2;
      }
    }
  }
  if (vv) { vv.addEventListener('resize', layout); vv.addEventListener('scroll', layout); }
  window.addEventListener('resize', layout);

  // =====================================================================================
  // Not switched on
  // =====================================================================================
  function openOff(title, again) {
    var scr = frame('off', title);
    scr.again = again;
    scr.el.classList.add('narrow');
    add(scr.body, el('p', 'hx-lead', HX_L.T('Online play is not switched on yet for this copy of the game.')),
      el('p', 'hx-dim', HX_L.T('Solo play works as always. Ranked, the leaderboard and co-op open here when the server is up.')));
    scr.foot.hidden = true;
    return push(scr);
  }

  // =====================================================================================
  // RANKED
  // =====================================================================================
  // One plain sentence for every way the server can refuse a ticket.
  function ticketSentence(t) {
    var wait = t.retryAfter > 0 ? span(t.retryAfter) : '';
    switch (t.reason) {
      case 'session_limit': case 'device_limit':
        return wait ? HX_L.F("Today's ten ranked runs are used up on this device. More in {0}, at midnight UTC.", wait)
          : HX_L.T("Today's ten ranked runs are used up on this device. More at midnight UTC.");
      case 'network_limit': return wait ? HX_L.F('Too many ranked runs were started from your network this hour. Try again in {0}.', wait)
        : HX_L.T('Too many ranked runs were started from your network this hour. Try again within the hour.');
      case 'pending_limit': return HX_L.T('Your earlier runs are still waiting for the replay check. Play again when one has been judged: try in a minute.');
      case 'rate_limited': return wait ? HX_L.F('Too many tries in a row. Wait {0}, then press PLAY RANKED again.', wait)
        : HX_L.T('Too many tries in a row. Wait a moment, then press PLAY RANKED again.');
      case 'build_not_active': return HX_L.T('A newer version of the game is out. Reload the page to get it, then play ranked.');
      case 'season_frozen': return HX_L.T('This season is over and its board is closed. Ranked opens again with the next season.');
      case 'no_season': return HX_L.T('No season is running right now. Ranked opens again with the next one.');
      // t.message is the server's own sentence (English), shown as it came.
      case 'banned': return t.message ? HX_L.F('{0} Solo play and co-op still work.', t.message)
        : HX_L.T('This device is banned from ranked play. Solo play and co-op still work.');
      case 'bad_address': return HX_L.T('The server did not take that address. Paste it again and check both ends.');
      case 'bad_device': case 'bad_build': return HX_L.T('This browser could not be set up for ranked play. Try another browser.');
      case 'origin': return HX_L.T('This copy of the game is not allowed to reach the ranked server.');
      case 'offline': return HX_L.T('No connection to the ranked server. Check your connection and try again.');
      case 'unsent': return HX_L.T('Your last run is still on its way to the server. Wait for it to arrive, then play again.');
      case 'off': return HX_L.T('Online play is not switched on yet for this copy of the game.');
      default: return HX_L.F('The ranked server is having trouble. Try again in a moment. ({0})', t.reason);
    }
  }
  // What is wrong with an address, as it is typed.
  function addressHint(v) {
    var c = N.checkAddress(v);
    if (c.ok) return { tone: 'good', text: HX_L.P(v.length, 'Looks right: {1}, {0} character.', 'Looks right: {1}, {0} characters.', N.shortAddress(v)) };
    switch (c.why) {
      case 'empty': return { tone: '', text: HX_L.T('Only the public address. Never type a seed phrase or a private key here, or anywhere in this game.') };
      case 'char': return { tone: 'bad', text: HX_L.F('"{0}" is never part of an address. Paste it again instead of typing it.', c.ch) };
      case 'short': return { tone: 'bad', text: HX_L.P(c.len, 'Too short: {0} character, an address has 32 to 44.', 'Too short: {0} characters, an address has 32 to 44.') };
      case 'long': return { tone: 'bad', text: HX_L.P(c.len, 'Too long: {0} character, an address has 32 to 44.', 'Too long: {0} characters, an address has 32 to 44.') };
      default: return { tone: 'bad', text: HX_L.T('That is not a whole address: a character is wrong or missing. Paste it again.') };
    }
  }
  function pasteInto(input, done, refused) {
    var no = function () { refused(coarse.matches ? HX_L.T('The browser kept the clipboard to itself. Hold a finger on the field and choose Paste.') : HX_L.T('The browser kept the clipboard to itself. Click the field and press Ctrl+V (Cmd+V on a Mac).')); };
    if (navigator.clipboard && navigator.clipboard.readText) {
      navigator.clipboard.readText().then(function (t) { input.value = String(t || '').replace(/\s+/g, ''); done(); }, no);
    } else no();
  }
  // Take a ticket and start the run. 'say' shows the wait and the refusal. While it is on its way the
  // screen cannot be closed: the buttons in scr.locks are greyed out, and Esc waits too.
  function startRanked(scr, address, say, idle) {
    var lock = function (on) { scr.busy = on; (scr.locks || [scr.x]).forEach(function (b) { if (b) b.disabled = on; }); };
    lock(true);
    say(HX_L.T('Getting a ticket, a few seconds.'), '');
    N.ranked.ticket(address).then(function (t) {
      lock(false);
      if (t.ok) {
        closeAll();
        N.ranked.lostSeen();
        notice('ranked-net', '');
        N.game('RankedStart', JSON.stringify({ seed: t.seed, ticket: t.ticket, expiresAt: t.expiresAt }));
        return;
      }
      if (scr.dead) return;
      // Runs still waiting for their check, or tries too fast: nothing is wrong, it only has to wait.
      say(ticketSentence(t), t.reason === 'pending_limit' || t.reason === 'rate_limited' ? 'warn' : 'bad');
      idle(t);
    });
  }

  function openRanked() {
    if (!N.on) return openOff(HX_L.T('RANKED'), openRanked);
    var scr = frame('ranked', HX_L.T('RANKED'));
    scr.again = openRanked;
    var cols = el('div', 'hx-cols addr'), left = el('div', 'hx-col'), right = el('div', 'hx-col');

    var lost = N.ranked.lost();
    if (lost) {
      var note = el('div', 'hx-notice hx-cut hx-nokb', lost.ended
        ? HX_L.T('Your last ranked run had ended, but the page was reloaded before it reached the server. It was not counted.')
        : HX_L.T('Your last ranked run ended when the page was reloaded. A ranked run cannot be picked up again, so it was not counted.'));
      scr.body.appendChild(note);
      scr.stops.push(N.ranked.lostSeen);
    }

    var lead = el('p', 'hx-lead hx-nokb', HX_L.T('Each day starts a fresh board. Your address is your name on it.'));
    left.appendChild(lead);
    var prize = prizeBox();
    function paid() { return prize.rewards().length > 0; }
    function leadText() { lead.textContent = paid() ? HX_L.T('Each day the top 10 share the prize, paid by hand in SOL to the address you enter.') : HX_L.T('Each day starts a fresh board. Your address is your name on it.'); }
    leadText();
    var group = el('div', 'hx-group');
    group.appendChild(el('div', 'hx-label', HX_L.T('Your Solana address')));
    var row = el('div', 'hx-row'), hint = el('div', 'hx-note');
    var f = field({ label: HX_L.T('Your Solana address'), placeholder: HX_L.T('Paste your address'), max: 64, hint: 'done', cls: 'addr' });
    var saved = el('div', 'hx-saved hx-cut');
    // CHANGE puts the saved address in the field, selected: a paste replaces it, and nothing is lost by a slip.
    var change = button(HX_L.T('CHANGE'), 'small', function () { f.input.value = N.address(); edit(true); f.input.focus(); try { f.input.select(); } catch (e) { /* nothing to select */ } });
    var paste = button(HX_L.T('PASTE'), 'small', function () {
      pasteInto(f.input, function () { check(); if (N.checkAddress(f.input.value).ok) play.focus(); }, function (why) { f.input.focus(); hint.textContent = why; hint.className = 'hx-note'; });
    });
    add(row, f.wrap, saved, paste, change);
    add(group, row, hint);
    left.appendChild(group);

    right.appendChild(prize.el);           // the right column scrolls: on a phone the left one has no room
    right.appendChild(el('div', 'hx-label', HX_L.T('Ranked rules')));
    var rules = el('ul', 'hx-rules');
    [HX_L.T('A fresh map every run.'), HX_L.T('Fixed rules: no perks, no opening film.'), HX_L.T('Speed up to 3x.'), HX_L.T('10 minutes of pause in total.'), HX_L.T('One try at a time, ten a day.')]
      .forEach(function (t) { rules.appendChild(el('li', '', t)); });
    right.appendChild(rules);
    add(cols, left, right);
    scr.body.appendChild(cols);

    var reload = button(HX_L.T('RELOAD'), '', function () { location.reload(); });
    reload.hidden = true;
    var play = button(HX_L.T('PLAY RANKED'), 'go', function () {
      var a = editing ? f.input.value : N.address();
      if (!N.checkAddress(a).ok) { edit(true); check(); f.input.focus(); scr.say(a ? HX_L.T('That address is not right yet: see under the field.') : HX_L.T('Paste your address first.'), 'bad'); return; }
      N.setAddress(a);
      play.disabled = true; play.textContent = HX_L.T('GETTING A TICKET');
      startRanked(scr, a, scr.say, function (t) {
        play.disabled = false; play.textContent = HX_L.T('PLAY RANKED');
        reload.hidden = t.reason !== 'build_not_active';
      });
    });
    add(scr.foot, reload, play);
    scr.locks = [scr.x, change, paste];

    var editing = false;
    function edit(on) {
      editing = on;
      f.wrap.hidden = paste.hidden = !on;
      saved.hidden = change.hidden = on;
      if (on) check();
      else { saved.textContent = N.shortAddress(N.address()); hint.textContent = paid() ? HX_L.T('Kept on this device. The prize would go to this address.') : HX_L.T('Kept on this device.'); hint.className = 'hx-note'; }
    }
    function check() {
      var v = f.input.value.replace(/\s+/g, '');
      if (v !== f.input.value) f.input.value = v;
      var h = addressHint(v);
      hint.textContent = h.text; hint.className = 'hx-note' + (h.tone ? ' ' + h.tone : '');
      f.wrap.className = 'hx-field hx-cut addr' + (h.tone ? ' ' + h.tone : '');
    }
    f.input.addEventListener('input', function () { check(); scr.say(''); });
    edit(!N.address());
    scr.enter = function () { f.input.blur(); if (N.checkAddress(f.input.value).ok) play.focus(); };
    scr.first = function () { return editing ? f.input : play; };

    // The season: its name and the time left, counted down while the screen is open.
    // Once the day has ended the next one is asked for, at most every 30 s, so the line moves on to it.
    var season = null, asked = 0;
    function tick() {
      if (season && season.daily && Date.now() >= season.endsAt && Date.now() - asked >= 30000) {
        asked = Date.now();
        N.ranked.season(true).then(function (r) { if (!scr.dead && r.ok && r.data.season) { season = r.data.season; tick(); } });
      }
      if (season) scr.sideText(seasonName(season), seasonLine(season));
      prize.tick();
    }
    N.ranked.season().then(function (r) {
      if (scr.dead) return;
      if (r.ok) {
        season = r.data.season; prize.set(r.data.rules && r.data.rules.rewards); leadText(); tick();
        if (season.frozen) scr.say(ticketSentence({ reason: 'season_frozen' }), 'warn');
        else if (r.data.builds && r.data.builds.indexOf(N.build) < 0) { scr.say(ticketSentence({ reason: 'build_not_active' }), 'warn'); reload.hidden = false; }
      } else if (!scr.msg.textContent) scr.say(ticketSentence(r), 'warn');
    });
    scr.every(1000, tick);
    return push(scr);
  }

  // =====================================================================================
  // After a ranked run
  // =====================================================================================
  // Why a run was not counted, in plain words.
  function notCounted(reason) {
    switch (reason) {
      case 'not_started_here': case 'no_ticket': case 'bad_signature': case 'wrong_session':
        return HX_L.T('The server has no ticket for this run. Start a ranked run with PLAY RANKED.');
      case 'ticket_abandoned': return HX_L.T('A newer ranked run was started in this browser, so this one stopped counting.');
      case 'already_submitted': return HX_L.T('This run has been sent before. A run counts once.');
      case 'expired': return HX_L.T('The run outlasted its ticket: three hours, or the end of the season.');
      case 'build_retired': return HX_L.T('This version of the game is no longer taken. Reload the page to get the new one.');
      case 'banned': return HX_L.T('This device is banned from ranked play.');
      case 'season_frozen': return HX_L.T('The season closed before the run came in.');
      case 'bad_log': case 'log_too_long': case 'too_large': return HX_L.T('The record of your orders did not arrive whole, so the run cannot be checked.');
      case 'tick_before_log': case 'wave_mismatch': case 'wave_tick': case 'wave_score': case 'wave_order':
        return HX_L.T('The wave reports and the final result do not fit together. That can happen when the connection drops for long.');
      case 'score_too_high': return HX_L.T('The score is more than the time played allows.');
      case 'too_fast': return HX_L.T('The run went faster than the game can run.');
      case 'too_slow': return HX_L.T('The run stood still for more than the 10 minutes of pause ranked allows.');
      case 'pending_limit': return HX_L.T('Your earlier runs are still waiting for the replay check, so this one was not taken.');
      case 'origin': return HX_L.T('This copy of the game is not allowed to reach the ranked server.');
      default: return HX_L.F('The server did not take the run. ({0})', reason);
    }
  }

  function openRankedResult(job, auto, restart) {
    // The game told the same end twice: its card is already up.
    for (var k = 0; k < stack.length; k++) if (stack[k].job === job) return stack[k];
    var scr = card('result', HX_L.T('Ranked run'));
    scr.job = job;
    scr.restart = !!restart;                         // RESTART RUN in the game: a new ticket as soon as this run is in
    scr.again = function () { return openRankedResult(job, auto); };
    scr.stat(num(job.score), HX_L.T('Score'));
    scr.stat(String(job.wave), HX_L.T('Wave'));
    var boardBtn = button(HX_L.T('LEADERBOARD'), '', function () { openBoard(true); });
    var again = button(HX_L.T('PLAY AGAIN'), 'go', function () {
      var a = N.address();
      if (!a) { openRanked(); return; }
      again.disabled = true; note.hidden = false;
      var tell = function (text, tone) { note.textContent = text; note.className = 'hx-detail' + (tone ? ' ' + tone : ''); };
      startRanked(scr, a, tell, function (t) {
        if (!t || (t.reason !== 'pending_limit' && t.reason !== 'rate_limited')) { again.disabled = false; return; }
        // RESTART RUN twice in a row: the run just left and the one before are both waiting for the replay check,
        // and the server takes no third. Say so plainly, count down to its Retry-After and try again by itself.
        if (t.reason === 'pending_limit' && fromRestart)
          tell(HX_L.T('The run you left and the one before it are both waiting for the replay check, and two is the most that can wait at once. The new run starts as soon as one is judged: this page tries again by itself.'), 'warn');
        cooldown(t.retryAfter);
      });
    });
    // After a refusal that only has to wait: PLAY AGAIN counts down, then is free again; after RESTART RUN it presses itself.
    var fromRestart = !!restart, waitLeft = 0, waitTimer = 0;
    function cooldown(sec) {
      waitLeft = Math.max(5, Math.min(300, sec > 0 ? sec : 60));
      again.disabled = true;
      again.textContent = HX_L.F('PLAY AGAIN  {0}', span(waitLeft));
      clearInterval(waitTimer);
      waitTimer = setInterval(function () {
        if (scr.dead) { clearInterval(waitTimer); return; }
        if (--waitLeft > 0) { again.textContent = HX_L.F('PLAY AGAIN  {0}', span(waitLeft)); return; }
        clearInterval(waitTimer);
        again.textContent = HX_L.T('PLAY AGAIN');
        again.disabled = !!scr.busy;
        if (fromRestart && !again.disabled) again.click();
      }, 1000);
    }
    scr.stops.push(function () { clearInterval(waitTimer); });
    var note = el('p', 'hx-detail'); note.hidden = true; note.setAttribute('role', 'status');
    scr.body.appendChild(note);
    var closeBtn = button(HX_L.T('CLOSE'), '', function () { scr.esc(); });
    add(scr.foot, boardBtn, again, closeBtn);
    scr.x.hidden = true;                             // CLOSE sits with the other buttons here
    scr.locks = [closeBtn, boardBtn];
    scr.first = function () { return again.disabled ? boardBtn : again; };

    var watching = false;
    function show() {
      if (scr.dead) return;
      var r = job.result, was = again.disabled;
      again.disabled = job.state !== 'done' || scr.busy || waitLeft > 0;
      if (was && !again.disabled) refocus(scr);
      if (scr.restart && !again.disabled) { scr.restart = false; setTimeout(function () { if (!scr.dead && !again.disabled) again.click(); }, 0); }
      if (job.state !== 'done') {
        if (job.state === 'retry' || job.tries > 0) scr.say(HX_L.T('No connection'), 'warn', HX_L.T('Your run is kept on this page and is sent again every few seconds. Do not close the page.'));
        else if (job.state === 'sending' && Date.now() - (job.since || Date.now()) > 9000) scr.say(HX_L.T('Sending your run'), '', HX_L.T('Still sending: the connection is slow. Keep this page open.'));
        else scr.say(HX_L.T('Sending your run'), '', HX_L.T('One moment.'));
        return;
      }
      if (r.status === 'below') {
        if (r.reason === 'own_best') scr.say(HX_L.T('Not above your own best'), '', HX_L.F('This address has {0} this season. Only your best run counts.', num(r.cutoff)));
        else if (r.reason === 'answer_lost') scr.say(HX_L.T('Not high enough for the board'), '', HX_L.T('The run reached the server and was below the last place or your own best.'));
        else scr.say(HX_L.T('Not high enough for the board'), '', HX_L.F('The last place has {0}.', num(r.cutoff)));
      } else if (r.status === 'rejected') {
        scr.say(HX_L.T('Not counted'), 'bad', notCounted(r.reason));
      } else {
        // 'pending', or 'sent' (it arrived, the answer was lost): the board says the rest.
        if (!watching) {
          watching = true;
          if (r.run) scr.say(HX_L.T('Waiting for the replay check'), 'warn', HX_L.T('The server plays your orders again before the score counts.'));
          else scr.say(HX_L.T('Sent'), 'warn', HX_L.T('The answer was lost on the way. Looking for your run on the board.'));
          scr.stops.push(N.ranked.watch({ run: r.run, address: job.address, score: job.score, wave: job.wave }, judged));
        }
      }
    }
    function judged(w) {
      if (scr.dead) return;
      if (w.state === 'pending') scr.say(HX_L.T('Waiting for the replay check'), 'warn', HX_L.F('If it passes: place {0} among the checked runs.', num(w.place)));
      else if (w.state === 'verified') scr.say(HX_L.F('Verified, rank {0}', num(w.rank)), 'good', HX_L.T('The replay matched. Your score stands.'));
      else if (w.state === 'verified_off') scr.say(HX_L.T('Verified'), 'good', HX_L.T('The replay matched, but better runs keep this one off the board.'));
      else if (w.state === 'rejected') scr.say(HX_L.T('Rejected by the replay check'), 'bad', HX_L.T('The server played your orders again and got a different result. The run does not count.'));
      else if (w.state === 'looking') { /* the sentence already up says it */ }
      else if (w.state === 'unknown') scr.say(HX_L.T('Not on the board'), 'warn', HX_L.T('Its answer was lost on the way, and it is neither waiting nor on the board: turned down, or kept off by better runs.'));
      else scr.say(HX_L.T('Still waiting for the replay check'), 'warn', HX_L.T('It is taking longer than five minutes. Look at the leaderboard later.'));
    }
    scr.onEnd = show;
    scr.every(1000, function () { if (job.state === 'sending') show(); });
    show();
    return push(scr, false, auto);
  }
  N.ranked.on(function (type, data) {
    // 'No connection' goes once the run is over one way or another, or it would stay up for the whole visit.
    if (type === 'end') {
      if (data && data.state === 'done') notice('ranked-net', '');
      for (var i = 0; i < stack.length; i++) if (stack[i].onEnd) stack[i].onEnd();
    }
    else if (type === 'waves') notice('ranked-net', data.failing ? HX_L.T('No connection') : '', true, 0);
    else if (type === 'refused') { notice('ranked-net', ''); notice('ranked-refused', HX_L.T('Run not counted') + '\n' + refusedShort(data.reason), true, 15000); }
  });
  function refusedShort(reason) {
    switch (reason) {
      case 'too_slow': return HX_L.T('paused too long');
      case 'too_fast': return HX_L.T('clock mismatch');
      case 'expired': return HX_L.T('ticket ran out');
      case 'ticket_abandoned': return HX_L.T('newer run began');
      case 'build_retired': return HX_L.T('version retired');
      case 'score_too_high': return HX_L.T('score mismatch');
      default: return HX_L.T('report refused');
    }
  }

  // =====================================================================================
  // LEADERBOARD
  // =====================================================================================
  function openBoard(over) {
    if (!N.on) return openOff(HX_L.T('LEADERBOARD'), function () { return openBoard(over); });
    var scr = frame('board', HX_L.T('LEADERBOARD'));
    scr.again = function () { return openBoard(over); };
    scr.foot.hidden = true;
    scr.el.classList.add('tall');
    scr.body.classList.add('hx-board');
    var cols = el('div', 'hx-cols');
    var left = el('div', 'hx-col'), right = el('div', 'hx-col');
    var box = el('div', 'hx-scroll hx-cut'), inner = el('div'); inner.tabIndex = 0; inner.setAttribute('aria-label', HX_L.T('The board'));
    var table = el('table', 'hx-table'), thead = el('thead'), tbody = el('tbody'), hr = el('tr');
    [[HX_L.T('#'), 'n'], [HX_L.T('Address'), ''], [HX_L.T('Score'), 'n'], [HX_L.T('Wave'), 'n'], [HX_L.T('Prize'), 'n prize'], [HX_L.T('When'), 'n']].forEach(function (h) { var th = el('th', h[1], h[0]); th.scope = 'col'; hr.appendChild(th); });
    thead.appendChild(hr); add(table, thead, tbody);
    var empty = el('div', 'hx-empty');
    add(inner, table, empty); box.appendChild(inner); left.appendChild(box);

    var mine = el('div', 'hx-mine hx-cut');
    var waitLabel = el('div', 'hx-label', HX_L.T('Waiting for the replay check'));
    var wait = el('ul', 'hx-wait');
    var upd = el('div', 'hx-updated'), updText = el('span', '', '');
    var refresh = button(HX_L.T('REFRESH'), 'small', function () { load(true); });
    add(upd, updText, refresh);
    var prize = prizeBox();
    // TODAY and YESTERDAY: the previous day's board while the server still holds it (who is paid for it).
    var days = el('div', 'hx-days'), view = null, prev = null;
    var todayBtn = button(HX_L.T('TODAY'), 'small', function () { view = null; mark(); load(true); });
    var yestBtn = button(HX_L.T('YESTERDAY'), 'small', function () { if (prev) { view = prev.id; mark(); load(true); } });
    function mark() { todayBtn.classList.toggle('on', !view); yestBtn.classList.toggle('on', !!view); }
    add(days, todayBtn, yestBtn); days.hidden = true; mark();
    add(right, days, prize.el, mine, waitLabel, wait, upd);
    add(cols, left, right);
    scr.body.appendChild(cols);
    N.ranked.season().then(function (r) {
      if (scr.dead || !r.ok) return;
      prize.set(r.data.rules && r.data.rules.rewards);
      prev = r.data.previous || null;
      days.hidden = !(r.data.season && r.data.season.daily && prev);
    });

    var at = 0, season = null, failed = '';
    function tick() {
      prize.tick();
      if (season) scr.sideText(seasonName(season), season.daily && season.ended
        ? (Date.now() < season.finalAt ? HX_L.T('day over: runs still coming in') : HX_L.T('day over: final')) : seasonLine(season));
      updText.textContent = failed ? failed : at ? (Date.now() - at < 1500 ? HX_L.T('Updated just now') : HX_L.F('Updated {0} ago', span((Date.now() - at) / 1000))) : HX_L.T('Loading the board.');
      updText.style.color = failed ? 'var(--red)' : '';
    }
    function render(d) {
      season = d.season || null;
      if (d.rewards) prize.set(d.rewards);
      var rw = prize.rewards();
      table.classList.toggle('noprize', !rw.length);
      var me = N.address(), meShort = me ? N.shortAddress(me) : '', entries = d.entries || [], pending = d.pending || [], own = null, i;
      clear(tbody);
      for (i = 0; i < entries.length && i < 100; i++) {
        var e = entries[i], tr = el('tr', (i < 3 ? 'top' : '') + (e.rank <= rw.length ? ' paid' : ''));
        var who = el('td', '', e.address);
        if (meShort && e.address === meShort) { tr.className += ' me'; who.appendChild(el('span', 'hx-tag', HX_L.T('YOU'))); if (!own) own = e; }
        add(tr, el('td', 'rank n', e.rank), who, el('td', 'score n', num(e.score)), el('td', 'n', e.wave), el('td', 'prize n', e.rank <= rw.length ? sol(rw[e.rank - 1]) : ''), el('td', 'when n', ago(e.at)));
        tbody.appendChild(tr);
      }
      // The paid places nobody holds yet are shown too, with what they pay: on today's board they are open, on a
      // finished day nobody took them.
      var taken = 0;
      for (i = 0; i < entries.length; i++) taken = Math.max(taken, entries[i].rank || 0);
      for (i = taken + 1; i <= rw.length; i++) {
        var otr = el('tr', 'open paid' + (i <= 3 ? ' top' : ''));
        add(otr, el('td', 'rank n', i), el('td', 'hx-open-slot', view ? HX_L.T('Not taken') : HX_L.T('Waiting for a player')),
          el('td', 'score n', '-'), el('td', 'n', '-'), el('td', 'prize n', sol(rw[i - 1])), el('td', 'when n', ''));
        tbody.appendChild(otr);
      }
      table.hidden = !entries.length && taken >= rw.length;
      empty.hidden = !!entries.length;
      empty.textContent = view ? HX_L.T('No verified runs that day.') : HX_L.T('No verified runs yet. Be the first.');
      clear(mine);
      if (!me) add(mine, el('span', 'hx-dim', HX_L.T('No address on this device yet. Enter one under RANKED to play for the board.')));
      else if (own) add(mine, el('span', 'hx-dim', HX_L.F('Your address {0}', meShort)), el('b', '', HX_L.F('Rank {0}  -  {1}', num(own.rank), num(own.score))));
      else add(mine, el('span', 'hx-dim', HX_L.F('Your address {0}', meShort)), el('b', '', HX_L.T('Not on the board yet')));
      clear(wait);
      for (i = 0; i < pending.length; i++) {
        var p = pending[i], li = el('li');
        add(li, el('span', '', meShort && p.address === meShort ? HX_L.F('{0}  (you)', p.address) : p.address), el('span', '', num(p.score)), el('span', '', HX_L.F('wave {0}', p.wave)));
        wait.appendChild(li);
      }
      if (!pending.length) wait.appendChild(el('li', 'hx-dim', HX_L.T('Nothing is waiting.')));
    }
    // Only the latest ask is drawn: an older answer (the other day's, or a slow reload) arriving late is dropped.
    var loads = 0;
    function load(force) {
      var want = view, mine = ++loads;
      refresh.disabled = true;
      N.ranked.board(force, want).then(function (r) {
        if (scr.dead || mine !== loads || want !== view) return;
        refresh.disabled = false;
        if (r.ok) { failed = ''; at = r.at; render(r.data); }
        else {
          failed = r.reason === 'no_season' ? HX_L.T('No season is running right now.') : r.reason === 'offline' ? HX_L.T('No connection to the ranked server.') : r.reason === 'rate_limited' ? HX_L.T('Asked too often. Wait a moment.') : HX_L.F('The board could not be read. ({0})', r.reason);
          if (!at) { table.hidden = true; empty.hidden = false; empty.textContent = failed; }
        }
        tick();
      });
    }
    scr.every(1000, tick);
    scr.every(30000, function () { load(true); });
    scr.first = function () { return refresh; };
    load(false); tick();
    return push(scr, over);
  }

  // =====================================================================================
  // CO-OP
  // =====================================================================================
  function coopSentence(code) {
    switch (code) {
      case 'no-room': return HX_L.T('No match has that code. Check the four letters with whoever sent them.');
      case 'started': return HX_L.T('That match has already started. Ask the host for a rematch, or host your own.');
      case 'full': return HX_L.T('That match is full: four players is the most.');
      case 'build': return HX_L.T('That match runs another version of the game. Reload the page so you both have the same one.');
      case 'not-ready': return HX_L.T('Not everyone is ready yet.');
      case 'limit': return HX_L.T('Too many tries, or the relay is full. Wait a minute and try again.');
      case 'state': return HX_L.T('That cannot be done right now.');
      case 'offline': return HX_L.T('No connection to the co-op relay. Check your connection; it is tried again every few seconds.');
      default: return HX_L.T('The relay did not take that. Check your name and the code.');
    }
  }
  var cleanCode = function (s) { return String(s || '').toUpperCase().replace(/[^A-HJ-NP-Z]/g, '').slice(0, 4); };

  // Host or join. 'code' fills the JOIN field (a page opened from an invite link). 'dropped': opened because
  // the lobby seat was lost with the connection.
  function openCoop(code, dropped) {
    if (!N.on) return openOff(HX_L.T('CO-OP'), function () { return openCoop(code); });
    if (N.coop.state().room && N.coop.state().phase === 'lobby') return openLobby();
    // Still seated in a match that has ended (CO-OP ROOM on the end screen): back to its result card and REMATCH.
    var cs = N.coop.state();
    if (!code && lastCoop && cs.room && (cs.phase === 'ended' || (cs.phase === 'match' && cs.over))) return openCoopResult(lastCoop);
    var scr = frame('coop', HX_L.T('CO-OP'));
    scr.again = function () { return openCoop(code); };
    scr.sideText('', HX_L.T('Up to 4 players. One base, one army, one supply. Never counts for ranked.'));

    var nameGroup = el('div', 'hx-group hx-namerow');
    var name = field({ label: HX_L.T('Your name'), placeholder: HX_L.T('What the others see'), max: 16, caps: 'words', hint: 'done' });
    name.input.value = N.name();
    add(nameGroup, el('div', 'hx-label', HX_L.T('Your name')), name.wrap);
    scr.body.appendChild(nameGroup);

    var cols = el('div', 'hx-cols even'); cols.style.alignItems = 'stretch';
    var host = el('div', 'hx-panel hx-cut hx-nokb'), join = el('div', 'hx-panel hx-cut');
    add(host, el('h3', '', HX_L.T('Host a match')), el('p', 'hx-dim', HX_L.T('You get a four-letter code and a link to send.')));
    var open = el('button', 'hx-switch'); open.type = 'button'; open.setAttribute('role', 'switch'); open.setAttribute('aria-checked', 'false');
    var track = el('i', 'hx-cut'); track.appendChild(el('b'));
    add(open, track, el('span', '', HX_L.T('Open to anyone')));
    var openNote = el('p', 'hx-note');
    function setOpen(on) { open.setAttribute('aria-checked', on ? 'true' : 'false'); openNote.textContent = on ? HX_L.T('On: listed under JOIN A MATCH for everybody.') : HX_L.T('Off: only people with the code or the link get in.'); }
    open.addEventListener('click', function () { setOpen(open.getAttribute('aria-checked') !== 'true'); });
    setOpen(false);
    // A tap on a button leaves the keyboard up on iOS, and the keyboard hides the line that answers: put it away.
    var unfocus = function () { if (isField(doc.activeElement)) doc.activeElement.blur(); };
    var hostBtn = button(HX_L.T('HOST'), 'go wide', function () { unfocus(); if (who()) { wait(HX_L.T('Opening a match.')); N.coop.host(who(), open.getAttribute('aria-checked') === 'true'); } });
    add(host, open, openNote, hostBtn);

    var codeGroup = el('div', 'hx-group');
    var codeRow = el('div', 'hx-row');
    var cf = field({ label: HX_L.T('Match code'), placeholder: HX_L.T('CODE'), max: 4, cls: 'code', caps: 'characters', hint: 'go' });
    var joinBtn = button(HX_L.T('JOIN'), 'go', function () { unfocus(); joinCode(cf.input.value); });
    add(codeRow, cf.wrap, joinBtn);
    add(codeGroup, el('h3', '', HX_L.T('Join a match')), codeRow);
    var roomsLabel = el('div', 'hx-label hx-nokb', HX_L.T('Open matches')); roomsLabel.style.marginTop = '0.9em';
    var rooms = el('ul', 'hx-rooms hx-nokb');
    rooms.appendChild(el('li', 'hx-dim', HX_L.T('Looking for open matches.')));
    add(join, codeGroup, roomsLabel, rooms);
    add(cols, host, join);
    scr.body.appendChild(cols);
    scr.foot.classList.add('hx-nokb');

    var pending = 0;
    function who() {
      var n = N.coop.cleanName(name.input.value);
      // On a touch screen the field is marked, not focused: the keyboard would cover the sentence.
      if (!n) { scr.say(HX_L.T('Enter a name first: it is what the other players see.'), 'bad'); name.wrap.classList.add('bad'); if (!coarse.matches) name.input.focus(); return ''; }
      if (n.length > 16) n = n.slice(0, 16);
      N.setName(n);
      return n;
    }
    var opened = !!dropped;   // opened with a sentence of its own
    function wait(text) {
      opened = false;
      scr.say(text, '');
      hostBtn.disabled = joinBtn.disabled = true;
      clearTimeout(pending);
      pending = setTimeout(function () { if (!scr.dead) { idle(); scr.say(HX_L.T('No answer from the relay. Try again.'), 'bad'); } }, 9000);
    }
    function idle() { clearTimeout(pending); hostBtn.disabled = false; joinBtn.disabled = cleanCode(cf.input.value).length !== 4; }
    function joinCode(c) {
      c = cleanCode(c);
      if (c.length !== 4) { scr.say(HX_L.T('A code is four letters.'), 'bad'); cf.wrap.classList.add('bad'); if (!coarse.matches) cf.input.focus(); return; }
      if (!who()) return;
      wait(HX_L.F('Joining {0}.', c));
      N.coop.join(c, who());
    }
    name.input.addEventListener('input', function () { name.wrap.classList.remove('bad'); if (scr.msg.className.indexOf('bad') >= 0) scr.say(''); });
    cf.input.addEventListener('input', function () { cf.wrap.classList.remove('bad'); var v = cleanCode(cf.input.value); if (v !== cf.input.value) cf.input.value = v; joinBtn.disabled = v.length !== 4; });
    if (code) cf.input.value = cleanCode(code);
    joinBtn.disabled = cleanCode(cf.input.value).length !== 4;
    scr.enter = function (t) { if (t === cf.input && cleanCode(cf.input.value).length === 4) { t.blur(); joinCode(cf.input.value); } else t.blur(); };
    scr.first = function () { return !name.input.value ? name.input : code ? joinBtn : hostBtn; };
    scr.stops.push(function () { clearTimeout(pending); N.coop.link(false); });

    scr.coop = function (type, data) {
      if (type === 'rooms') {
        clear(rooms);
        data.rooms.forEach(function (r) {
          var li = el('li');
          add(li, el('span', '', r.name), el('span', 'count', r.players + ' / ' + r.max), button(HX_L.T('JOIN'), 'small', function () { joinCode(r.code); }));
          if (r.players >= r.max) li.lastChild.disabled = true;
          rooms.appendChild(li);
        });
        if (!data.rooms.length) rooms.appendChild(el('li', 'hx-dim', HX_L.T('No open matches right now. Host one, or ask a friend for a code.')));
      } else if (type === 'error') {
        idle();
        if (data.code !== 'offline' || !opened) scr.say(coopSentence(data.code), 'bad');
        if (/^(no-room|full|build|started)$/.test(data.code)) cf.wrap.classList.add('bad');
      }
      else if (type === 'link') { if (data.up) { N.coop.list(); if (scr.msg.textContent === coopSentence('offline')) scr.say(''); } }
    };
    scr.every(3000, function () { N.coop.list(); });
    if (dropped) scr.say(HX_L.T('The connection dropped and your seat in the lobby was given up. Press JOIN to go back in.'), 'bad');
    N.coop.link(true);
    N.coop.list();
    return push(scr);
  }

  function openLobby() {
    var scr = frame('lobby', HX_L.T('CO-OP LOBBY'), HX_L.T('LEAVE'));
    scr.again = openLobby;
    var cols = el('div', 'hx-cols even'), left = el('div', 'hx-col'), right = el('div', 'hx-col');
    var code = el('div', 'hx-code');
    var kind = el('p', 'hx-dim');
    var link = field({ label: HX_L.T('The invite link') }); link.input.readOnly = true; link.wrap.hidden = true; link.wrap.classList.add('hx-link');
    var copied = el('p', 'hx-note');
    var copy = button(HX_L.T('COPY LINK'), 'small', function () {
      var url = location.origin + location.pathname + '?room=' + encodeURIComponent(N.coop.state().room.code);
      var ok = function () { copied.textContent = HX_L.T('Link copied. Send it to the others.'); copied.className = 'hx-note good'; };
      var byHand = function () {
        // No clipboard here: show the link so it can be copied by hand.
        link.wrap.hidden = false; link.input.value = url; link.input.focus(); link.input.select();
        var done = false;
        try { done = doc.execCommand('copy'); } catch (e) { done = false; }
        if (done) ok(); else { copied.textContent = HX_L.T('Copy the link above and send it to the others.'); copied.className = 'hx-note'; }
      };
      if (navigator.clipboard && navigator.clipboard.writeText) navigator.clipboard.writeText(url).then(ok, byHand); else byHand();
    });
    var copyRow = el('div', 'hx-row'); copyRow.appendChild(copy);
    add(left, el('div', 'hx-label', HX_L.T('Match code')), code, copyRow, link.wrap, copied, kind);
    var playersLabel = el('div', 'hx-label');
    var players = el('ul', 'hx-players');
    add(right, playersLabel, players);
    add(cols, left, right);
    scr.body.appendChild(cols);
    var ready = button(HX_L.T('READY'), 'go', function () { N.coop.ready(!iAmReady()); });
    var start = button(HX_L.T('START'), 'go', function () { start.disabled = true; N.coop.start(); });
    add(scr.foot, ready, start);

    function me() { var r = N.coop.state().room; return r ? r.players.filter(function (p) { return p.id === r.you; })[0] : null; }
    function iAmReady() { var m = me(); return !!m && m.ready; }
    // Who left since the last look, said for ten seconds: "Rex left. You are the host now."
    var seen = null, news = '', newsUntil = 0, newsTimer = 0;
    scr.stops.push(function () { clearTimeout(newsTimer); });
    function departures(r) {
      if (seen) {
        var still = {}, left = [];
        r.players.forEach(function (p) { still[p.id] = true; });
        seen.players.forEach(function (p) { if (!still[p.id]) left.push(p.name || HX_L.T('A player')); });
        if (left.length) {
          news = HX_L.F('{0} left.', left.join(', ')) + (seen.host !== r.you && r.host === r.you ? ' ' + HX_L.T('You are the host now.') : '');
          newsUntil = Date.now() + 10000;
          clearTimeout(newsTimer);
          newsTimer = setTimeout(function () { if (!scr.dead) render(); }, 10050);
        }
      }
      seen = { host: r.host, players: r.players.slice() };
      return Date.now() < newsUntil ? news + ' ' : '';
    }
    function render() {
      var r = N.coop.state().room;
      if (!r) return;
      var host = r.host === r.you, all = r.players.every(function (p) { return p.ready; }), lead = departures(r), wasOff = start.disabled;
      code.textContent = r.code;
      kind.textContent = r.open ? HX_L.T('Open to anyone: listed under JOIN A MATCH.') : HX_L.T('Invite only: people need the code or the link.');
      playersLabel.textContent = HX_L.F('Players  {0} / {1}', r.players.length, r.max);
      clear(players);
      r.players.forEach(function (p) {
        var li = el('li', 'hx-cut'), w = el('span', 'who', p.name);
        add(li, w);
        if (p.id === r.host) li.appendChild(el('span', 'hx-tag', HX_L.T('HOST')));
        if (p.id === r.you) li.appendChild(el('span', 'hx-tag dim', HX_L.T('YOU')));
        li.appendChild(el('span', 'mark' + (p.ready ? ' ready' : ''), p.ready ? HX_L.T('READY') : HX_L.T('NOT READY')));
        players.appendChild(li);
      });
      for (var i = r.players.length; i < r.max; i++) players.appendChild(el('li', 'hx-cut open', HX_L.T('Open seat')));
      ready.hidden = host; start.hidden = !host;
      ready.textContent = iAmReady() ? HX_L.T('NOT READY') : HX_L.T('READY');
      ready.className = 'hx-btn hx-cut' + (iAmReady() ? '' : ' go');
      start.disabled = !all;
      if (host) scr.say(lead + (r.players.length === 1 ? HX_L.T('You are alone here. Send the link, or start by yourself.') : all ? HX_L.T('Everyone is ready.') : HX_L.T('START lights up when everyone is ready.')), all && r.players.length > 1 ? 'good' : '');
      else scr.say(lead + (iAmReady() ? HX_L.T('Waiting for the host to start.') : HX_L.T('Press READY when you are set.')), '');
      if (host && wasOff && !start.disabled) refocus(scr);
    }
    scr.esc = function () { N.coop.leave(); closeAll(); };
    scr.first = function () { var r = N.coop.state().room; return r && r.host === r.you ? (start.disabled ? copy : start) : ready; };
    scr.coop = function (type, data) {
      if (type === 'players') render();
      else if (type === 'error') { render(); scr.say(coopSentence(data.code), 'bad'); }
    };
    render();
    return push(scr);
  }

  // After a co-op run: the team's result, and what next. The last one is kept for CO-OP ROOM on the end screen.
  var lastCoop = null;
  function openCoopResult(m) {
    var scr = card('coop-result', HX_L.T('Co-op run'));
    scr.again = function () { return openCoopResult(m); };
    scr.stat(num(m.score), HX_L.T('Team score'));
    scr.stat(String(m.wave | 0), HX_L.T('Wave'));
    var extra = '';          // a sentence about REMATCH that stays until the next press
    var rematch = button(HX_L.T('REMATCH'), 'go', function () {
      var sent = N.coop.rematch();
      rematch.disabled = !!sent;
      extra = sent === true ? '' : sent === 'later' ? HX_L.T('The connection is down. REMATCH goes out as soon as it is back.') : HX_L.T('No connection to the co-op relay. Wait for it to come back, then press REMATCH again.');
      render();
    });
    var leave = button(HX_L.T('LEAVE'), '', function () { N.coop.leave(); N.game('CoopEnd', ''); closeAll(); });
    add(scr.foot, rematch, leave);
    function render() {
      var s = N.coop.state(), r = s.room;
      if (!r) { rematch.hidden = true; leave.hidden = true; scr.say('', '', HX_L.T('You are no longer in the match.')); return; }
      var host = r.host === r.you, names = r.players.map(function (p) { return p.here ? p.name : HX_L.F('{0} (away)', p.name); }).join(', ');
      // A match the relay stopped did not end at the post: say so, or it reads as an ordinary loss.
      var stop = s.stop, why = !stop ? '' : stop.why === 'desync'
        ? (stop.tick ? HX_L.F('The games went out of step at tick {0}, so the match was stopped.', stop.tick) : HX_L.T('The games went out of step, so the match was stopped.')) + ' '
        : stop.why === 'time' ? HX_L.T('The match reached its three-hour limit.') + ' ' : stop.why === 'log' ? HX_L.T('The match ran out of room for orders.') + ' ' : '';
      rematch.hidden = !host;
      scr.say(host ? HX_L.T('Go again?') : HX_L.T('Waiting for the host'), host ? '' : 'warn', extra || why + (host ? HX_L.F('REMATCH takes everyone still here back to the lobby. Team: {0}.', names) : HX_L.F('The host can call a rematch. Team: {0}.', names)));
    }
    scr.first = function () { return rematch.hidden ? leave : rematch; };
    scr.coop = function (type, data) {
      if (type === 'players' || type === 'link' || type === 'desync' || type === 'end') render();
      else if (type === 'error') { rematch.disabled = false; extra = coopSentence(data.code); render(); }
    };
    render();
    return push(scr, false, true);
  }

  // A short message with one button: 'lost' (the seat in a match could not be got back) or 'taken' (another tab took it).
  function openNote(kind) {
    var title = kind === 'lost' ? HX_L.T('MATCH LOST') : HX_L.T('MATCH MOVED');
    var text = kind === 'lost' ? HX_L.T('The connection to the match could not be brought back within a minute. The match goes on without you.')
      : HX_L.T('This match was opened in another tab or window, which took your seat. Carry on there.');
    var scr = frame('note', title);
    scr.again = function () { return openNote(kind); };
    scr.el.classList.add('narrow');
    scr.body.appendChild(el('p', 'hx-lead', text));
    scr.foot.hidden = true;
    return push(scr);
  }

  N.coop.on(function (type, data) {
    var scr = top();
    if (type === 'link') renderStrip();
    if (type === 'room') { openLobby(); return; }
    if (type === 'start') { closeAll(); return; }
    if (type === 'dropped') { if (scr && scr.name === 'lobby') { openCoop(data.code || '', true); } return; }
    if (type === 'lost') { openNote('lost'); return; }
    if (type === 'taken') { openNote('taken'); return; }
    if (type === 'error' && N.coop.state().phase === 'match' && !(scr && scr.coop)) {
      notice('coop-error', data.code === 'limit' ? HX_L.T('Paused too often') + '\n' + HX_L.T('wait a moment') : data.code === 'state' ? HX_L.T('Not possible now') : '', true, 5000);
      return;
    }
    for (var i = 0; i < stack.length; i++) if (stack[i].coop) stack[i].coop(type, data);
  });

  // =====================================================================================
  // The strip over a running game
  // =====================================================================================
  var notices = {};         // key -> { text, warn, until }
  function notice(key, text, warn, ms, wide) {
    if (text) notices[key] = { text: text, warn: warn, until: ms ? Date.now() + ms : 0, wide: wide };
    else delete notices[key];
    if (ms) setTimeout(renderStrip, ms + 50);
    renderStrip();
  }
  function renderStrip() {
    var s = N.coop.state(), text = '', warn = false, wide = false, t = Date.now();
    for (var k in notices) {
      if (notices[k].until && notices[k].until < t) { delete notices[k]; continue; }
      text = notices[k].text; warn = notices[k].warn; wide = !!notices[k].wide;
    }
    if (s.reconnecting) { text = HX_L.T('Reconnecting'); warn = true; wide = false; }
    else if (!text && s.phase === 'match' && !s.over && s.up && s.rtt > 250) text = HX_L.F('{0} ms', s.rtt);
    clear(strip);
    text.split('\n').forEach(function (line) { if (line) strip.appendChild(el('div', '', line)); });
    strip.className = 'hx-strip' + (warn ? ' warn' : '') + (wide ? ' wide' : '');
    strip.hidden = !text;
  }

  // =====================================================================================
  // Another language: every open screen is drawn again from its own opener, in place
  // =====================================================================================
  // A screen waiting on the server (scr.busy) keeps its words until it is next opened. What was typed in a
  // field is carried over; a sentence shown in the foot is not (the next event says it again).
  function relang() {
    renderStrip();
    var n = stack.length;
    for (var i = 0; i < stack.length; i++) {
      var old = stack[i];
      if (old.busy || !old.again) continue;
      var vals = [].map.call(old.el.querySelectorAll('input'), function (x) { return x.value; });
      drop(old);
      old.job = null;                                  // or openRankedResult finds it and hands it back
      var nu = null;
      swap = i;
      try { nu = old.again(); } catch (e) { console.error(e); } finally { swap = -1; }
      if (stack[i] === old) { stack.splice(i, 1); i--; continue; }   // its opener drew nothing this time
      var ins = nu ? nu.el.querySelectorAll('input') : [];
      for (var k = 0; k < ins.length && k < vals.length; k++) {
        if (ins[k].readOnly || !vals[k] || ins[k].value === vals[k]) continue;
        ins[k].value = vals[k];
        try { ins[k].dispatchEvent(new Event('input')); } catch (e) { /* an old browser: the value is there */ }
      }
    }
    if (!stack.length) { if (n) hide(); return; }
    top().el.hidden = false;
    layout();
    focusFirst(top());
  }
  HX_L.on(relang);

  // =====================================================================================
  // What the game calls
  // =====================================================================================
  window.hordeMenu = function (what) {
    if (what === 'ranked') openRanked();
    else if (what === 'board') openBoard(false);
    else if (what === 'coop') openCoop('');
  };
  window.hordeRunEnd = function (json) {
    var m;
    try { m = typeof json === 'string' ? JSON.parse(json) : json; } catch (e) { m = null; }
    if (!m || !N.on) return;
    if (m.mode === 'ranked') openRankedResult(N.ranked.end(m), true, m.again === true);
    else if (m.mode === 'coop') {
      lastCoop = m;
      // Back in the lobby already (a rematch was called while the match ran): that is where the player belongs.
      if (N.coop.state().phase === 'lobby') return;
      N.coop.over(); openCoopResult(m);
    }
  };
  // A wave ended, so a run is going: no menu of ours may sit over it.
  var wave = window.hordeWave;
  window.hordeWave = function (json) { if (top() && N.ranked.active()) closeAll(); if (wave) wave(json); };

  // ---- start ----
  function boot() {
    doc.body.appendChild(root);
    doc.body.appendChild(strip);
    // The game is loaded when it has given the page its instance and the loading card is gone.
    var poll = setInterval(function () {
      var load = doc.getElementById('load');
      if (!window.game || (load && load.style.display !== 'none')) return;
      clearInterval(poll);
      ready();
    }, 250);
  }
  function ready() {
    if (!N.on) return;
    var job = N.ranked.job(), lost = N.ranked.lost();
    if (job && job.resumed) openRankedResult(job, true);
    else if (lost) notice('ranked-lost', lost.ended ? HX_L.T('Your last ranked run did not reach the server: not counted') : HX_L.T('Your ranked run ended with the reload: not counted'), true, 12000, true);
    // An invite link is used once: the code leaves the address, so a later reload does not open CO-OP again.
    var m = /[?&]room=([A-Za-z]{4})(?:&|$)/.exec(location.search);
    if (m && window.history && history.replaceState) {
      try { history.replaceState(history.state, '', location.pathname + location.search.replace(/([?&])room=[^&]*(&|$)/, function (x, a, b) { return b ? a : ''; }) + location.hash); } catch (e) { /* kept in the address */ }
    }
    if (N.coop.restore()) return;
    if (m && !stack.length) openCoop(m[1]);
  }
  if (doc.body) boot(); else doc.addEventListener('DOMContentLoaded', boot);

  window.HordeOverlay = { close: closeAll, open: function () { return stack.map(function (s) { return s.name; }); } };
})();
