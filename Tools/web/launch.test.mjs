// Run with node --test Tools/web/launch.test.mjs. Exercise the page before Unity is ready.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';

const html = readFileSync(new URL('./page/index.html', import.meta.url), 'utf8');
const script = html.match(/<script>([\s\S]*?)<\/script>/)[1];

function launch({ loader = true, portrait = false, webgl = true } = {}) {
  const nodes = {}, events = {}, messages = [];
  const listen = (key, fn) => { events[key] = fn; };
  const orientation = { matches: portrait, addEventListener: listen };
  const document = {
    addEventListener: listen, documentElement: {}, hidden: false,
    querySelector: id => nodes[id] ??= {
      hidden: id === '#retry', style: {}, focus() {}, removeAttribute() {}
    },
    createElement: () => ({ getContext: () => webgl ? { getExtension: () => null } : null })
  };
  const page = {
    document, addEventListener: listen, matchMedia: () => orientation,
    location: {search: '', reload() { page.reloaded = true; }},
    HX_L: {T: text => text}, console: {error() {}}
  };
  page.window = page;
  if (loader) page.createUnityInstance = async (_, options, progress) => {
    page.download = progress;
    return { SendMessage: (...args) => messages.push(args) };
  };
  runInNewContext(script, page);
  return { page, nodes, orientation, events, messages };
}

test('a late download callback cannot roll back shader preparation', () => {
  const {page, nodes} = launch();
  page.download(1);
  page.hordeProgress(0.5);
  page.download(0.99);
  assert.equal(nodes['#progress'].textContent, '85%');
  assert.match(nodes['#note'].textContent, /graphics/);
});

test('a missing loader offers reload, unsupported WebGL explains the requirement', () => {
  const {page, nodes} = launch({loader: false});
  assert.equal(nodes['#retry'].hidden, false);
  nodes['#retry'].onclick();
  assert.equal(page.reloaded, true);
  assert.match(launch({webgl: false}).nodes['#note'].textContent, /WebGL 2/);
});

test('portrait at startup and backgrounding tell Unity to pause', async () => {
  const {page, orientation, events, messages} = launch({portrait: true});
  await new Promise(resolve => setImmediate(resolve));
  assert.deepEqual(messages.at(-1), ['Game', 'Away', '1']);
  orientation.matches = false;
  events.change();
  assert.deepEqual(messages.at(-1), ['Game', 'Away', '0']);
  page.document.hidden = true;
  events.visibilitychange();
  assert.deepEqual(messages.at(-1), ['Game', 'Away', '1']);
});

test('fullscreen is optional and a denied request leaves the game usable', async () => {
  const {page} = launch();
  await page.hordeFull();
  page.document.documentElement.requestFullscreen = async () => { throw Error('unavailable'); };
  await page.hordeFull();
  page.hordeReady();
  assert.equal(page.document.querySelector('#load').style.display, 'none');
});

test('the title receives taps immediately, even if the reveal is cancelled', () => {
  const {page, nodes, orientation} = launch();
  page.matchMedia = query => query.includes('no-preference') ? {matches: true} : orientation;
  const fade = {};
  nodes['#load'].animate = () => fade;
  page.hordeReady();
  assert.equal(nodes['#progress'].textContent, '100%');
  assert.equal(nodes['#load'].style.pointerEvents, 'none');
  fade.oncancel();
  assert.equal(nodes['#load'].style.display, 'none');
});

test('reduced motion skips the reveal', () => {
  const {page, nodes} = launch();
  nodes['#load'].animate = () => assert.fail('unexpected animation');
  page.hordeReady();
  assert.equal(nodes['#load'].style.display, 'none');
});
