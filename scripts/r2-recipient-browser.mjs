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
const evidence = path.resolve(fixture.designerCheck ? 'frontend/evidence/r2/designer' : 'frontend/evidence/r2/real-backend');
let stage = 'start unchanged opt-in UI', preview, chrome, closed, socket;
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
  socket = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  await once(socket, 'open');
  let seq = 0, opens = 0;
  const pending = new Map(), runs = [];
  socket.onmessage = ({ data }) => {
    const m = JSON.parse(data);
    if (m.id) { pending.get(m.id)?.(m); pending.delete(m.id); }
    if (m.method !== 'Network.responseReceived') return;
    const p = new URL(m.params.response.url).pathname;
    if (/\/api\/reports\/allocated-cost-templates\/[^/]+$/.test(p)) opens++;
    if (p.endsWith('/run')) runs.push({ id: m.params.requestId, status: m.params.response.status });
  };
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
  if (fixture.designerCheck) {
  stage = 'sign in as designer and open known template';
  await send('Page.navigate', { url: origin + '/reports/pilot-designer' });
  await wait(`!!document.querySelector('#login-password')`);
  await fill('#login-username', 'designer');
  await fill('#login-password', fixture.designerPassword);
  await click('Sign in');
  await wait(`document.body.innerText.includes('Report designer — synthetic Testing pilot')`);
  // MUI connects labels to generated IDs; resolve the association in the page.
  async function fillLabel(label, value) {
    const id = await js(`[...document.querySelectorAll('label')].find(e=>e.textContent===${JSON.stringify(label)}).htmlFor`);
    await fill(`input[id="${id}"]`, value);
  }
  await fillLabel('Template ID', fixture.templateId);
  await click('Open template');
  await wait(`document.body.innerText.includes('Latest published version 1')`);
  await fillLabel('Draft title', 'Edited synthetic allocations');
  await fillLabel('Order constraint ID (optional)', fixture.orderId);
  await click('Save draft');
  await wait(`document.body.innerText.includes('Draft saved; it is not published.')`);
  await screenshot('01-draft-saved');
  console.log('DRAFT');
  assert.equal((await input.next()).value, 'CHECKED');
  stage = 'publish saved draft';
  await click('Publish draft');
  await wait(`document.body.innerText.includes('Latest published version 2')`);
  await screenshot('02-published');
  stage = 'sign out and open latest as recipient';
  await js(`document.querySelector('[aria-label="Signed in as designer"]').click()`);
  await wait(`!![...document.querySelectorAll('[role=menuitem]')].find(e=>e.textContent==='Logout')`);
  await js(`[...document.querySelectorAll('[role=menuitem]')].find(e=>e.textContent==='Logout').click()`);
  await wait(`!!document.querySelector('#login-password')`);
  await fill('#login-username', fixture.username);
  await fill('#login-password', fixture.password);
  await click('Sign in');
  await wait(`!!document.querySelector('[aria-label="Signed in as browser-recipient"]')`);
  await send('Page.navigate', { url: origin + '/reports' });
  await wait(`document.querySelector('[role=combobox]:not([aria-disabled=true])') !== null`);
  await js(`document.querySelector('[role=combobox]').dispatchEvent(new MouseEvent('mousedown',{bubbles:true,button:0}))`);
  await wait(`!!document.querySelector('[role=option]')`);
  await js(`document.querySelector('[role=option]').click()`);
  await wait(`document.body.innerText.includes('Edited synthetic allocations — version 2')`);
  await click('Run report');
  await wait(`document.body.innerText.includes('0 AMD · 0 allocations')`);
  await screenshot('03-recipient-version-two');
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
  socket?.close();
  if (chrome && chrome.exitCode === null) chrome.kill();
  if (closed) await closed;
  await preview?.close();
  await fs.rm(tmp, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  process.stdin.destroy();
}
