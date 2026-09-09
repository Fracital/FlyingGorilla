const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');
const assert = require('node:assert/strict');

function replaceOnce(text, pattern, replacement) {
  assert.equal([...text.matchAll(new RegExp(pattern.source, 'g'))].length, 1, 'Expected one match: ' + pattern);
  return text.replace(pattern, () => replacement);
}

function prepare(root) {
  root = path.resolve(root);
  const template = path.resolve(__dirname, '../../Assets/WebGLTemplates/FlyingGorillaPWA');
  const original = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  const source = fs.readFileSync(path.join(template, 'index.html'), 'utf8');
  let html = original;
  for (const name of ['GATE', 'BOOT']) {
    const pattern = new RegExp('// FG_CACHE_' + name + '_BEGIN[\\s\\S]*?// FG_CACHE_' + name + '_END');
    const block = source.match(pattern);
    assert.ok(block, 'Missing template block ' + name);
    if (html.includes('// FG_CACHE_' + name + '_BEGIN')) {
      html = replaceOnce(html, pattern, block[0]);
    } else {
      const old = name === 'GATE'
        ? /window\.addEventListener\("load", function \(\) \{\s*if \("serviceWorker" in navigator\) \{\s*navigator\.serviceWorker\.register\("ServiceWorker\.js"\);\s*\}\s*\}\);/
        : /document\.body\.appendChild\(script\);/;
      html = replaceOnce(html, old, block[0]);
    }
  }
  const moves = [];
  const assets = {};
  for (const [key, suffix] of [['loaderUrl', 'loader.js'], ['dataUrl', 'data'], ['frameworkUrl', 'framework.js'], ['codeUrl', 'wasm']]) {
    const pattern = new RegExp('(' + key + '\\s*[:=]\\s*buildUrl\\s*\\+\\s*)"/([^"/]+)"');
    const match = html.match(pattern);
    assert.ok(match, 'Missing asset reference ' + key);
    const filename = match[2];
    assert.match(filename, /^[A-Za-z0-9_.-]+$/);
    const extension = new RegExp('\\.' + suffix.replaceAll('.', '\\.') + '(\\.(?:br|gz))?$');
    assert.match(filename, extension);
    const input = path.join(root, 'Build', filename);
    const info = fs.lstatSync(input);
    assert.ok(info.isFile() && info.nlink === 1, 'Asset must be a regular non-hardlinked file');
    const bytes = fs.readFileSync(input);
    const digest = crypto.createHash('sha256').update(bytes).digest('hex');
    const base = filename.replace(extension, '').replace(/\.[a-f0-9]{64}$/, '');
    const output = base + '.' + digest + filename.match(extension)[0];
    if (key === 'loaderUrl') new vm.Script(bytes.toString('utf8'));
    html = replaceOnce(html, pattern, match[1] + '"/' + output + '"');
    moves.push([input, path.join(root, 'Build', output)]);
    assets[key] = { file: 'Build/' + output, sha256: digest };
  }
  for (const key of ['companyName', 'productName', 'productVersion']) {
    const pattern = new RegExp(key + ':\\s*"[^"]*"');
    assert.equal(html.match(pattern)?.[0], original.match(pattern)?.[0]);
  }
  for (const match of html.matchAll(/<script(?:\s[^>]*)?>([\s\S]*?)<\/script>/g)) new vm.Script(match[1]);
  for (const [input, output] of moves) {
    if (input !== output) {
      assert.ok(!fs.existsSync(output), 'Refusing to overwrite existing asset');
      fs.renameSync(input, output);
    }
  }
  fs.copyFileSync(path.join(template, 'ServiceWorker.js'), path.join(root, 'ServiceWorker.js'));
  fs.writeFileSync(path.join(root, 'index.html'), html);
  return assets;
}

module.exports = { prepare };
if (require.main === module) {
  assert.equal(process.argv.length, 3, 'Usage: node prepare_build.cjs BUILD_ROOT');
  console.log(JSON.stringify(prepare(process.argv[2]), null, 2));
}
