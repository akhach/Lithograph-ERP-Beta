import { createHash } from 'node:crypto';
import { lstatSync, readdirSync, readFileSync, realpathSync, writeFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';

export const product = 'Lithograph ERP Beta';
export const versionPattern = /^[0-9]+\.[0-9]+\.[0-9]+(?:-[a-z0-9]+(?:[.-][a-z0-9]+)*)?$/;
export const shaPattern = /^[0-9a-f]{40}$/;
const digestPattern = /^[0-9a-f]{64}$/;
export const manifestName = 'release-manifest.json';
const sumsName = 'SHA256SUMS';
const indexName = 'app/wwwroot/index.html';
const frameworkTarget = '.NETCoreApp,Version=v10.0';
const depName = 'Lithograph.Api.deps.json';
const configName = 'Lithograph.Api.runtimeconfig.json';
const native = ['win-x64', 'win-arm64', 'win-x86'].map(rid => `runtimes/${rid}/native/libSkiaSharp.dll`);
const entry = ['Lithograph.Api.dll', 'Lithograph.Application.dll', 'Lithograph.Infrastructure.dll', 'Lithograph.Domain.dll', 'SkiaSharp.dll'];
export const lockfiles = ['frontend/package-lock.json', ...['Api', 'Application', 'Domain', 'Infrastructure']
  .map(name => `backend/src/Lithograph.${name}/packages.lock.json`)];
const scope = { framework: 'net10.0', strategy: 'framework-dependent', platform: 'Windows (RID-neutral publish)', frontendMode: 'production' };

export function requireThat(condition, message) {
  if (!condition) throw new Error(message);
}

export function safePath(path) {
  return typeof path === 'string' && path.split('/').every(part =>
    /^[a-z0-9_-][a-z0-9_.-]*$/i.test(part) && !part.endsWith('.')
    && !/^(?:con|prn|aux|nul|com[0-9]|lpt[0-9])(?:\.|$)/i.test(part));
}

export function directDirectory(path) {
  const full = resolve(path);
  requireThat(lstatSync(full).isDirectory() && samePath(realpathSync.native(full), full), 'Expected a direct directory, not an alias or link.');
  return full;
}

function samePath(left, right) {
  return process.platform === 'win32' ? left.toLowerCase() === right.toLowerCase() : left === right;
}

export function listFiles(root) {
  const files = new Map();
  const seen = new Set();
  function visit(directory, prefix) {
    const names = readdirSync(directory).sort();
    requireThat(names.length > 0, 'Unexpected empty release directory.');
    for (const name of names) {
      const path = prefix + name;
      requireThat(safePath(path) && !seen.has(path.toLowerCase()), 'Unsafe or duplicate package path.');
      seen.add(path.toLowerCase());
      const absolute = join(directory, name);
      const stat = lstatSync(absolute);
      requireThat((stat.isDirectory() || stat.isFile()) && samePath(realpathSync.native(absolute), absolute),
        'Redirected or unsupported package content.');
      if (stat.isDirectory()) visit(absolute, `${path}/`);
      else {
        requireThat(stat.nlink === 1, 'Hard-linked package content is not independent.');
        files.set(path, stat.size);
      }
    }
  }
  visit(directDirectory(root), '');
  return files;
}

export const hash = file => createHash('sha256').update(readFileSync(file)).digest('hex');
export const readJson = path => {
  try { return JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, '')); }
  catch { throw new Error(`Cannot read valid JSON: ${basename(path)}`); }
};

export function sdkPayload(deps) {
  const libraries = deps?.targets?.[frameworkTarget];
  requireThat(deps?.runtimeTarget?.name === frameworkTarget && libraries && Object.keys(deps.targets).length === 1,
    'Expected RID-neutral .NET 10 SDK dependency metadata.');
  const required = new Set([depName, configName, 'appsettings.json', 'Lithograph.Api.staticwebassets.endpoints.json']);
  const ignored = new Set(['appsettings.Development.json', 'appsettings.Rehearsal.json', 'web.config']);
  for (const metadata of Object.values(libraries)) {
    for (const path of Object.keys(metadata.runtime ?? {})) {
      requireThat(safePath(path) && /\.dll$/i.test(path), 'Unsupported managed dependency entry.');
      required.add(path.split('/').at(-1));
    }
    for (const path of Object.keys(metadata.resources ?? {})) {
      requireThat(safePath(path) && /^[^/]+\/[^/]+\.resources\.dll$/i.test(path), 'Unsupported resource dependency entry.');
      required.add(path);
    }
    for (const [path, target] of Object.entries(metadata.runtimeTargets ?? {})) {
      requireThat(safePath(path) && path.startsWith(`runtimes/${target.rid}/`) && /\.(?:dll|dylib|so|pdb)$/i.test(path),
        'Unsupported runtime-specific dependency entry.');
      (path.endsWith('.pdb') ? ignored : required).add(path);
    }
    requireThat(!metadata.native || Object.keys(metadata.native).length === 0, 'Unexpected RID-specific native table.');
  }
  requireThat([...entry, ...native].every(path => required.has(path)), 'Application or SkiaSharp dependencies missing from SDK metadata.');
  for (const path of required) {
    requireThat(!/(?:Tests|testhost|xunit|TestPlatform|EntityFrameworkCore\.Design)\./i.test(path), 'Test or design-time executable dependency.');
  }
  return { required, ignored };
}

function validateDefaults(defaults) {
  const keys = (object, allowed) => object && typeof object === 'object'
    && !Array.isArray(object) && Object.keys(object).every(key => allowed.includes(key));
  const numbers = (object, allowed) => keys(object, allowed) && Object.values(object).every(Number.isSafeInteger);
  requireThat(keys(defaults, ['Logging', 'Access', 'Authentication', 'AllowedHosts', 'Files', 'Work'])
    && defaults.AllowedHosts === '*' && keys(defaults.Files, ['StoragePath']) && defaults.Files.StoragePath === ''
    && keys(defaults.Access, ['SynchronizeOnStartup']) && typeof defaults.Access.SynchronizeOnStartup === 'boolean'
    && numbers(defaults.Authentication, ['SessionLifetimeHours', 'SessionIdleHours', 'ActivityTouchMinutes',
      'LoginPermitLimit', 'LoginWindowSeconds', 'LockTimeoutSeconds'])
    && numbers(defaults.Work, ['MaxImages']) && keys(defaults.Logging, ['LogLevel'])
    && keys(defaults.Logging.LogLevel, ['Default', 'Microsoft.AspNetCore', 'Microsoft.EntityFrameworkCore'])
    && Object.values(defaults.Logging.LogLevel).every(level => /^(Trace|Debug|Information|Warning|Error|Critical|None)$/.test(level)),
  'appsettings.json is not limited to approved non-sensitive defaults.');
}

function validateContents(root, files) {
  const get = file => {
    requireThat(files.has(file) && files.get(file) > 0, `Missing or empty required file: ${file}`);
    return join(root, file);
  };
  const { required } = sdkPayload(readJson(get(`app/${depName}`)));
  for (const dependency of required) get(`app/${dependency}`);
  const options = readJson(get(`app/${configName}`))?.runtimeOptions;
  requireThat(options?.tfm === 'net10.0' && !options.includedFrameworks && !options.additionalProbingPaths
    && Array.isArray(options.frameworks) && options.frameworks.length === 2
    && ['Microsoft.NETCore.App', 'Microsoft.AspNetCore.App'].every(name =>
      options.frameworks.some(f => f.name === name && /^10\.0\.\d+$/.test(f.version))), 'Not a framework-dependent ASP.NET Core 10 publish.');
  validateDefaults(readJson(get('app/appsettings.json')));
  get('RELEASE-INFO.txt');
  for (const name of ['frontend.md', 'managed.txt', 'SkiaSharp-LICENSE.txt', 'SkiaSharp.NativeAssets.Win32-LICENSE.txt',
    'SkiaSharp.NativeAssets.Win32-THIRD-PARTY-NOTICES.txt', 'SkiaSharp.NativeAssets.macOS-LICENSE.txt',
    'SkiaSharp.NativeAssets.macOS-THIRD-PARTY-NOTICES.txt']) get(`notices/${name}`);

  const html = readFileSync(get(indexName), 'utf8');
  requireThat(/<script\b[^>]*\btype=["']module["'][^>]*\bsrc=["']\/assets\/[^"']+\.js["']/i.test(html)
    && !/<(?:base|iframe|object|embed)\b/i.test(html), 'Expected the production frontend module in index.html.');
  for (const match of html.matchAll(/\b(?:src|href)\s*=\s*["']([^"']*)["']/gi)) {
    requireThat(/^\/assets\/[a-z0-9_.-]+\.(?:js|css)$/i.test(match[1]), 'Unsupported frontend index reference.');
    get(`app/wwwroot${match[1]}`);
  }
  requireThat(!/<script\b(?![^>]*\bsrc=["'])/i.test(html), 'Unexpected inline frontend script.');
  for (const path of files.keys()) {
    const frontend = /^app\/wwwroot\/assets\/[a-z0-9_-][a-z0-9_.-]*\.(?:js|css)$/i.test(path);
    const notice = /^notices\/(?:frontend\.md|managed\.txt|SkiaSharp(?:\.NativeAssets\.(?:Win32|macOS))?-(?:LICENSE|THIRD-PARTY-NOTICES)\.txt)$/.test(path);
    requireThat(required.has(path.slice(4)) && path.startsWith('app/') || frontend || notice
      || [indexName, manifestName, sumsName, 'RELEASE-INFO.txt'].includes(path), `Prohibited or unexpected file: ${path}`);
    if (frontend && path.endsWith('.js')) {
      requireThat(!/@vite\/client|\/src\/main\.tsx|dev\/components|reports\/pilot-designer|sourceMappingURL=/.test(readFileSync(join(root, path), 'utf8')),
        'Developer or synthetic frontend entry found in production output.');
    }
  }
}

const byPath = (a, b) => a.path < b.path ? -1 : a.path > b.path ? 1 : 0;
const sums = entries => [...entries].sort(byPath).map(entry => `${entry.sha256}  ${entry.path}\n`).join('');

export function writeInventory(root, version, source, locks) {
  const files = listFiles(root);
  const inventory = [...files].map(([path, bytes]) => ({ path, bytes, sha256: hash(join(root, path)) })).sort(byPath);
  const manifest = { format: 1, product, version, source, builtUtc: new Date().toISOString(), ...scope, locks, files: inventory };
  writeFileSync(join(root, manifestName), `${JSON.stringify(manifest, null, 2)}\n`, { flag: 'wx' });
  writeFileSync(join(root, sumsName), sums([...inventory, { path: manifestName, sha256: hash(join(root, manifestName)) }]), { flag: 'wx' });
}

export function verifyRelease(directory, expectedVersion, expectedSource, expectedManifestDigest) {
  const root = directDirectory(directory);
  const actual = listFiles(root);
  requireThat(actual.has(manifestName) && actual.has(sumsName), 'Incomplete release: inventory missing.');
  requireThat(versionPattern.test(expectedVersion) && shaPattern.test(expectedSource), 'Supply the expected version and full Git SHA.');
  const manifest = readJson(join(root, manifestName));
  const timestamp = manifest?.builtUtc;
  requireThat(manifest?.format === 1 && manifest.product === product
    && Object.entries(scope).every(([key, value]) => manifest[key] === value)
    && Object.keys(manifest).length === 11 && typeof timestamp === 'string'
    && Number.isFinite(Date.parse(timestamp)) && new Date(timestamp).toISOString() === timestamp
    && Array.isArray(manifest.files) && manifest.locks && Object.keys(manifest.locks).length === lockfiles.length
    && lockfiles.every(path => typeof manifest.locks[path] === 'string' && digestPattern.test(manifest.locks[path])), 'Invalid release manifest.');
  requireThat(manifest.version === expectedVersion && manifest.source === expectedSource, 'Release identity does not match the expected version and source.');
  const digest = hash(join(root, manifestName));
  requireThat(expectedManifestDigest === undefined || digest === expectedManifestDigest, 'Manifest digest does not match the trusted digest.');
  const seen = new Set();
  for (const entry of manifest.files) {
    requireThat(entry && Object.keys(entry).length === 3 && safePath(entry.path)
      && ![manifestName, sumsName].some(name => name.toLowerCase() === entry.path.toLowerCase())
      && !seen.has(entry.path.toLowerCase()) && Number.isSafeInteger(entry.bytes) && entry.bytes >= 0
      && typeof entry.sha256 === 'string' && digestPattern.test(entry.sha256), 'Invalid or duplicate inventory entry.');
    seen.add(entry.path.toLowerCase());
  }
  validateContents(root, actual);
  for (const entry of manifest.files) {
    requireThat(actual.get(entry.path) === entry.bytes && hash(join(root, entry.path)) === entry.sha256,
      `Missing or modified file: ${entry.path}`);
  }
  requireThat(actual.size === manifest.files.length + 2, 'Unexpected files outside inventory.');
  requireThat(readFileSync(join(root, sumsName), 'utf8') === sums([...manifest.files, { path: manifestName, sha256: digest }]),
    'SHA256SUMS does not match the manifest and payload.');
  return { version: manifest.version, source: manifest.source, files: actual.size, bytes: [...actual.values()].reduce((a, b) => a + b, 0), manifestSha256: digest };
}
