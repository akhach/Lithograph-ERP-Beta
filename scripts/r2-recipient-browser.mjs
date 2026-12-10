// Browser half of R2RecipientBrowserTests. The guarded test supplies its own Kestrel address,
// expected rows and ephemeral sign-in over stdin; stdout is the share-revocation handshake.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import * as fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { setTimeout as delay } from 'node:timers/promises';
import { pathToFileURL } from 'node:url';

const input = createInterface({ input: process.stdin })[Symbol.asyncIterator]();
const fixture = JSON.parse((await input.next()).value);
const tmp = await fs.mkdtemp(path.join(os.tmpdir(), 'r2-browser-'));
const evidence = path.resolve(fixture.shareCheck ? 'frontend/evidence/r2/sharing' : fixture.createCheck ? 'frontend/evidence/r2/create-draft'
  : fixture.designerCheck ? 'frontend/evidence/r2/designer' : 'frontend/evidence/r2/real-backend');
let stage = 'start unchanged opt-in UI', preview, chrome, closed, socket, designerChrome, designerClosed;
const sockets = [];
async function until(check) {
  for (let i = 0; i < 200; i++) {
    const result = await check();
    if (result) return result;
    await delay(100);
  }
  throw new Error('timed out');
}
try {
  const deps = path.resolve(process.env.R2_NODE_MODULES ?? 'frontend/node_modules');
  // Build from the unchanged tracked UI, using existing packages without writing into their checkout.
  for (const file of ['index.html', 'package.json', 'src', 'vite.config.ts'])
    await fs.cp(path.resolve('frontend', file), path.join(tmp, file), { recursive: true });
  await fs.symlink(deps, path.join(tmp, 'node_modules'), 'junction');
  process.env.VITE_R2_SYNTHETIC_TESTING = 'true';
  process.env.LITHOGRAPH_API_PROXY = fixture.api;
  const vite = await import(pathToFileURL(path.join(deps, 'vite/dist/node/index.js')));
  const config = { root: tmp, configLoader: 'runner', logLevel: 'silent', cacheDir: path.join(tmp, '.vite') };
  await vite.build(config);
  preview = await vite.preview({ ...config, preview: { host: '127.0.0.1', port: 0 } });
  const origin = `http://127.0.0.1:${preview.httpServer.address().port}`;
  await fs.mkdir(evidence, { recursive: true });

  stage = 'start isolated Chrome';
  const profile = path.join(tmp, 'chrome-profile');
  chrome = spawn(process.env.R2_CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe', [
    '--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--disable-sync',
    `--user-data-dir=${profile}`, '--remote-debugging-port=0', '--window-size=2200,1000', 'about:blank',
  ], { stdio: 'ignore' });
  closed = once(chrome, 'exit');
  const port = await until(async () =>
    (await fs.readFile(path.join(profile, 'DevToolsActivePort'), 'utf8').catch(() => '')).split('\n')[0]);
  const targets = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
  let seq = 0, opens = 0;
  const pending = new Map(), runs = [], lists = [], designReads = [];
  async function connect(url) {
    const ws = new WebSocket(url);
    sockets.push(ws);
    await once(ws, 'open');
    ws.onmessage = ({ data }) => {
      const m = JSON.parse(data);
      if (m.id) { pending.get(m.id)?.(m); pending.delete(m.id); }
      if (m.method !== 'Network.responseReceived') return;
      const p = new URL(m.params.response.url).pathname;
      if (/\/api\/reports\/allocated-cost-templates\/[^/]+$/.test(p)) opens++;
      if (p.endsWith('/run')) runs.push({ id: m.params.requestId, status: m.params.response.status });
      if (p === '/api/reports/allocated-cost-templates') lists.push({ id: m.params.requestId, status: m.params.response.status, ws });
      if (/\/api\/reports\/allocated-cost-templates\/design\/[^/]+$/.test(p)) designReads.push(m.params.response.status);
    };
    return ws;
  }
  socket = await connect(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  function send(method, params = {}) {
    const id = ++seq;
    return new Promise((resolve, reject) => {
      pending.set(id, m => m.error ? reject(new Error(method)) : resolve(m.result));
      socket.send(JSON.stringify({ id, method, params }));
    });
  }
  async function js(expression) {
    const r = await send('Runtime.evaluate', { expression, returnByValue: true });
    if (r.exceptionDetails) throw new Error('browser action failed'); // never echo evaluated expressions
    return r.result.value;
  }
  const wait = expr => until(() => js(expr));
  const click = label => js(`[...document.querySelectorAll('button')].find(b=>b.textContent===${JSON.stringify(label)} && !b.disabled).click()`);
  async function fill(selector, value) {
    await js(`{ const e=document.querySelector(${JSON.stringify(selector)});
      Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(e,${JSON.stringify(value)});
      e.dispatchEvent(new Event('input',{bubbles:true})); }`);
  }
  async function screenshot(file) {
    const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false });
    await fs.writeFile(path.join(evidence, file + '.png'), Buffer.from(shot.data, 'base64'));
  }
  await send('Network.enable');
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width: 2200, height: 1000, deviceScaleFactor: 1, mobile: false });
  if (fixture.shareCheck) {
  async function fillLabel(label, value) {
    const id = await js(`[...document.querySelectorAll('label')].find(e=>e.textContent===${JSON.stringify(label)}).htmlFor`);
    await fill(`input[id="${id}"]`, value);
  }
  async function login(username, password) {
    await wait(`!!document.querySelector('#login-password')`);
    await fill('#login-username', username);
    await fill('#login-password', password);
    await click('Sign in');
    await wait(`!!document.querySelector(${JSON.stringify('[aria-label="Signed in as ' + username + '"]')})`);
  }
  async function logout(username) {
    await js(`document.querySelector(${JSON.stringify('[aria-label="Signed in as ' + username + '"]')}).click()`);
    await wait(`!![...document.querySelectorAll('[role=menuitem]')].find(e=>e.textContent==='Logout')`);
    await js(`[...document.querySelectorAll('[role=menuitem]')].find(e=>e.textContent==='Logout').click()`);
    await wait(`!!document.querySelector('#login-password')`);
  }
  async function openAndRun(file) {
    await wait(`document.querySelector('[role=combobox]:not([aria-disabled=true])') !== null`);
    await js(`document.querySelector('[role=combobox]').dispatchEvent(new MouseEvent('mousedown',{bubbles:true,button:0}))`);
    await wait(`!!document.querySelector('[role=option]')`);
    await js(`document.querySelector('[role=option]').click()`);
    await wait(`document.body.innerText.includes(${JSON.stringify(fixture.title + ' — version 1')})`);
    const previous = runs.length;
    await click('Run report');
    await until(() => runs.length > previous);
    await wait(`document.body.innerText.includes('260000 AMD · 3 allocations')`);
    assert.equal(runs.at(-1).status, 200);
    const result = JSON.parse((await send('Network.getResponseBody', { requestId: runs.at(-1).id })).body);
    assert.deepEqual([result.version, result.report.total, result.report.totalCount], [1, '260000', 3]);
    assert.deepEqual(result.report.rows.map(r => r.amount).sort(), ['100000', '140000', '20000']);
    await screenshot(file);
  }
  const designerSocket = socket;
  stage = 'designer adds second and restricted recipients';
  await send('Page.navigate', { url: origin + '/reports/pilot-designer' });
  await login('designer', fixture.designerPassword);
  await fillLabel('Template ID', fixture.templateId);
  await click('Open template');
  await wait(`document.body.innerText.includes('Recipients for published template')`);
  await fillLabel('Recipient user ID', fixture.secondId);
  await click('Add recipient');
  await wait(`!!document.querySelector(${JSON.stringify('[aria-label="Remove recipient ' + fixture.secondId + '"]')})`);
  await fillLabel('Recipient user ID', fixture.restrictedId);
  await click('Add recipient');
  await wait(`!!document.querySelector(${JSON.stringify('[aria-label="Remove recipient ' + fixture.restrictedId + '"]')})`);
  await screenshot('01-recipients-added');

  stage = 'start separate recipient browser session';
  const profile2 = path.join(tmp, 'sharing-recipient-profile');
  designerChrome = spawn(process.env.R2_CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe', [
    '--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--disable-sync',
    `--user-data-dir=${profile2}`, '--remote-debugging-port=0', '--window-size=2200,1000', 'about:blank',
  ], { stdio: 'ignore' });
  designerClosed = once(designerChrome, 'exit');
  const port2 = await until(async () =>
    (await fs.readFile(path.join(profile2, 'DevToolsActivePort'), 'utf8').catch(() => '')).split('\n')[0]);
  const targets2 = await (await fetch(`http://127.0.0.1:${port2}/json/list`)).json();
  const recipientSocket = await connect(targets2.find(t => t.type === 'page').webSocketDebuggerUrl);
  socket = recipientSocket;
  await send('Network.enable'); await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width: 2200, height: 1000, deviceScaleFactor: 1, mobile: false });
  await send('Page.navigate', { url: origin + '/reports' });
  await login('browser-second', fixture.secondPassword);
  stage = 'second recipient opens and runs';
  await openAndRun('02-second-recipient-run');

  socket = designerSocket;
  stage = 'designer removes only second recipient';
  await js(`document.querySelector(${JSON.stringify('[aria-label="Remove recipient ' + fixture.secondId + '"]')}).click()`);
  await wait(`document.body.innerText.includes('Recipient removed.')`);
  assert.ok(await js(`!!document.querySelector(${JSON.stringify('[aria-label="Remove recipient ' + fixture.restrictedId + '"]')})`));
  await screenshot('03-recipient-removed');
  socket = recipientSocket;
  stage = 'revoked recipient rerun clears without reopen or zero';
  const opensBefore = opens, runsBefore = runs.length;
  await click('Run report');
  await until(() => runs.length > runsBefore);
  await wait(`document.body.innerText.includes('This template is unavailable. The report has been cleared.')`);
  assert.equal(runs.at(-1).status, 404);
  assert.equal(opens, opensBefore);
  const revokedText = await js('document.body.innerText');
  for (const text of [fixture.title, 'Allocated purchase cost in scope:', '0 AMD', 'Run report']) assert.ok(!revokedText.includes(text));
  await screenshot('04-revoked-cleared');

  stage = 'shared recipient missing cost view remains unable to discover template';
  await logout('browser-second');
  const oldLists = lists.length;
  await login('browser-restricted', fixture.restrictedPassword);
  await until(() => lists.length > oldLists);
  await wait(`document.body.innerText.includes('No eligible shared templates.')`);
  assert.equal(lists.at(-1).status, 200);
  assert.deepEqual(JSON.parse((await send('Network.getResponseBody', { requestId: lists.at(-1).id })).body), []);
  assert.ok(!(await js('document.body.innerText')).includes(fixture.title));
  await screenshot('05-restricted-list');

  stage = 'original recipient still opens and runs';
  await logout('browser-restricted');
  await login(fixture.username, fixture.password);
  await openAndRun('06-original-recipient-run');
  } else if (fixture.createCheck) {
  async function fillLabel(label, value) {
    const id = await js(`[...document.querySelectorAll('label')].find(e=>e.textContent===${JSON.stringify(label)}).htmlFor`);
    await fill(`input[id="${id}"]`, value);
  }
  const designerSocket = socket;
  stage = 'designer creates and reopens project-scoped draft';
  await send('Page.navigate', { url: origin + '/reports/pilot-designer' });
  await wait(`!!document.querySelector('#login-password')`);
  await fill('#login-username', 'designer');
  await fill('#login-password', fixture.designerPassword);
  await click('Sign in');
  await wait(`document.body.innerText.includes('Create project-scoped draft')`);
  await fillLabel('New draft title', 'Synthetic created project draft');
  await fillLabel('Project ID', fixture.projectId);
  await click('Create draft');
  await wait(`document.body.innerText.includes('Project-scoped draft created; it is not published.')`);
  await wait(`document.body.innerText.includes('Draft revision 1 · Latest published version none')`);
  const createdId = await js(`[...document.querySelectorAll('label')].find(e=>e.textContent==='Template ID').control.value`);
  assert.match(createdId, /^[0-9a-f-]{36}$/i);
  assert.ok(await js(`document.body.innerText.includes(${JSON.stringify('Loaded template ID: ' + createdId)})`));
  await screenshot('01-created');
  await click('Open template');
  await until(() => designReads.length > 0);
  assert.equal(designReads.at(-1), 200);
  await wait(`document.body.innerText.includes('Draft revision 1 · Latest published version none')`);
  await screenshot('02-reopened');
  console.log(createdId);
  assert.equal((await input.next()).value, 'CHECKED');

  stage = 'start separate unshared recipient session';
  const profile2 = path.join(tmp, 'recipient-chrome-profile');
  designerChrome = spawn(process.env.R2_CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe', [
    '--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--disable-sync',
    `--user-data-dir=${profile2}`, '--remote-debugging-port=0', '--window-size=2200,1000', 'about:blank',
  ], { stdio: 'ignore' });
  designerClosed = once(designerChrome, 'exit');
  const port2 = await until(async () =>
    (await fs.readFile(path.join(profile2, 'DevToolsActivePort'), 'utf8').catch(() => '')).split('\n')[0]);
  const targets2 = await (await fetch(`http://127.0.0.1:${port2}/json/list`)).json();
  const recipientSocket = await connect(targets2.find(t => t.type === 'page').webSocketDebuggerUrl);
  socket = recipientSocket;
  await send('Network.enable'); await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width: 2200, height: 1000, deviceScaleFactor: 1, mobile: false });
  await send('Page.navigate', { url: origin + '/reports' });
  await wait(`!!document.querySelector('#login-password')`);
  await fill('#login-username', fixture.username);
  await fill('#login-password', fixture.password);
  await click('Sign in');
  async function verifyEmptyList(file, previous) {
    await until(() => lists.length > previous);
    await wait(`document.body.innerText.includes('No eligible shared templates.')`);
    const result = lists.at(-1);
    assert.equal(result.ws, recipientSocket);
    assert.equal(result.status, 200);
    assert.deepEqual(JSON.parse((await send('Network.getResponseBody', { requestId: result.id })).body), []);
    assert.ok(!(await js('document.body.innerText')).includes('Synthetic created project draft'));
    await screenshot(file);
  }
  stage = 'verify unshared draft absent from recipient list';
  await verifyEmptyList('03-recipient-before-publish', 0);
  socket = designerSocket;
  stage = 'explicitly publish the unshared draft';
  await click('Publish draft');
  await wait(`document.body.innerText.includes('Latest published version 1')`);
  await screenshot('04-published');
  socket = recipientSocket;
  stage = 'verify fresh recipient list remains empty after publish';
  const previousLists = lists.length;
  await send('Page.navigate', { url: origin + '/reports' });
  await verifyEmptyList('05-recipient-after-publish', previousLists);
  } else if (fixture.designerCheck) {
  const recipientSocket = socket;
  async function fillLabel(label, value) {
    const id = await js(`[...document.querySelectorAll('label')].find(e=>e.textContent===${JSON.stringify(label)}).htmlFor`);
    await fill(`input[id="${id}"]`, value);
  }
  async function selectTemplate(title, version) {
    await wait(`document.querySelector('[role=combobox]:not([aria-disabled=true])') !== null`);
    await js(`document.querySelector('[role=combobox]').dispatchEvent(new MouseEvent('mousedown',{bubbles:true,button:0}))`);
    await wait(`!!document.querySelector('[role=option]')`);
    await js(`document.querySelector('[role=option]').click()`);
    await wait(`document.body.innerText.includes(${JSON.stringify(title + ' — version ' + version)})`);
  }
  async function runAndCheck(total, amounts, file) {
    const previous = runs.length;
    await click('Run report');
    await until(() => runs.length > previous);
    await wait(`document.body.innerText.includes(${JSON.stringify(total + ' AMD · ' + amounts.length + ' allocations')})`);
    assert.equal(runs.at(-1).status, 200);
    const { report, version } = JSON.parse((await send('Network.getResponseBody', { requestId: runs.at(-1).id })).body);
    assert.equal(report.total, total);
    assert.equal(report.totalCount, amounts.length);
    assert.deepEqual(report.rows.map(r => r.amount).sort(), amounts.slice().sort());
    assert.deepEqual((await js(`[...document.querySelectorAll('tbody tr')].map(r=>r.cells[8].textContent)`)).sort(), amounts.slice().sort());
    await screenshot(file);
    return version;
  }
  stage = 'recipient cannot open a writable draft';
  await send('Page.navigate', { url: origin + '/reports/pilot-designer' });
  await wait(`!!document.querySelector('#login-password')`);
  await fill('#login-username', fixture.username);
  await fill('#login-password', fixture.password);
  await click('Sign in');
  await wait(`document.body.innerText.includes('Report designer — synthetic Testing pilot')`);
  await fillLabel('Template ID', fixture.templateId);
  await click('Open template');
  await wait(`document.body.innerText.includes('Template could not be opened.')`);
  assert.equal(await js(`!![...document.querySelectorAll('button')].find(b=>b.textContent==='Save draft' || b.textContent==='Publish draft')`), false);
  await screenshot('01-recipient-design-denied');

  stage = 'recipient opens and runs version one';
  await send('Page.navigate', { url: origin + '/reports' });
  await selectTemplate(fixture.title, 1);
  assert.equal(await runAndCheck('260000', ['20000', '100000', '140000'], '02-recipient-v1'), 1);

  stage = 'start separate designer browser session';
  const designerProfile = path.join(tmp, 'designer-chrome-profile');
  designerChrome = spawn(process.env.R2_CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe', [
    '--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--disable-sync',
    `--user-data-dir=${designerProfile}`, '--remote-debugging-port=0', '--window-size=2200,1000', 'about:blank',
  ], { stdio: 'ignore' });
  designerClosed = once(designerChrome, 'exit');
  const designerPort = await until(async () =>
    (await fs.readFile(path.join(designerProfile, 'DevToolsActivePort'), 'utf8').catch(() => '')).split('\n')[0]);
  const designerTargets = await (await fetch(`http://127.0.0.1:${designerPort}/json/list`)).json();
  const designerSocket = await connect(designerTargets.find(t => t.type === 'page').webSocketDebuggerUrl);
  socket = designerSocket;
  await send('Network.enable');
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width: 2200, height: 1000, deviceScaleFactor: 1, mobile: false });
  stage = 'designer opens known template and saves child A constraint';
  await send('Page.navigate', { url: origin + '/reports/pilot-designer' });
  await wait(`!!document.querySelector('#login-password')`);
  await fill('#login-username', 'designer');
  await fill('#login-password', fixture.designerPassword);
  await click('Sign in');
  await wait(`document.body.innerText.includes('Report designer — synthetic Testing pilot')`);
  await fillLabel('Template ID', fixture.templateId);
  await click('Open template');
  await wait(`document.body.innerText.includes('Latest published version 1')`);
  await fillLabel('Draft title', 'Edited synthetic allocations');
  await fillLabel('Order constraint ID (optional)', fixture.orderId);
  await click('Save draft');
  await wait(`document.body.innerText.includes('Draft saved; it is not published.')`);
  await screenshot('03-draft-saved');
  console.log('DRAFT');
  assert.equal((await input.next()).value, 'CHECKED');

  stage = 'fresh recipient browser open before publish';
  const newTarget = await (await fetch(`http://127.0.0.1:${port}/json/new?${encodeURIComponent(origin + '/reports')}`, { method: 'PUT' })).json();
  socket = await connect(newTarget.webSocketDebuggerUrl);
  await send('Network.enable');
  await send('Page.enable');
  await send('Emulation.setDeviceMetricsOverride', { width: 2200, height: 1000, deviceScaleFactor: 1, mobile: false });
  await selectTemplate(fixture.title, 1);
  assert.equal(await runAndCheck('260000', ['20000', '100000', '140000'], '04-fresh-before-publish'), 1);

  socket = designerSocket;
  stage = 'publish saved draft';
  await click('Publish draft');
  await wait(`document.body.innerText.includes('Latest published version 2')`);
  await screenshot('05-published');
  stage = 'rerun original recipient interaction without reopening';
  socket = recipientSocket;
  const opensBeforeRerun = opens;
  assert.equal(await runAndCheck('260000', ['20000', '100000', '140000'], '06-original-v1-after-publish'), 1);
  assert.equal(opens, opensBeforeRerun);
  stage = 'fresh recipient open after publish';
  await selectTemplate('Edited synthetic allocations', 2);
  assert.equal(await runAndCheck('100000', ['100000'], '07-fresh-v2'), 2);
  } else {
  stage = 'sign in and open shared definition';
  await send('Page.navigate', { url: origin + '/reports' });
  await wait(`!!document.querySelector('#login-password')`);
  await fill('#login-username', fixture.username);
  await fill('#login-password', fixture.password);
  await click('Sign in');
  await wait(`document.body.innerText.includes('Reports — synthetic Testing pilot') && document.querySelector('[role=combobox]:not([aria-disabled=true])') !== null`);
  await js(`document.querySelector('[role=combobox]').dispatchEvent(new MouseEvent('mousedown',{bubbles:true,button:0}))`);
  await wait(`!!document.querySelector('[role=option]')`);
  await js(`document.querySelector('[role=option]').click()`);
  await wait(`document.body.innerText.includes(${JSON.stringify(fixture.title + ' — version 1')})`);

  async function checkPage(page, expectedRows, total, count, file) {
    const summary = `Allocated purchase cost in scope: ${total} AMD · ${count} allocations`;
    await wait(`document.body.innerText.includes(${JSON.stringify(summary)}) && document.body.innerText.includes('Page ${page}')`);
    assert.deepEqual(await js(`[...document.querySelectorAll('tbody tr')].map(r=>[...r.cells].map(c=>c.textContent))`), expectedRows);
    const last = runs.at(-1);
    assert.equal(last.status, 200);
    // Read only a run response, never the open/login responses, cookies or request headers.
    const { report } = JSON.parse((await send('Network.getResponseBody', { requestId: last.id })).body);
    assert.deepEqual([report.page, report.total, report.currency, report.totalCount, report.rows.length],
      [page, total, 'AMD', count, expectedRows.length]);
    await screenshot(file);
  }
  stage = 'verify 50 populated rows on page one';
  await click('Run report');
  await checkPage(1, fixture.rows.slice(0, 50), fixture.total, 51, '01-page-one');
  stage = 'verify final row and unchanged server totals on page two';
  await click('Next');
  await checkPage(2, fixture.rows.slice(50), fixture.total, 51, '02-page-two');
  stage = 'verify authorized empty intersection';
  await fill('input:not([aria-hidden=true]):not([tabindex="-1"])', crypto.randomUUID());
  await click('Run report');
  await checkPage(1, [], '0', 0, '03-authorized-empty');
  stage = 'restore populated report before revocation';
  await fill('input:not([aria-hidden=true]):not([tabindex="-1"])', '');
  await click('Run report');
  await wait(`document.querySelectorAll('tbody tr').length===50`);
  console.log('REVOKE');
  assert.equal((await input.next()).value, 'REVOKED');
  stage = 'verify denial clears the open report without reopening';
  await click('Run report');
  await wait(`document.body.innerText.includes('This template is unavailable. The report has been cleared.')`);
  await delay(500);
  const text = await js('document.body.innerText');
  for (const sensitive of [fixture.title, 'Supplier ID', 'Allocated purchase cost in scope:', 'Run report', '0 AMD', 'Page 1'])
    assert.ok(!text.includes(sensitive));
  assert.equal(await js(`document.querySelectorAll('tbody tr, input:not([tabindex="-1"]):not([aria-hidden=true])').length`), 0);
  assert.equal(opens, 1);
  assert.deepEqual(runs.map(r => r.status), [200, 200, 200, 200, 404]);
  await screenshot('04-share-removed');
  }
} catch {
  // No protocol dumps, headers, login expressions or response bodies in evidence.
  console.error(`R2 browser acceptance failed: ${stage}`);
  process.exitCode = 1;
} finally {
  for (const ws of sockets) ws.close();
  if (designerChrome && designerChrome.exitCode === null) designerChrome.kill();
  if (designerClosed) await designerClosed;
  if (chrome && chrome.exitCode === null) chrome.kill();
  if (closed) await closed;
  await preview?.close();
  await fs.rm(tmp, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  process.stdin.destroy();
}
