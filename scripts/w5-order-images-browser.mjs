// Invoked by W5OrderImagesBrowserTests. No npm install, report fixture or API write from the driver.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { once } from 'node:events';
import * as fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { pathToFileURL } from 'node:url';

const preflight = process.argv.includes('--preflight');
let seed;
if (!preflight) {
  let input = '';
  for await (const chunk of process.stdin) input += chunk;
  seed = JSON.parse(input);
  assert.ok(['localhost', '127.0.0.1', '[::1]'].includes(new URL(seed.api).hostname));
}
const tmp = await fs.mkdtemp(path.join(os.tmpdir(), 'w5-browser-'));
const evidence = path.resolve(seed?.optionA ? 'frontend/evidence/w5/option-a-workflow' : 'frontend/evidence/w5/three-images');
const record = { order: seed?.number, steps: [], focus: [], submitted: [], downloaded: [], saveRequests: 0 };
let stage, preview, origin, chrome, closed, ws;
const box = `document.querySelector('[tabindex="0"][aria-label^="Order images"]')`;
const button = name => `document.querySelector('button[aria-label="${name}"]')`;
const textButton = name => `[...document.querySelectorAll('button')].find(e => e.textContent === '${name}')`;
let seq = 0, chooser, saveRequestId, savedStatus, foundByNumber;
const pending = new Map();
async function until(fn) {
  for (let i = 0; i < 120; i++) {
    const value = await fn();
    if (value) return value;
    await delay(100);
  }
  throw new Error('timeout');
}
function send(method, params = {}) {
  const id = ++seq;
  return new Promise((resolve, reject) => {
    pending.set(id, m => m.error ? reject(new Error(method)) : resolve(m.result));
    ws.send(JSON.stringify({ id, method, params }));
  });
}
async function js(expression) {
  const r = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true, userGesture: true });
  if (r.exceptionDetails) throw new Error('page action failed'); // Never log evaluated expressions.
  return r.result.value;
}
const wait = expr => until(() => js(expr));
async function click(expr) {
  const { x, y } = await until(() => js(`(() => { const e=${expr}; if(!e || e.disabled) return null;
    e.scrollIntoView({block:'center'}); const r=e.getBoundingClientRect(); return {x:r.x+r.width/2,y:r.y+r.height/2}; })()`));
  for (const type of ['mousePressed', 'mouseReleased'])
    await send('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
}
async function fill(expr, value) {
  await click(expr);
  await send('Input.insertText', { text: value });
}
async function stopChrome() {
  ws?.close();
  if (chrome && chrome.exitCode === null) chrome.kill();
  if (closed) await closed;
  chrome = closed = ws = undefined;
}
async function startChrome(profile) {
  const dir = path.join(tmp, profile);
  chrome = spawn(process.env.W5_CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe', [
    '--headless=new', '--disable-gpu', '--no-first-run', '--no-default-browser-check', '--disable-sync',
    `--user-data-dir=${dir}`, '--remote-debugging-port=0', '--window-size=1600,1000', 'about:blank',
  ], { stdio: 'ignore' });
  await once(chrome, 'spawn');
  closed = once(chrome, 'exit');
  const port = await until(async () => (await fs.readFile(path.join(dir, 'DevToolsActivePort'), 'utf8').catch(() => '')).split('\n')[0]);
  const targets = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
  ws = new WebSocket(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
  await once(ws, 'open');
  ws.onmessage = ({ data }) => {
    const m = JSON.parse(data);
    if (m.id) { pending.get(m.id)?.(m); pending.delete(m.id); return; }
    if (m.method === 'Page.fileChooserOpened') chooser = m.params;
    if (m.method === 'Network.requestWillBeSent' && m.params.request.method === 'PUT'
      && new URL(m.params.request.url).pathname === `/api/work/orders/${seed?.id}`) {
      record.saveRequests++;
      saveRequestId = m.params.requestId;
    }
    if (m.method === 'Network.responseReceived') {
      const { url, status } = m.params.response;
      const u = new URL(url);
      if (m.params.requestId === saveRequestId) savedStatus = status;
      if (u.pathname === '/api/work/orders' && u.searchParams.get('search') === seed?.number && status === 200) foundByNumber = true;
    }
  };
  await send('Page.enable');
  await send('Network.enable');
  await send('Browser.grantPermissions', { origin, permissions: ['clipboardReadWrite', 'clipboardSanitizedWrite'] });
}
async function login(route) {
  await send('Page.navigate', { url: origin + route });
  await wait(`!!document.querySelector('#login-password')`);
  await fill(`document.querySelector('#login-username')`, seed.username);
  await fill(`document.querySelector('#login-password')`, seed.password);
  await click(textButton('Sign in'));
  await wait(`!!document.querySelector('[aria-label="Signed in as ${seed.username}"]')`);
}
async function observePastes() {
  // Observe trusted paste payloads without consuming or modifying the event. Chrome may re-encode PNGs.
  await js(`window.w5Pastes = []; document.addEventListener('paste', e => {
    const file = [...e.clipboardData.items].find(i => i.type === 'image/png')?.getAsFile();
    const item = { trusted: e.isTrusted, onBox: ${box}?.contains(e.target) };
    w5Pastes.push(item);
    if (file) file.arrayBuffer().then(async bytes => {
      const bitmap = await createImageBitmap(file), c = document.createElement('canvas');
      const ctx=c.getContext('2d'); ctx.drawImage(bitmap,0,0);
      item.rgb = [...ctx.getImageData(0,0,1,1).data].slice(0,3).join(',');
      bitmap.close(); item.sha = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),
        n=>n.toString(16).padStart(2,'0')).join('');
    });
  }, true); true`);
}
function makePng(color) {
  return `(() => {const c=document.createElement('canvas'); c.width=40;c.height=24;
    const ctx=c.getContext('2d');ctx.fillStyle='${color}';ctx.fillRect(0,0,40,24);return c;})()`;
}
async function paste(index, color, rgb) {
  stage = `write synthetic ${index ? 'B' : 'A'} to clipboard`;
  const focus = { beforeWrite: await js(`document.activeElement === ${box}`) };
  record.focus.push(focus);
  await js(`(async()=>{const blob=await new Promise(r=>${makePng(color)}.toBlob(r,'image/png'));
    await navigator.clipboard.write([new ClipboardItem({'image/png':blob})]);})()`);
  focus.afterWrite = await js(`document.hasFocus() && document.activeElement === ${box}`);
  assert.ok(focus.beforeWrite && focus.afterWrite);
  stage = `deliver Ctrl+V ${index ? 'B' : 'A'}`;
  for (const [type, key, code, virtual, modifiers] of [
    ['rawKeyDown','Control','ControlLeft',17,2], ['rawKeyDown','v','KeyV',86,2],
    ['keyUp','v','KeyV',86,2], ['keyUp','Control','ControlLeft',17,0],
  ]) await send('Input.dispatchKeyEvent', { type, key, code, modifiers, windowsVirtualKeyCode:virtual });
  const p = await until(() => js(`w5Pastes[${index}]?.sha ? w5Pastes[${index}] : null`));
  assert.ok(p.trusted && p.onBox);
  assert.equal(p.rgb, rgb);
  record.submitted.push(p.sha);
  record.steps.push(stage);
}
async function chooseC() {
  const c = Buffer.from((await js(`${makePng('#0000ff')}.toDataURL()`)).split(',')[1], 'base64');
  const file = path.join(tmp, 'synthetic-blue.png');
  await fs.writeFile(file, c);
  chooser = null;
  await send('Page.setInterceptFileChooserDialog', { enabled: true });
  await click(button('Add images'));
  const opened = await until(() => chooser);
  await send('DOM.setFileInputFiles', { backendNodeId: opened.backendNodeId, files: [file] });
  record.submitted.push(createHash('sha256').update(c).digest('hex'));
}
async function screenshot(name) {
  const { data } = await send('Page.captureScreenshot', { format: 'png' });
  await fs.writeFile(path.join(evidence, name + '.png'), Buffer.from(data, 'base64'));
}
const displayed = (index,count) => `${box}?.querySelector('img[alt="Image ${index} of ${count}"]')?.naturalWidth > 0 &&
  [...document.querySelectorAll('[aria-live="polite"]')].some(e=>e.textContent === '${index} of ${count}')`;
try {
  stage = 'build unchanged frontend using existing dependencies';
  const deps = path.resolve(process.env.W5_NODE_MODULES ?? 'frontend/node_modules');
  for (const f of ['index.html','package.json','src','vite.config.ts'])
    await fs.cp(path.resolve('frontend', f), path.join(tmp,f), { recursive:true });
  await fs.symlink(deps, path.join(tmp,'node_modules'), 'junction');
  process.env.LITHOGRAPH_API_PROXY = seed?.api ?? 'http://127.0.0.1:1';
  const vite = await import(pathToFileURL(path.join(deps,'vite/dist/node/index.js')));
  const config = { root:tmp, configLoader:'runner', logLevel:'silent', cacheDir:path.join(tmp,'.vite') };
  await vite.build(config);
  preview = await vite.preview({ ...config, preview:{host:'127.0.0.1',port:0} });
  origin = `http://127.0.0.1:${preview.httpServer.address().port}`;
  stage = 'launch isolated Chrome';
  await startChrome('editor');
  if (preflight) {
    // No application or database. Detect an unavailable native clipboard/focus/picker before seeding.
    await fs.writeFile(path.join(tmp,'dist/probe.html'), `<div tabindex="0" aria-label="Order images">Probe</div>
      <button aria-label="Add images" onclick="document.querySelector('input').click()">Add</button><input type=file hidden>`);
    await send('Page.navigate',{url:origin+'/probe.html'});
    await click(box);
    await observePastes();
    await paste(0,'#ff0000','255,0,0');
    await paste(1,'#00ff00','0,255,0');
    stage = 'preflight disk file picker';
    await chooseC();
    await wait(`document.querySelector('input').files[0]?.name==='synthetic-blue.png'`);
    console.log('W5 preflight: build, isolated Chrome, two trusted Ctrl+V pastes without refocus, and disk picker passed.');
  } else if (seed.optionA) {
    await fs.mkdir(evidence,{recursive:true});
    stage = 'select customer and create standalone order';
    await login('/orders/new');
    stage = 'enter order title';
    await fill(`document.querySelector('[aria-label="Order title"]')`, 'Synthetic Option A work');
    stage = 'open client selector';
    await click(textButton('Choose client'));
    stage = 'select synthetic customer';
    await click(textButton(`Select company ${seed.customer}`));
    await wait(`document.body.innerText.includes('Client ${seed.customer}')`);
    stage = 'choose order type and create';
    await wait(`[...document.querySelectorAll('select[aria-label="Order type"] option')].some(e=>e.value===${JSON.stringify(seed.typeId)})`);
    await js(`(() => {const e=document.querySelector('select[aria-label="Order type"]');e.value=${JSON.stringify(seed.typeId)};
      e.dispatchEvent(new Event('change',{bubbles:true}));})()`);
    await wait(`document.querySelector('select[aria-label="Order type"]')?.value===${JSON.stringify(seed.typeId)}`);
    await delay(300);
    stage = 'submit new order';
    await click(textButton('Create order'));
    stage = 'await created order navigation';
    await wait(`/^\\/orders\\/[0-9a-f-]+$/.test(location.pathname) && !!document.querySelector('[data-header="order"]')`);
    seed.id = await js(`location.pathname.split('/').pop()`);
    const readDetail = async () => await js(`(async()=>{const r=await fetch('/api/work/orders/${seed.id}',{cache:'no-store'});
      if(!r.ok) throw Error(); return r.json();})()`);
    let detail = await readDetail();
    seed.number = record.order = detail.referenceNumber;
    assert.equal(detail.kind,'standalone');
    assert.equal(detail.customer.id,seed.companyId);
    assert.equal(detail.customer.name,seed.customer);
    assert.equal(detail.workState,'needs_clarification');
    await wait(`document.querySelector('[data-header="order"]').innerText.includes(${JSON.stringify(seed.number)})`);
    await screenshot('01-created');
    record.steps.push('selected customer and created standalone order');

    stage = 'attach and save one synthetic artwork';
    await chooseC();
    await wait(displayed(1,1));
    savedStatus = undefined;
    await click(textButton('Save'));
    await until(()=>savedStatus);
    assert.equal(savedStatus,200);
    await wait(`${textButton('Save')}?.disabled`);
    record.steps.push('attached and saved artwork');

    async function searchOrder(fullHistory) {
      foundByNumber = false;
      await click(`document.querySelector('[data-header="order"] a')`);
      await wait(`!!document.querySelector('input[aria-label="Search orders"]') || !![...document.querySelectorAll('label')].find(e=>e.textContent==='Search orders')`);
      if (fullHistory) {
        const toggle = `document.querySelector('input[type="checkbox"][aria-label="In progress"]') ?? [...document.querySelectorAll('label')].find(e=>e.textContent==='In progress')?.querySelector('input')`;
        assert.equal(await js(`${toggle}?.checked`),true);
        await click(toggle);
        await wait(`${toggle}?.checked===false`);
      }
      const search = `document.getElementById([...document.querySelectorAll('label')].find(e=>e.textContent==='Search orders')?.htmlFor)`;
      await fill(search,seed.number);
      await until(()=>foundByNumber);
      if (fullHistory) assert.ok(await js(`location.search.includes('inProgress=false')`));
      await click(`document.querySelector('a[href="/orders/${seed.id}"]')`);
      await wait(`document.querySelector('[data-header="order"]')?.innerText.includes(${JSON.stringify(seed.number)})`);
    }
    stage = 'find active order by number';
    await searchOrder(false);
    detail = await readDetail();
    assert.equal(detail.customer.name,seed.customer);
    assert.equal(detail.workState,'needs_clarification');
    assert.equal(detail.images.length,1);
    await wait(displayed(1,1));
    await screenshot('02-found-active');
    record.steps.push('found active order by number with customer, artwork and Needs clarification');

    stage = 'update work status to In production';
    await js(`(() => {const e=document.querySelector('select[aria-label="Work status"]');e.value='in_production';
      e.dispatchEvent(new Event('change',{bubbles:true}));})()`);
    savedStatus = undefined;
    await click(textButton('Save'));
    await until(()=>savedStatus);
    assert.equal(savedStatus,200);
    detail = await readDetail();
    assert.equal(detail.workState,'in_production');
    await wait(`${textButton('Finish work')} && !${textButton('Finish work')}.disabled`);
    stage = 'finish work';
    await click(textButton('Finish work'));
    await wait(`!${textButton('Finish work')}`);
    detail = await readDetail();
    assert.ok(detail.workFinishedAt);
    record.steps.push('changed work status to In production and finished work');
    await stopChrome();
    stage = 'find finished order in full history in fresh session';
    await startChrome('fresh');
    await login('/orders/'+seed.id);
    await wait(`document.querySelector('[data-header="order"]')?.innerText.includes(${JSON.stringify(seed.number)})`);
    await searchOrder(true);
    detail = await readDetail();
    assert.equal(detail.referenceNumber,seed.number);
    assert.equal(detail.customer.name,seed.customer);
    assert.ok(detail.workFinishedAt);
    assert.equal(detail.images.length,1);
    await wait(displayed(1,1));
    const image = `/api/files/${detail.images[0].fileId}/content`;
    const hash = await js(`(async()=>{const r=await fetch(${JSON.stringify(image)},{cache:'no-store'});if(!r.ok)throw Error();
      return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',await r.arrayBuffer())),n=>n.toString(16).padStart(2,'0')).join('');})()`);
    assert.equal(hash,record.submitted[0]);
    record.downloaded.push(hash);
    record.finished = {workState:detail.workState, workFinishedAt:!!detail.workFinishedAt,
      derivedStatus:detail.derivedStatus, settlementState:detail.settlementState,
      headerText:await js(`document.querySelector('[data-header="order"]').innerText`)};
    await screenshot('03-found-finished');
    record.steps.push('fresh session searched full history and verified finished order and artwork');
    record.result = 'pass';
  } else {
    await fs.mkdir(evidence,{recursive:true});
    stage = 'sign in to existing standalone order';
    await login('/orders/'+seed.id);
    await wait(`${box}?.textContent.includes('No images yet')`);
    await observePastes();
    await click(box); // The only click on Images. No programmatic focus or fallback click.
    await paste(0,'#ff0000','255,0,0');
    stage = 'display A';
    await wait(displayed(1,1));
    const first = await js(`${box}.querySelector('img').src`);
    await paste(1,'#00ff00','0,255,0');
    stage = 'display B at 2 of 2';
    await wait(displayed(2,2));
    await screenshot('01-second-paste');
    stage = 'Previous shows A';
    await click(button('Previous image'));
    await wait(displayed(1,2));
    assert.equal(await js(`${box}.querySelector('img').src`),first);
    record.steps.push(stage);
    stage = 'Add via file picker';
    await chooseC();
    await wait(displayed(3,3));
    assert.equal(record.saveRequests,0);
    stage = 'save order once';
    await click(textButton('Save'));
    await until(()=>savedStatus);
    assert.equal(savedStatus,200);
    assert.equal(record.saveRequests,1);
    await stopChrome();
    stage = 'search by number in fresh editor profile';
    await startChrome('fresh');
    await login('/');
    const search = `document.getElementById([...document.querySelectorAll('label')].find(e=>e.textContent==='Search orders')?.htmlFor)`;
    await fill(search, seed.number);
    await until(()=>foundByNumber);
    await click(`document.querySelector('a[href="/orders/${seed.id}"]')`);
    await wait(displayed(1,3));
    record.steps.push(stage);
    stage = 'fresh authorized order detail and downloads';
    const detail = await js(`(async()=>{const r=await fetch('/api/work/orders/${seed.id}',{cache:'no-store'});
      if(!r.ok) throw Error();const d=await r.json();return {number:d.referenceNumber,images:d.images.map(i=>i.fileId)};})()`);
    assert.equal(detail.number,seed.number);
    assert.equal(detail.images.length,3);
    for (const [i,id] of detail.images.entries()) {
      stage = `compare saved artwork ${'ABC'[i]}`;
      if (i) await click(button('Next image'));
      await wait(displayed(i+1,3));
      const endpoint = `/api/files/${id}/content`;
      assert.equal(await js(`${box}.querySelector('img').getAttribute('src')`),endpoint);
      const hash = await js(`(async()=>{const r=await fetch(${JSON.stringify(endpoint)},{cache:'no-store'});
        if(r.status!==200 || r.headers.get('Content-Type')!=='image/png') throw Error();
        return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',await r.arrayBuffer())),n=>n.toString(16).padStart(2,'0')).join('');})()`);
      record.downloaded.push(hash);
      assert.equal(hash,record.submitted[i]);
    }
    await screenshot('02-reopened-third');
    record.steps.push('three fresh authorized downloads match A, B, C');
    record.result = 'pass';
  }
} catch (err) {
  record.result = 'incomplete'; record.firstMismatch = stage;
  if (seed?.optionA && stage === 'choose order type and create')
    record.typeDiagnostic = await js(`({value:document.querySelector('select[aria-label="Order type"]')?.value,
      options:[...document.querySelectorAll('select[aria-label="Order type"] option')].map(e=>({value:e.value,text:e.textContent}))})`).catch(()=>null);
  // No protocol dumps, request bodies, login expressions or credentials.
  console.error(`W5 ${preflight?'preflight':'browser'} stopped: ${stage} (${err.name})`);
  if (seed?.optionA && ws && await js(`!!document.querySelector('[aria-label="Signed in as ${seed.username}"]')`).catch(()=>false))
    await screenshot('failure').catch(()=>{});
  process.exitCode = 1;
} finally {
  await stopChrome();
  await preview?.close();
  await fs.rm(tmp,{recursive:true,force:true,maxRetries:8,retryDelay:200});
  if (!preflight) {
    await fs.mkdir(evidence,{recursive:true});
    await fs.writeFile(path.join(evidence,'result.json'),JSON.stringify(record,null,2)+'\n');
  }
}
