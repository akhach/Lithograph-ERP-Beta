import assert from 'node:assert/strict';
import { appendFileSync, cpSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { directDirectory, manifestName, readJson, serviceNotice, verifyRelease, writeInventory } from './release-inventory.mjs';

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

test('packaged finance includes opening and settlements without report pilots or developer routes', () => {
  const bundle = readFileSync(join(original, web, reference), 'utf8');
  for (const marker of ['localFinancialOpening', 'localConfirmationAllowed', 'business-initialization', '/api/finance/opening',
    'Independent supplier debts', 'Find an opening loan', '/api/finance/salary-periods', '/balance-checks']) {
    assert.ok(bundle.includes(marker), `Missing ${marker}`);
  }
  assert.doesNotMatch(bundle, /\/api\/reports\/|reports\/pilot-designer|dev\/components|@vite\/client/);
});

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
  ['app/Microsoft.Extensions.Hosting.WindowsServices.dll', 'service lifetime'],
  ['app/System.ServiceProcess.ServiceController.dll', 'service controller'],
  ['app/runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll', 'Windows service implementation'],
  [serviceNotice, 'service third-party notice'],
  ['notices/managed.txt', 'managed notices'],
]) {
  test(`rejects missing ${name} even with rebuilt inventory`, () => copyCase(root => {
    const file = join(root, path);
    rmSync(file);
    if (name === 'native image library') rmSync(join(root, 'app/runtimes/win-x64'), { recursive: true });
    if (name === 'Windows service implementation') rmSync(join(root, 'app/runtimes/win'), { recursive: true });
    // An empty asset directory is already invalid; omit it to test the index reference itself.
    if (name === 'referenced frontend script') {
      writeFileSync(join(root, web, 'assets', 'unreferenced.css'), 'body {}');
    }
    reseal(root);
    assert.throws(() => verify(root), /Missing or empty required file/);
  }));
}

for (const path of ['app/Microsoft.Extensions.Hosting.WindowsServices.dll', 'app/System.ServiceProcess.ServiceController.dll',
  'app/runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll', serviceNotice, 'notices/managed.txt']) {
  test(`rejects resealed corruption of ${path}`, () => copyCase(root => {
    const file = join(root, path);
    const data = readFileSync(file);
    data[0] ^= 1;
    writeFileSync(file, data);
    reseal(root);
    assert.throws(() => verify(root), /Incorrect service payload|Incorrect managed license/);
  }));
}

const host = 'Microsoft.Extensions.Hosting.WindowsServices/10.0.16';
const controller = 'System.ServiceProcess.ServiceController/10.0.16';
for (const [name, change] of [
  ['removed service package', (deps, target, root) => {
    delete target[host];
    delete deps.libraries[host];
    rmSync(join(root, 'app/Microsoft.Extensions.Hosting.WindowsServices.dll'));
  }],
  ['removed Windows implementation', (_, target, root) => {
    delete target[controller].runtimeTargets;
    rmSync(join(root, 'app/runtimes/win'), { recursive: true });
  }],
  ['wrong runtime identity', (_, target) => { Object.values(target[controller].runtimeTargets)[0].rid = 'win-x64'; }],
  ['wrong runtime asset type', (_, target) => { Object.values(target[controller].runtimeTargets)[0].assetType = 'native'; }],
  ['wrong service version', (_, target) => { target[host].dependencies['System.ServiceProcess.ServiceController'] = '10.0.15'; }],
  ['wrong service lock hash', deps => { deps.libraries[host].sha512 = 'sha512-incorrect'; }],
  ['unsafe cache path', deps => { deps.libraries[controller].path = '../other'; }],
  ['unknown Microsoft dependency', (deps, target, root) => {
    const id = 'Microsoft.Unapproved/10.0.16';
    deps.libraries[id] = { type: 'package', path: id.toLowerCase() };
    target[id] = { runtime: { 'lib/net10.0/Microsoft.Unapproved.dll': {} } };
    writeFileSync(join(root, 'app/Microsoft.Unapproved.dll'), 'synthetic');
  }],
  ['extra managed implementation', (_, target, root) => {
    target[controller].runtime['lib/net10.0/System.Unapproved.dll'] = {};
    writeFileSync(join(root, 'app/System.Unapproved.dll'), 'synthetic');
  }],
]) {
  test(`rejects resealed dependency metadata: ${name}`, () => copyCase(root => {
    const file = join(root, 'app/Lithograph.Api.deps.json');
    const deps = readJson(file);
    change(deps, deps.targets[deps.runtimeTarget.name], root);
    writeFileSync(file, JSON.stringify(deps));
    reseal(root);
    assert.throws(() => verify(root), /dependency/);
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
