import assert from 'node:assert/strict';
import { appendFileSync, cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { directDirectory, manifestName, readJson, verifyRelease, writeInventory } from './release-inventory.mjs';

const scratch = directDirectory(process.env.DELTA_SCRATCH_DIR);
const original = directDirectory(process.env.LITHOGRAPH_TEST_RELEASE);
const version = process.env.LITHOGRAPH_TEST_VERSION;
const source = process.env.LITHOGRAPH_TEST_SOURCE;
const digest = process.env.LITHOGRAPH_TEST_MANIFEST;
assert.match(digest, /^[a-f0-9]{64}$/);
const verify = (root, expected = version, sha = source) => verifyRelease(root, expected, sha);
const report = verifyRelease(original, version, source, digest);
const web = 'app/wwwroot';
const reference = /src="\/(assets\/[^"]+\.js)"/.exec(readFileSync(join(original, web, 'index.html'), 'utf8'))[1];

function copyCase(run) {
  const parent = mkdtempSync(join(scratch, 'release-check-'));
  try {
    const copy = join(parent, 'different-release-name');
    cpSync(original, copy, { recursive: true, errorOnExist: true, force: false });
    run(copy, parent);
  } finally {
    rmSync(parent, { recursive: true, force: true });
  }
}

function reseal(root) {
  const { locks } = readJson(join(root, manifestName));
  rmSync(join(root, manifestName));
  rmSync(join(root, 'SHA256SUMS'));
  writeInventory(root, version, source, locks);
}

test('relocated copy verifies from an unrelated working directory with trusted identity and manifest digest', () => {
  copyCase(root => assert.deepEqual(verifyRelease(root, version, source, digest), report));
});

for (const [path, name] of [
  [`${web}/index.html`, 'production index'],
  [`${web}/${reference}`, 'referenced frontend script'],
  ['app/Lithograph.Infrastructure.dll', 'backend module'],
  ['app/Lithograph.Api.deps.json', 'dependency metadata'],
  ['app/Lithograph.Api.runtimeconfig.json', 'runtime configuration'],
  ['app/Microsoft.EntityFrameworkCore.Relational.dll', 'managed transitive dependency'],
  ['app/runtimes/win-x64/native/libSkiaSharp.dll', 'native image library'],
]) {
  test(`rejects missing ${name} even with rebuilt inventory`, () => copyCase(root => {
    const file = join(root, path);
    rmSync(file);
    if (name === 'native image library') rmSync(join(root, 'app/runtimes/win-x64'), { recursive: true });
    // An empty asset directory is already invalid; omit it to test the index reference itself.
    if (name === 'referenced frontend script') {
      writeFileSync(join(root, web, 'assets', 'unreferenced.css'), 'body {}');
    }
    reseal(root);
    assert.throws(() => verify(root), /Missing or empty required file/);
  }));
}

test('rejects a same-size modified assembly', () => copyCase(root => {
  const path = join(root, 'app/Lithograph.Api.dll');
  const data = readFileSync(path);
  data[data.length - 1] ^= 1;
  writeFileSync(path, data);
  assert.throws(() => verify(root), /modified file/);
}));

for (const path of ['app/private.dump', 'app/appsettings.Development.json', 'app/appsettings.Rehearsal.json', 'app/wwwroot/assets/debug.js.map']) {
  test(`rejects prohibited ${path} even with rebuilt inventory`, () => copyCase(root => {
    writeFileSync(join(root, path), 'synthetic content');
    reseal(root);
    assert.throws(() => verify(root), /Prohibited or unexpected/);
  }));
}

test('rejects a structurally allowed extra file outside the inventory', () => copyCase(root => {
  writeFileSync(join(root, web, 'assets', 'extra.css'), 'body {}');
  assert.throws(() => verify(root), /outside inventory/);
}));

test('rejects malformed JSON and independently rejects an inconsistent SHA256SUMS', () => {
  copyCase(root => {
    writeFileSync(join(root, manifestName), '{');
    assert.throws(() => verify(root), /valid JSON/);
  });
  copyCase(root => {
    appendFileSync(join(root, 'SHA256SUMS'), '\n');
    assert.throws(() => verify(root), /SHA256SUMS/);
  });
});

test('rejects wrong version, source, or trusted inventory digest', () => {
  assert.throws(() => verify(original, '0.0.0-invalid'), /identity/);
  assert.throws(() => verify(original, version, '0'.repeat(40)), /identity/);
  assert.throws(() => verifyRelease(original, version, source, '0'.repeat(64)), /digest/);
});

for (const path of ['../outside.dll', 'app\\alternate.dll', 'APP/LITHOGRAPH.API.DLL']) {
  test(`rejects unsafe or duplicate inventory path ${path}`, () => copyCase(root => {
    const manifest = readJson(join(root, manifestName));
    manifest.files.push({ path, bytes: 1, sha256: '0'.repeat(64) });
    writeFileSync(join(root, manifestName), JSON.stringify(manifest));
    assert.throws(() => verify(root), /Invalid or duplicate inventory entry/);
  }));
}

test('rejects a redirected directory before inspecting its content', () => copyCase((root, parent) => {
  const link = join(root, web, 'assets');
  rmSync(link, { recursive: true });
  const outside = join(parent, 'outside');
  mkdirSync(outside);
  symlinkSync(outside, link, process.platform === 'win32' ? 'junction' : 'dir');
  assert.throws(() => verify(root), /Redirected/);
}));

test('rejects incomplete staging with no inventory', () => copyCase(root => {
  rmSync(join(root, manifestName));
  rmSync(join(root, 'SHA256SUMS'));
  assert.throws(() => verify(root), /Incomplete release/);
}));
