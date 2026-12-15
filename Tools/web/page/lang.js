// lang.js - INVASION: the page's words in the player's language. Load before net.js and overlay.js.
//
//   HX_L.T('LEADERBOARD')                         a fixed string (English is the key)
//   HX_L.F('{0} min ago', n)                      a format string
//   HX_L.P(n, '{0} player', '{0} players')        a count: the table holds the forms the language needs
//   <span data-t="Loading.">Loading.</span>       static markup: the text is the key, swapped on load and on change
//   HX_L.on(fn)                                   called after the language changes (screens re-render)
//
// The tables are lang-data.js (window.HORDE_LANG_DATA), made by Tools/lang/extract.py from Tools/lang/page/*.json.
// The game and the page agree on one choice: localStorage 'horde.lang' (written when the player picks one in the
// game's SETTINGS), else the browser's languages. The game asks through hordeLangTags() and reports the language
// it settled on through hordeLang(code) (Assets/Plugins/WebGL/Horde.jslib).
(function () {
  'use strict';
  var CODES = ['en', 'ru', 'es', 'pt', 'de', 'fr', 'tr', 'pl', 'zh', 'ja', 'ko'];
  var HTML_LANG = { en: 'en', ru: 'ru', es: 'es', pt: 'pt-BR', de: 'de', fr: 'fr', tr: 'tr', pl: 'pl', zh: 'zh-Hans', ja: 'ja', ko: 'ko' };
  var subs = [];

  function tags() {
    var saved = '';
    try { saved = localStorage.getItem('horde.lang') || ''; } catch (e) { }
    var nav = navigator.languages && navigator.languages.length ? navigator.languages : [navigator.language || ''];
    var q = /[?&]lang=([a-z]{2})/.exec(location.search);
    return [q ? q[1] : '', saved].concat(Array.prototype.slice.call(nav));
  }
  function match(tag) {
    var t = String(tag || '').trim().toLowerCase().split(/[-_]/)[0];
    return CODES.indexOf(t) >= 0 ? t : null;
  }
  function pick() {
    var all = tags();
    for (var i = 0; i < all.length; i++) { var c = match(all[i]); if (c) return c; }
    return 'en';
  }

  var code = pick();
  function table() { var d = window.HORDE_LANG_DATA; return (d && d[code]) || {}; }

  // Which plural form a count takes (same rules as Assets/Scripts/L.cs Form()).
  function form(n) {
    n = Math.abs(n); var d = n % 10, h = n % 100;
    switch (code) {
      case 'ru': return d === 1 && h !== 11 ? 0 : d >= 2 && d <= 4 && (h < 12 || h > 14) ? 1 : 2;
      case 'pl': return n === 1 ? 0 : d >= 2 && d <= 4 && (h < 12 || h > 14) ? 1 : 2;
      case 'fr': case 'pt': return n <= 1 ? 0 : 1;
      case 'zh': case 'ja': case 'ko': case 'tr': return 0;
      default: return n === 1 ? 0 : 1;
    }
  }
  function fill(f, args) {
    return String(f).replace(/\{(\d+)\}/g, function (m, i) { var v = args[+i]; return v === undefined || v === null ? '' : String(v); });
  }
  function T(en) {
    var v = table()[en];
    if (typeof v === 'string' && v) return v;
    if (v && v.length) return v[v.length - 1];
    return en;
  }
  function F(en) { return fill(T(en), Array.prototype.slice.call(arguments, 1)); }
  function P(n, one, other) {
    var v = table()[one + '|' + other], f;
    if (typeof v === 'string' && v) f = v;
    else if (v && v.length) f = v[Math.min(form(n), v.length - 1)];
    else f = n === 1 ? one : other;
    return fill(f, [n].concat(Array.prototype.slice.call(arguments, 3)));
  }
  // Static markup: an element with data-t keeps its English in the attribute; data-t-attr="placeholder" swaps an attribute.
  function apply(root) {
    var list = (root || document).querySelectorAll('[data-t]');
    for (var i = 0; i < list.length; i++) {
      var e = list[i], key = e.getAttribute('data-t'), attr = e.getAttribute('data-t-attr');
      if (attr) e.setAttribute(attr, T(key)); else e.textContent = T(key);
    }
  }
  function set(c) {
    c = match(c) || 'en';
    document.documentElement.lang = HTML_LANG[c];
    document.documentElement.classList.toggle('cjk', c === 'zh' || c === 'ja' || c === 'ko');
    if (c === code && set.done) return;
    set.done = true;
    code = c;
    apply();
    for (var i = 0; i < subs.length; i++) { try { subs[i](code); } catch (e) { console.error(e); } }
  }
  // A whole number with the language's thousands mark.
  function num(n) {
    var loc = { en: 'en-US', ru: 'ru-RU', es: 'es-ES', pt: 'pt-BR', de: 'de-DE', fr: 'fr-FR', tr: 'tr-TR', pl: 'pl-PL', zh: 'zh-CN', ja: 'ja-JP', ko: 'ko-KR' }[code];
    try { return Number(n || 0).toLocaleString(loc); } catch (e) { return String(n || 0); }
  }

  window.HX_L = {
    T: T, F: F, P: P, num: num, apply: apply,
    get code() { return code; },
    on: function (fn) { subs.push(fn); }
  };
  window.hordeLangTags = function () { return tags().join(','); };
  window.hordeLang = function (c) { set(c); };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', function () { set(code); });
  else set(code);
})();
