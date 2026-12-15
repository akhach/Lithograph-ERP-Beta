import { spawnSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { constants, copyFileSync, existsSync, lstatSync, mkdirSync, mkdtempSync, readdirSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { basename, dirname, isAbsolute, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  directDirectory, hash, listFiles, lockfiles, product, readJson, requireThat, safePath, sdkPayload,
  serviceNotice, serviceNoticeHash, servicePackages, shaPattern, verifyRelease, versionPattern, writeInventory,
} from './release-inventory.mjs';

const repo = fileURLToPath(new URL('../', import.meta.url));

function run(command, args, cwd, options = {}) {
  const { capture = false, env } = options;
  const result = spawnSync(command, args, {
    cwd, env, encoding: 'utf8', windowsHide: true, stdio: capture ? ['ignore', 'pipe', 'pipe'] : 'inherit',
  });
  requireThat(result.status === 0, `${command} ${args[0]} failed (${result.error?.code ?? result.status ?? result.signal}).`);
  return capture ? result.stdout : undefined;
}

function git(...args) { return run('git', args, repo, { capture: true }); }

function within(parent, child) {
  const path = relative(parent, child);
  return path === '' || (!isAbsolute(path) && path !== '..' && !path.startsWith('..\\'));
}

function copy(source, target) {
  mkdirSync(dirname(target), { recursive: true });
  copyFileSync(source, target, constants.COPYFILE_EXCL);
}

function cleanSource() {
  requireThat(git('--no-optional-locks', 'status', '--porcelain=v1', '--untracked-files=all', '--ignore-submodules=none') === '',
    'Release requires a clean checkout, including untracked source.');
  const sha = git('rev-parse', 'HEAD').trim();
  requireThat(shaPattern.test(sha), 'Expected a full source Git SHA.');
  return sha;
}

function build(version) {
  requireThat(process.platform === 'win32', 'This release assembler is supported on Windows.');
  requireThat(typeof version === 'string' && version.length <= 60 && versionPattern.test(version), 'Supply a release version such as 0.1.0-beta.1.');
  const sha = cleanSource();
  const scratch = process.env.DELTA_SCRATCH_DIR ?? '';
  const legacy = 'D:\\Lithograph ERP';
  requireThat(/^[A-Za-z]:\\/.test(scratch) && /^delta-scratch-[a-z0-9.-]+$/i.test(basename(scratch))
    && within(tmpdir(), scratch) && !within(repo, scratch) && !within(legacy, scratch)
    && !within(scratch, repo) && !within(scratch, legacy), 'Release assembly requires a disposable Delta scratch directory outside protected trees.');
  directDirectory(scratch);
  const destination = join(scratch, `LithographERP-Beta-${version}`);
  requireThat(!readdirSync(scratch).some(name => name.toLowerCase() === basename(destination).toLowerCase()),
    'Release destination already exists.');

  // Archive only the committed app inputs. A fresh ignored copy in the worker checkout
  // keeps npm preparation isolated from existing node_modules, .env, dist and obj/bin.
  const inputs = ['global.json', 'backend', 'frontend', 'scripts/release-managed-notices.txt'];
  const records = git('ls-tree', '-rz', sha, '--', ...inputs).split('\0').filter(Boolean);
  requireThat(records.every(record => {
    const [meta, path] = record.split('\t');
    return /^100(?:644|755) blob /.test(meta) && path
      && !path.split('/').some(part => /^(?:\.env(?:\.|$)|\.npmrc$|nuget\.config$|node_modules$|dist$|bin$|obj$)/i.test(part));
  }), 'Unsupported linked or local build input in the source commit.');
  const stage = mkdtempSync(join(scratch, 'release-stage-'));
  const sourceName = `.release-${randomUUID()}.local`;
  const source = join(repo, sourceName);
  git('check-ignore', '--', sourceName);
  mkdirSync(source);
  try {
    const archive = join(stage, 'source.tar');
    run('git', ['archive', '--format=tar', `--output=${archive}`, sha, ...inputs], repo);
    run('tar.exe', ['-xf', archive, '-C', source], repo);
    const env = Object.fromEntries(['Path', 'SystemRoot', 'ComSpec', 'PATHEXT', 'USERPROFILE', 'APPDATA', 'LOCALAPPDATA',
      'ProgramFiles', 'ProgramFiles(x86)', 'ProgramData'].flatMap(key => process.env[key] === undefined ? [] : [[key, process.env[key]]]));
    Object.assign(env, {
      TEMP: stage, TMP: stage, NODE_ENV: 'production', LITHOGRAPH_RELEASE_BUILD: '1',
      NPM_CONFIG_OFFLINE: 'true', NPM_CONFIG_UPDATE_NOTIFIER: 'false', NPM_CONFIG_AUDIT: 'false',
      NPM_CONFIG_FUND: 'false', NPM_CONFIG_IGNORE_SCRIPTS: 'true',
      NPM_CONFIG_USERCONFIG: join(stage, 'user.npmrc'), NPM_CONFIG_GLOBALCONFIG: join(stage, 'global.npmrc'),
      DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE: 'true',
      DOTNET_GENERATE_ASPNET_CERTIFICATE: 'false', NUGET_CERT_REVOCATION_MODE: 'offline',
      NUGET_HTTP_CACHE_PATH: join(stage, 'http-cache'),
      NUGET_PACKAGES: process.env.NUGET_PACKAGES ?? join(homedir(), '.nuget', 'packages'),
    });
    writeFileSync(env.NPM_CONFIG_USERCONFIG, '');
    writeFileSync(env.NPM_CONFIG_GLOBALCONFIG, '');
    const frontend = join(source, 'frontend');
    const cmd = env.ComSpec ?? 'cmd.exe';
    // Fixed commands only: no caller-supplied value is interpolated into cmd.
    run(cmd, ['/d', '/c', 'npm.cmd ci --offline --ignore-scripts --no-audit --no-fund --include=dev --include=optional'], frontend, { env });
    run(cmd, ['/d', '/c', 'npm.cmd run build'], frontend, { env });

    const cfg = join(stage, 'NuGet.Config');
    const empty = join(stage, 'empty-source');
    mkdirSync(empty);
    writeFileSync(cfg, '<configuration><packageSources><clear /></packageSources><auditSources><clear /></auditSources><fallbackPackageFolders><clear /></fallbackPackageFolders></configuration>\n');
    const project = 'backend/src/Lithograph.Api/Lithograph.Api.csproj';
    run('dotnet', ['restore', project, '--locked-mode', '--configfile', cfg, '--source', empty, '--packages', env.NUGET_PACKAGES,
      '-p:RestoreAdditionalProjectSources=', '-p:NuGetAudit=false', '--nologo'], source, { env });
    const publish = join(stage, 'publish');
    run('dotnet', ['publish', project, '-c', 'Release', '--no-restore', '--self-contained', 'false', '-p:UseAppHost=false',
      '-p:DebugType=none', '-p:DebugSymbols=false', '-o', publish, '--nologo'], source, { env });

    const packageDir = join(stage, 'package');
    const app = join(packageDir, 'app');
    const published = listFiles(publish);
    const deps = readJson(join(publish, 'Lithograph.Api.deps.json'));
    const { required, ignored } = sdkPayload(deps);
    for (const path of published.keys()) requireThat(required.has(path) || ignored.has(path), `Unclassified SDK publish output: ${path}`);
    for (const path of required) {
      requireThat(published.has(path), `SDK publish omitted required file: ${path}`);
      copy(join(publish, path), join(app, path));
    }

    const dist = join(frontend, 'dist');
    const notice = join(dist, '.vite', 'release-licenses.md');
    copy(notice, join(packageDir, 'notices/frontend.md'));
    // Move only the known Vite notice out of the public tree, then inspect the complete remainder.
    rmSync(notice);
    requireThat(readdirSync(join(dist, '.vite')).length === 0, 'Unclassified Vite metadata.');
    rmSync(join(dist, '.vite'), { recursive: true });
    for (const path of listFiles(dist).keys()) copy(join(dist, path), join(app, 'wwwroot', path));

    copy(join(source, 'scripts/release-managed-notices.txt'), join(packageDir, 'notices/managed.txt'));
    // Both exact Microsoft packages include the same complete third-party notice.
    // Fixed cache paths only: never let a deps.json entry choose the source.
    for (const id of servicePackages) {
      const dir = directDirectory(join(env.NUGET_PACKAGES, id.toLowerCase()));
      const noticeFile = join(dir, 'THIRD-PARTY-NOTICES.TXT');
      requireThat(lstatSync(noticeFile).isFile() && hash(noticeFile) === serviceNoticeHash, 'Unexpected service package notices.');
      if (id === servicePackages[0]) copy(noticeFile, join(packageDir, serviceNotice));
    }
    for (const [identity, info] of Object.entries(deps.libraries)) {
      if (info.type !== 'package' || servicePackages.includes(identity)) continue;
      const [name, packageVersion] = identity.split('/');
      if (/^SkiaSharp(?:\.NativeAssets\.(?:Win32|macOS))?$/.test(name)) {
        requireThat(safePath(info.path) && info.path === `${name.toLowerCase()}/${packageVersion}`, 'Unexpected SkiaSharp package location.');
        const notices = name === 'SkiaSharp' ? ['LICENSE.txt'] : ['LICENSE.txt', 'THIRD-PARTY-NOTICES.txt'];
        for (const filename of notices) copy(join(env.NUGET_PACKAGES, info.path, filename), join(packageDir, `notices/${name}-${filename}`));
      } else {
        requireThat(/^(?:Microsoft\.EntityFrameworkCore(?:\.Abstractions|\.Relational)?|Npgsql(?:\.EntityFrameworkCore\.PostgreSQL)?)$/.test(name),
          'Unclassified managed dependency notices.');
      }
    }
    writeFileSync(join(packageDir, 'RELEASE-INFO.txt'), `${product} ${version}\nSource: ${sha}\n`
      + 'Framework-dependent .NET 10; package-relative frontend hosting is for isolated verification only.\n'
      + 'Office startup is disabled. This package is for local review, not deployment or distribution.\n', { flag: 'wx' });
    const locks = Object.fromEntries(lockfiles.map(path => [path, hash(join(source, path))]));
    writeInventory(packageDir, version, sha, locks);
    const result = verifyRelease(packageDir, version, sha);
    requireThat(cleanSource() === sha, 'Source checkout changed during packaging.');
    requireThat(!existsSync(destination), 'Release destination already exists.');
    renameSync(packageDir, destination);
    return { ...result, directory: destination };
  } finally {
    rmSync(source, { recursive: true, force: true });
    rmSync(stage, { recursive: true, force: true });
  }
}

try {
  const [action, ...args] = process.argv.slice(2);
  if (action === 'build' && args.length === 1) console.log(JSON.stringify(build(args[0]), null, 2));
  else if (action === 'verify' && (args.length === 3 || args.length === 4)) console.log(JSON.stringify(verifyRelease(...args), null, 2));
  else throw new Error('Usage: node release.mjs build VERSION | verify DIRECTORY EXPECTED_VERSION EXPECTED_SOURCE_SHA [EXPECTED_MANIFEST_SHA256]');
} catch (error) {
  console.error(`Release refused: ${error.message}`);
  process.exitCode = 1;
}
