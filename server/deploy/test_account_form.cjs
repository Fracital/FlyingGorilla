const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const root = path.resolve(__dirname, '../..');
const bridge = fs.readFileSync(path.join(root, 'Assets/Plugins/WebGL/FgAccountForm.jslib'), 'utf8');
const css = fs.readFileSync(path.join(root, 'Assets/WebGLTemplates/FlyingGorillaPWA/TemplateData/style.css'), 'utf8');
const layout = bridge.split('// FG_ACCOUNT_LAYOUT_BEGIN')[1].split('// FG_ACCOUNT_LAYOUT_END')[0];

function layoutHarness(width, height, phoneLayout = true) {
  const values = {};
  const overlay = { style: { setProperty: (name, value) => values[name] = value } };
  const window = {
    innerWidth: width,
    innerHeight: height,
    visualViewport: { width, height }
  };
  vm.runInNewContext(layout, { window, overlay, phoneLayout, Math });
  return values;
}

test('wide Android layout viewport stays in CSS viewport coordinates', () => {
  const values = layoutHarness(980, 1800);
  assert.equal(values['--fg-account-viewport-width'], '980px');
  assert.equal(values['--fg-account-viewport-height'], '1800px');
  assert.equal(values['--fg-account-scale'], '1.800');
  assert.doesNotMatch(layout, /window\.screen|Math\.min\(viewportWidth,\s*screenWidth\)/);
});

test('normal mobile viewport uses unscaled accessible controls', () => {
  const values = layoutHarness(390, 844);
  assert.equal(values['--fg-account-scale'], '1.000');
});

test('phone CSS remains centered with two-column management and styled passkeys', () => {
  assert.match(css, /\.fg-account-phone\s*\{[^}]*place-items:\s*center/s);
  assert.doesNotMatch(css, /\.fg-account-phone\s*\{[^}]*align-items:\s*flex-start/s);
  assert.match(css, /\.fg-account-phone \.fg-account-management\s*\{[^}]*grid-template-columns:\s*minmax\(0,\s*1fr\)\s+minmax\(0,\s*1fr\)/s);
  assert.match(css, /\.fg-account-passkey\s*\{/);
  assert.match(css, /\.fg-account-passkey-controls\s*\{/);
});

test('passkey login does not validate or submit a username', () => {
  const handler = bridge.match(/passkeyLogin\.addEventListener\("click",\s*function \(\) \{([^}]*)\}\);/s);
  assert.ok(handler);
  assert.match(handler[1], /sendIntent\(14\)/);
  assert.doesNotMatch(handler[1], /username|Enter your username/);
});