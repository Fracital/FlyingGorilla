const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { MessageChannel } = require('node:worker_threads');

const template = path.resolve(__dirname, '../../Assets/WebGLTemplates/FlyingGorillaPWA');
const html = fs.readFileSync(path.join(template, 'index.html'), 'utf8');
const worker = fs.readFileSync(path.join(template, 'ServiceWorker.js'), 'utf8');
const version = 'fg-cache-retirement-20260908-1';
const scriptURL = 'http://localhost/fg/ServiceWorker.js?v=' + version;
const section = name => html.split('// FG_CACHE_' + name + '_BEGIN')[1].split('// FG_CACHE_' + name + '_END')[0];

test('worker retires only the verified game prefix, then claims; no fetch interception', async () => {
  const handlers = {}, deleted = [], order = [];
  vm.runInNewContext(worker, {
    self: {
      addEventListener: (type, handler) => handlers[type] = handler,
      skipWaiting: async () => order.push('skip'),
      clients: { claim: async () => order.push('claim') }
    },
    caches: {
      keys: async () => ['Pinbit-FlyingGorilla-3.10.0', 'Pinbit-FlyingGorilla-3.9.0', 'other-game', 'Pinbit-FlyingGorillaOther-1', 'UnityCache'],
      delete: async name => { deleted.push(name); order.push('delete'); return true; }
    }
  });
  let pending;
  handlers.install({ waitUntil: promise => pending = promise });
  await pending;
  handlers.activate({ waitUntil: promise => pending = promise });
  await pending;
  assert.deepEqual(deleted, ['Pinbit-FlyingGorilla-3.10.0', 'Pinbit-FlyingGorilla-3.9.0']);
  assert.deepEqual(order, ['skip', 'delete', 'delete', 'claim']);
  assert.equal(handlers.fetch, undefined);
  assert.doesNotMatch(worker, /indexedDB|localStorage|sessionStorage|caches\.(open|match)|respondWith/);
  let response;
  handlers.message({ data: { type: 'FG_RETIREMENT_VERSION' }, ports: [{ postMessage: value => response = value }] });
  assert.equal(response.version, version);
});

function harness(options = {}) {
  const events = new Map(), appended = [], banners = [], registrations = [];
  const controller = {
    state: options.state || 'activated',
    scriptURL: options.scriptURL || scriptURL,
    postMessage(data, ports) {
      if (options.silent) return;
      ports[0].postMessage({ type: data.type, version: options.version || version });
    }
  };
  const serviceWorker = {
    controller: options.noController ? null : controller,
    addEventListener: (name, handler) => events.set(name, handler),
    removeEventListener: name => events.delete(name),
    register: async (url, settings) => {
      registrations.push({ url, settings });
      if (options.error) throw new Error('registration denied');
      if (options.hang) return new Promise(() => {});
      return {};
    }
  };
  const context = {
    navigator: options.unsupported ? {} : { serviceWorker },
    document: { baseURI: 'http://localhost/fg/index.html', body: { appendChild: script => appended.push(script) } },
    URL, MessageChannel, setTimeout, clearTimeout, setInterval, clearInterval,
    console: { error() {} }, script: {}, loadingBar: { style: {} },
    unityShowBanner: (...args) => banners.push(args)
  };
  vm.createContext(context);
  vm.runInContext(section('GATE'), context);
  return { context, events, appended, banners, registrations, serviceWorker, controller };
}

test('unsupported service workers allow boot', async () => {
  const state = harness({ unsupported: true });
  await vm.runInContext(section('BOOT'), state.context);
  assert.equal(state.appended.length, 1);
  assert.equal(state.registrations.length, 0);
});

test('boot waits for controller takeover and matching version, with same scope and bypass', async () => {
  const state = harness({ noController: true });
  const boot = vm.runInContext(section('BOOT'), state.context);
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(state.appended.length, 0);
  state.serviceWorker.controller = state.controller;
  state.events.get('controllerchange')();
  await boot;
  assert.equal(state.appended.length, 1);
  assert.equal(state.registrations[0].url, scriptURL);
  assert.equal(state.registrations[0].settings.scope, 'http://localhost/fg/');
  assert.equal(state.registrations[0].settings.updateViaCache, 'none');
  assert.equal(state.events.size, 0);
});

for (const options of [
  { version: 'stale' }, { silent: true }, { noController: true },
  { state: 'activating' }, { scriptURL: 'http://localhost/fg/ServiceWorker.js' },
  { hang: true }, { error: true }
]) {
  test('failure prevents Unity boot: ' + JSON.stringify(options), async () => {
    const state = harness(options);
    const ensure = state.context.ensureGameCacheRetired;
    state.context.ensureGameCacheRetired = () => ensure(40);
    await vm.runInContext(section('BOOT'), state.context);
    assert.equal(state.appended.length, 0);
    assert.equal(state.banners.length, 1);
    assert.match(state.banners[0][0], /reload this page once/);
    assert.equal(state.banners[0][1], 'error');
    assert.equal(state.context.loadingBar.style.display, 'none');
    assert.equal(state.events.size, 0);
    assert.doesNotMatch(section('GATE') + section('BOOT'), /location\.reload|location\s*=/);
  });
}

test('late registration after deadline cannot boot', async () => {
  const state = harness();
  let complete;
  state.serviceWorker.register = () => new Promise(resolve => complete = resolve);
  const ensure = state.context.ensureGameCacheRetired;
  state.context.ensureGameCacheRetired = () => ensure(20);
  await vm.runInContext(section('BOOT'), state.context);
  complete({});
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(state.appended.length, 0);
  assert.equal(state.banners.length, 1);
});
