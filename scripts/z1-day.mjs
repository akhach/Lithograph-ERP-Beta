import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { once } from 'node:events';
import * as fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { createInterface } from 'node:readline';
import { setTimeout as delay } from 'node:timers/promises';
import { pathToFileURL } from 'node:url';

const input = createInterface({input:process.stdin})[Symbol.asyncIterator]();
const seed = JSON.parse((await input.next()).value);
assert.equal(process.env.ASPNETCORE_ENVIRONMENT,'Testing');
assert.equal(process.env.Z1_TEST_WINDOW,'reserved');
assert.match(seed.api,/^http:\/\/(?:127\.0\.0\.1|localhost|\[::1\]):\d+\/?$/);
const tmp = await fs.mkdtemp(path.join(os.tmpdir(),'z1-day-'));
const evidence = path.resolve('frontend/evidence/z1-settlements');
let chrome, closed, ws, server, origin, seq = 0, chooser, stage;
const confirmations = [];
const pending = new Map();
const q = JSON.stringify;
async function until(fn) {
  for (let i=0;i<100;i++) {
    const value = await fn();
    if (value) return value;
    await delay(80);
  }
  throw Error('Timeout: '+stage);
}
function send(method, params={}) {
  const id = ++seq;
  return new Promise((resolve,reject)=>{
    const timer=setTimeout(()=>reject(Error('Timeout: '+method+' '+stage)),12000);
    pending.set(id,m=>{
      clearTimeout(timer);
      if(m.error) reject(Error(method)); else resolve(m.result);
    });
    ws.send(q({id,method,params}));
  });
}
async function js(expression) {
  const r = await send('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true,userGesture:true});
  if (r.exceptionDetails) throw Error('Browser action failed: '+stage);
  return r.result.value;
}
async function wait(expr) { return until(()=>js(expr)); }
const text = s => wait(`document.body.innerText.includes(${q(s)})`);
const all = selector => `[...document.querySelectorAll(${q(selector)})]`;
async function click(label,partial=false) {
  stage = 'click '+label;
  await wait(`(()=>{const e=${all(partial?'[role=dialog] button':'button')}.filter(b=>b.getClientRects().length && !b.disabled && (b.textContent.trim()${partial?'.includes('+q(label)+')':'==='+q(label)} || b.ariaLabel===${q(label)})).at(-1);
    if(e){e.click();return true}})()`);
}
async function fill(label,value,scope='') {
  stage = 'fill '+label;
  await wait(`(()=>{const e=${all(scope+'label')}.filter(l=>l.getClientRects().length && l.textContent===${q(label)}).at(-1)?.control ??
    ${all(scope+'input,'+scope+'textarea')}.find(e=>e.getClientRects().length && (e.ariaLabel===${q(label)}||e.id===${q(label)}));
    if(!e || e.disabled)return false;
    Object.getOwnPropertyDescriptor(Object.getPrototypeOf(e),'value').set.call(e,${q(String(value))});
    e.dispatchEvent(new Event('input',{bubbles:true}));return true})()`);
}
async function pick(label,value) {
  stage = 'select '+label;
  await wait(`(()=>{const el=${all('[role=combobox]')}.filter(e=>document.getElementById(e.getAttribute('aria-labelledby')?.split(' ')[0])?.textContent.replace(/[\\s*]+$/,'')===${q(label)}).at(-1);
    if(el && el.getAttribute('aria-disabled')!=='true'){el.dispatchEvent(new MouseEvent('mousedown',{bubbles:true}));return true}})()`);
  stage+=' option '+value;
  await wait(`(()=>{const el=${all('[role=option]')}.find(e=>e.textContent.startsWith(${q(value)}));if(el){el.click();return true}})()`);
  await wait(`!document.querySelector('[role=listbox]:not([aria-label="Customers"])')`);
}
async function select(label,value) {
  stage = 'native '+label;
  await wait(`(()=>{const e=${all('select')}.find(e=>e.getClientRects().length && e.ariaLabel===${q(label)});
    if(!e || e.disabled || ![...e.options].some(o=>o.value===${q(value)}))return false;
    e.value=${q(value)}; e.dispatchEvent(new Event('change',{bubbles:true}));return true})()`);
}
async function lookup(kind,name) {
  await click('Choose '+kind);
  await click(name,true);
  await wait(`!document.querySelector('[role=dialog]')`);
}
async function size(width) {
  await send('Emulation.setDeviceMetricsOverride',{width,height:width===1366?768:1080,deviceScaleFactor:1,mobile:false});
}
async function shot(name) {
  if (!['supplier-payment','supplier-recovered','allocation-choices','allocation-release','restricted'].includes(name)) return;
  await delay(400);
  const width = await js('innerWidth');
  const {data} = await send('Page.captureScreenshot',{format:'png',captureBeyondViewport:false});
  await fs.writeFile(path.join(evidence,`${name}-${width}.png`),Buffer.from(data,'base64'));
}
async function go(route) {
  stage = route;
  await send('Page.navigate',{url:origin+route});
  await wait(`location.pathname===${q(route)} && document.readyState==='complete'`);
}
async function stop() {
  if (!chrome) return;
  ws?.close();
  chrome.kill();
  await closed;
}
async function login(route,worker=false) {
  await stop();
  const profile = await fs.mkdtemp(path.join(tmp,'profile-'));
  chrome = spawn(process.env.R2_CHROME ?? 'C:/Program Files/Google/Chrome/Application/chrome.exe',[
    '--headless=new','--disable-gpu','--no-first-run','--no-default-browser-check','--disable-sync',
    `--user-data-dir=${profile}`,'--remote-debugging-port=0','about:blank'],{stdio:'ignore'});
  closed = once(chrome,'exit');
  const port = await until(async()=> (await fs.readFile(path.join(profile,'DevToolsActivePort'),'utf8').catch(()=> '')).split('\n')[0]);
  const targets = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
  ws = new WebSocket(targets.find(t=>t.type==='page').webSocketDebuggerUrl);
  await once(ws,'open');
  ws.onmessage = async ({data})=>{
    const m = JSON.parse(data);
    if(m.id){pending.get(m.id)?.(m);pending.delete(m.id);}
    if(m.method==='Page.fileChooserOpened') chooser=m.params;
    if(m.method==='Fetch.requestPaused') {
      const {requestId,responseStatusCode,request} = m.params;
      confirmations.push({status:responseStatusCode, body:request.postData});
      if(responseStatusCode===200 && confirmations.length===1) {
        await send('Fetch.failRequest',{requestId,errorReason:'ConnectionClosed'});
      } else {
        await send('Fetch.continueResponse',{requestId});
      }
    }
  };
  await send('Page.enable');
  await size(worker?1366:1920);
  await go(route);
  const user=worker?'z1-worker':'director';
  await fill('login-username',user);
  await fill('login-password',worker?seed.restricted:seed.password);
  await click('Sign in');
  await wait(`!!document.querySelector('[aria-label="Signed in as ${user}"]')`);
}
const opening='/settings/business-initialization';
async function initialize() {
  await login(opening);
  await size(1366);
  await fill('Starting date','2026-10-15');
  for(const [name,ref,amount] of [['Desk','Desk count',300000],['City','Bank statement',1200000]]) {
    await click('+ Add account');
    if(name==='City') await pick('Account type','Bank');
    await fill('Account name',name);
    await fill('Statement / count reference',ref);
    await fill('Opening balance (AMD)',amount);
  }
  await click('Save draft');
  await wait(`!document.body.innerText.includes('Unsaved edits') && !!document.querySelector('[aria-current=step]')`);
  await go('/');
  await wait(`!!document.querySelector('[aria-label="Signed in as director"]')`);
  await go(opening);
  await wait(`${all('input')}.some(e=>e.value==='1200000')`);
  await shot('resumed');
  await size(1920);
  await click('2. Customers');
  const date='2026-10-10';
  async function source(ref) {
    await fill('Reference',ref);
    await fill('Historical date',date);
  }
  for(const [kind,title,ref,price,paid] of [['order','Poster','Poster',150000,100000],['project','Season launch','Season',800000,500000]]) {
    await click('+ Add sale');
    if(kind==='project') await pick('Work type','Project');
    await lookup(kind,title);
    await source(ref+' contract');
    await fill('Agreed price (AMD)',price);
    await pick('Tax treatment','Includes tax');
    await click('+ Add prior customer payment');
    await source(ref+' deposit');
    await fill('Previously paid (AMD)',paid);
  }
  async function balances(side,party,debts,advances) {
    for(const [ref,amount] of [['Prior '+side+' invoice',debts],[side+' deposit',advances]]) {
      await click('+ Add '+side+' balance');
      if(amount===advances) await pick('Balance type',side==='supplier'?'Advance paid':'Advance received');
      await lookup(side,party);
      await source(ref);
      await fill('Opening amount (AMD)',amount);
    }
  }
  await balances('customer','Poster client',90000,40000);
  await click('3. Suppliers');
  await click('+ Add purchase');
  await lookup('supplier','Board supplier');
  await fill('Invoice reference','Board invoice');
  await fill('Purchase date',date);
  await pick('Recoverable tax','Confirmed');
  for(const [key,value] of Object.entries({'Recoverable (AMD)':40000,Specifications:'Board',Quantity:100,
    'Quantity unit':'sheet','Price basis':'per sheet','Unit price (AMD)':2400,'Line total (AMD)':240000})) await fill(key,value);
  await click('+ Add cost allocation');
  await lookup('order','Poster');
  await fill('Allocated cost (AMD)',200000);
  await click('+ Add prior supplier payment');
  await source('Board paid');
  await fill('Previously paid (AMD)',150000);
  await balances('supplier','Board supplier',60000,20000);
  await click('4. Employees');
  for(const [kind,ref,amount] of [['Expense advance held','Held cash',50000],['Reimbursement owed','Travel voucher',30000],
    ['Unapplied salary advance','Wage advance',40000],['Salary arrears','September arrears',180000]]) {
    await click('+ Add employee position');
    await pick('Position',kind);
    await lookup('employee','Synthetic technician');
    await source(ref);
    if(kind==='Salary arrears') await fill('Original month','2026-09');
    await fill('Outstanding at start (AMD)',amount);
  }
  await click('5. Loans');
  for(const [ref,amount] of [['Contract A',700000],['Contract B',100000]]) {
    await click('+ Add loan');
    await fill('Lender','Synthetic lender');
    await source(ref);
    await fill('Opening principal (AMD)',amount);
  }
  await click('Save draft');
  await wait(`!document.body.innerText.includes('Unsaved edits') && !!document.querySelector('[aria-current=step]')`);
  await click('6. Review');
  await text('I checked revision 2');
  await shot('review');
  await js(`document.querySelector('input[type=checkbox]').click()`);
  await send('Fetch.enable',{patterns:[{urlPattern:'*/api/finance/opening/confirm',requestStage:'Response'}]});
  await click('Confirm opening once');
  await click('Inspect server review and history');
  await text('Revision history');
  await shot('uncertain');
  await click('Retry identical request');
  await text('Correct Desk count');
  assert.deepEqual(confirmations.map(c=>c.status),[200,200]);
  assert.ok(confirmations[0].body && confirmations[0].body===confirmations[1].body);
  await send('Fetch.disable');
}
const day='2026-10-16';
async function get(route) {
  const {status,body}=await js(`fetch(${q(route)},{cache:'no-store'}).then(async r=>({status:r.status,body:r.ok?await r.json():null}))`);
  assert.equal(status,200,route);
  return body;
}
async function settlements() {
  const r=await get('/api/finance/opening');
  const position=kind=>r.positions.find(p=>p.kind===kind);
  const supplier=position('supplierDebt');
  const bank=r.positions.find(p=>p.reference==='Bank statement').sourceId;
  assert.equal(supplier.remaining,60000);
  await go('/cash');
  await click('Independent supplier debts');
  await click('Board supplier · Prior supplier invoice · 2026-10-10');
  await text('Outstanding: 60,000 AMD');
  await select('Funding account',bank);
  await fill('Amount',30000,'[role=dialog] ');
  await fill('Business date',day,'[role=dialog] ');
  await shot('supplier-payment');
  confirmations.length=0;
  await send('Fetch.enable',{patterns:[{urlPattern:'*/api/finance/supplier-payments',requestStage:'Response'}]});
  await click('Record supplier payment');
  await click('Check whether the payment was recorded.');
  await text('Supplier payment recorded.');
  await text('Outstanding: 30,000 AMD');
  await send('Fetch.disable');
  assert.deepEqual(confirmations.map(c=>c.status),[200]);
  const posted=JSON.parse(confirmations[0].body);
  assert.equal(posted.purchaseId,supplier.sourceId);
  const recovered=await get('/api/finance/supplier-payments/recoveries/'+posted.idempotencyKey);
  assert.deepEqual([recovered.accountId,recovered.amount,recovered.remainingAmount],[bank,'30000','30000']);
  await shot('supplier-recovered');
  await click('Close');
  await wait(`!document.querySelector('[role=dialog]')`);
  await text('1,130,000 AMD');

  const customer=r.draft.sales[0].customerId;
  const path='/api/finance/receipts/obligations?customerKind=company&customerId='+customer;
  const poster=r.documents.find(d=>d.reference==='Poster contract');
  const season=r.documents.find(d=>d.reference==='Season contract');
  const debt=position('customerDebt');
  async function balances(expected) {
    const {obligations}=await get(path);
    const item=d=>obligations.find(o=>o.obligationId===d.obligationId);
    assert.equal(item(poster).remainingAmount,'50000');
    assert.equal(item(debt).remainingAmount,expected);
    assert.equal(item(season).remainingAmount,'300000');
  }
  await balances('50000');
  const orderRef=(await get('/api/work/orders/'+poster.ownerId)).referenceNumber;
  const projectRef=(await get('/api/work/projects/'+season.ownerId)).referenceNumber;
  assert.ok(orderRef && projectRef);
  const order=`Standalone order · ${orderRef} · Poster · Remaining 50,000 AMD`;
  const project=`Project · ${projectRef} · Season launch · Remaining 300,000 AMD`;
  const invoice='Independent opening debt · Prior customer invoice · Remaining ';
  await click('Transactions');
  await click('Record receipt');
  await pick('Account','City');
  await fill('Customer','Poster client');
  await click('Poster client');
  const visible=label=>wait(`${all('button')}.some(b=>b.getClientRects().length && b.textContent.trim()===${q(label)})`);
  await visible(order);
  await visible(project);
  await click(invoice+'50,000 AMD');
  await fill('Initial allocation',10000);
  await fill('Amount',20000);
  await fill('Business date',day);
  await js(`${all('label')}.find(l=>l.textContent.includes('The money was received into this account')).click()`);
  // Checking the declaration can scroll the first document out of the receipt panel.
  await js(`${all('button[aria-pressed="true"]')}.find(b=>b.textContent.startsWith(${q(invoice)})).parentElement.scrollIntoView({block:'center'})`);
  await shot('allocation-choices');
  await click('Record receipt');
  await visible(order+' · Here 0 AMD');
  await visible(project+' · Here 0 AMD');
  await balances('40000');
  async function change(action,remaining,here,amount) {
    await click(`${invoice}${remaining} AMD · Here ${here} AMD`);
    await fill('Allocation amount',amount);
    if(action==='Release') await shot('allocation-release');
    await click(action);
  }
  await change('Allocate','40,000','10,000',10000);
  await change('Release','30,000','20,000',5000);
  await change('Allocate','35,000','15,000',5000);
  await visible(invoice+'30,000 AMD · Here 20,000 AMD');
  await balances('30000');
}
async function receipt(amount) {
  await pick('Account','City');
  await fill('Receipt amount',amount);
  await fill('Allocation amount',amount);
  await fill('Business date',day);
  await js(`document.querySelector('[aria-label="Record receipt for this work"] input[type=checkbox]').click()`);
  await click('Record receipt');
  await text('Unapplied 0 AMD');
}
async function purchase(order) {
  await go('/purchasing');
  await click('Purchases');
  await click('New purchase');
  await select('Supplier',order.supplier);
  await fill('Purchase date',day);
  for(const [label,value] of Object.entries({Specifications:'Z1 paper','What the quantity measures':'sheet',
    Quantity:100,'What one unit price applies to':'per sheet','Unit price':450,'Supplier line total':45000}))
    await fill(label+' for line 1',value);
  await js(`document.querySelector('[aria-label="Paid now"]').click()`);
  await select('Funding account',order.bank);
  await fill('Payment amount',15000);
  await fill('Payment date',day);
  await click('Save');
  await click('Add allocation');
  await select('Target type for allocation 1','order');
  await select('Order for allocation 1',order.id);
  await fill('Amount for allocation 1',45000);
  await click('Save allocations');
  await wait(`!document.body.innerText.includes('This draft is not saved.')`);
  await shot('purchase');
}
async function newOrder() {
  const review=await get('/api/finance/opening');
  const bank=review.positions.find(p=>p.reference==='Bank statement').sourceId;
  await go('/orders/new');
  await fill('Order title','Z1 cards');
  await click('Choose client');
  await click('Select company New print client');
  await select('Order type',seed.type);
  await delay(400);
  await click('Create order');
  await wait(`/^\\/orders\\/[0-9a-f-]+$/.test(location.pathname) && !!document.querySelector('[data-header=order]')`);
  const route=await js('location.pathname');
  const id=route.split('/').at(-1);
  const detail=()=>get('/api/work/orders/'+id);
  const bytes=Buffer.from(await js(`(()=>{const c=document.createElement('canvas');c.width=480;c.height=240;
    const g=c.getContext('2d');g.fillStyle='#224668';g.fillRect(0,0,480,240);g.fillStyle='#faf6cd';g.font='bold 48px Arial';
    g.fillText('Z1 • CARDS',100,138);return c.toDataURL().split(',')[1]})()`),'base64');
  const file=path.join(tmp,'cards.png');
  await fs.writeFile(file,bytes);
  await send('Page.setInterceptFileChooserDialog',{enabled:true});
  await delay(500);
  const point=await js(`(()=>{const e=document.querySelector('button[aria-label="Add images"]');
    e.scrollIntoView({block:'center'});const r=e.getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2}})()`);
  for(const type of ['mousePressed','mouseReleased'])
    await send('Input.dispatchMouseEvent',{type,...point,button:'left',clickCount:1});
  stage='artwork picker';
  await send('DOM.setFileInputFiles',{backendNodeId:(await until(()=>chooser)).backendNodeId,files:[file]});
  stage='image preview';
  await wait(`document.querySelector('img[alt="Image 1 of 1"]')?.naturalWidth>0`);
  await click('Save');
  await until(async()=> (await detail()).images.length===1);
  await fill('Copies',100);
  await click('Save calculation');
  await text('Selling price, 120000 AMD');
  await pick('Tax treatment','Includes tax');
  await click('Accept as agreed price');
  const priced=await until(async()=> (await detail()).agreedPrice);
  assert.equal(priced.amount,120000);
  assert.ok(priced.history[0].calculationResultId);
  await receipt(40000);
  await purchase({id,bank,supplier:review.draft.purchases[0].purchase.supplierId});
  await go(route);
  await select('Work status','in_production');
  await click('Save');
  await until(async()=> (await detail()).workState==='in_production');
  await click('Finish work');
  await until(async()=> (await detail()).workFinishedAt);
  assert.equal((await detail()).settlementState,'outstanding');
  await receipt(80000);
  await until(async()=> (await detail()).settlementState==='settled');
  return {route,id,hash:createHash('sha256').update(bytes).digest('hex')};
}
async function loan() {
  await go('/cash');
  await click('Record a loan event');
  await pick('Event','Record loan payment already made');
  await pick('AMD account','City');
  await click('Find an opening loan');
  await pick('Payment target','Contract A');
  await fill('Business date',day);
  await fill('Total (AMD)',110000);
  await fill('Principal paid (AMD)',100000);
  await fill('Interest paid (AMD)',10000);
  await js(`document.querySelector('[role=dialog] input[type=checkbox]').click()`);
  await pick('Already recorded elsewhere?','No —');
  await click('Review loan event');
  await shot('loan');
  await click('Save reviewed event');
  await text('Loan event recorded');
  await text('Refresh confirmed detail');
  await click('Close');
  await wait(`!document.querySelector('[role=dialog]')`);
}
async function reimburse() {
  await go('/cash');
  const r=await get('/api/finance/opening');
  const source=ref=>r.positions.find(p=>p.reference===ref).sourceId;
  await click('Employees');
  await select('Expense advance',source('Held cash'));
  await select('Receiving account',source('Desk count'));
  await fill('Amount returned',5000);
  await fill('Return date',day);
  await click('Record returned cash');
  await wait(`document.querySelector('input[aria-label="Amount returned"]')?.value===''`);
  await select('Employee',r.draft.employees[0].employeeId);
  await select('Account',source('Desk count'));
  await fill('Amount',8000);
  await fill('Business date',day,'div:has(> label > input[aria-label="Amount"]) > label > ');
  await click('Issue expense advance');
  await wait(`document.querySelector('select[aria-label="Employee"]')?.value===''`);
  await select('Approved reimbursement',source('Travel voucher'));
  await select('Paying account',source('Desk count'));
  await fill('Amount paid',10000);
  await fill('Business date',day,'[aria-label="Record reimbursement already paid"] ');
  await click('Record reimbursement already paid');
  await text('Payout recorded');
  await wait(`document.querySelector('select[aria-label="Approved reimbursement"]')?.value===''`);
  await js(`document.querySelector('[aria-label="Recorded payout receipt"]').scrollIntoView({block:'center'})`);
  await shot('payout');
}
async function wages() {
  await js(`document.querySelector('a[href="/salaries"]').click()`);
  await click('View advances and applications');
  await click('Find recorded advances');
  await wait(`(()=>{const b=${all('button')}.find(e=>e.textContent.includes(' · Advance '));if(b){b.click();return true}})()`);
  await click('View eligible periods');
  await wait(`(()=>{const b=${all('button')}.find(e=>e.textContent.includes('2026-09 · Due'));if(b){b.click();return true}})()`);
  await fill('Amount to apply (AMD)',25000);
  await click('Review application');
  await click('Apply reviewed amount');
  await text('Advance application confirmed');
  await click('Back to salary periods');
  await click('Find periods');
  await wait(`(()=>{const b=${all('button')}.find(e=>e.textContent.includes('Synthetic technician · 2026-09'));if(b){b.click();return true}})()`);
  await text('Opening arrears');
  await click('View employee settlement');
  await click('Record salary payment already made');
  await pick('Funding account','Desk');
  await fill('Payment amount (AMD)',120000);
  await fill('Business date',day);
  await click('Review payment');
  await click('Record reviewed payment');
  await text('Confirmed allocation');
  await text('Movement reference:');
  await shot('salary');
  await click('Back to salary periods');
  await click('Record an advance already paid');
  await fill('Recipient name','Synthetic technician');
  await click('Find eligible employees');
  await wait(`(()=>{const b=${all('button')}.find(e=>e.textContent.startsWith('Synthetic technician'));if(b){b.click();return true}})()`);
  await click('Find funding accounts');
  await wait(`(()=>{const b=${all('button')}.find(e=>e.textContent.startsWith('Desk ·'));if(b){b.click();return true}})()`);
  await fill('Advance amount (AMD)',12000);
  await fill('Business date',day);
  await click('Review recording');
  await click('Record reviewed advance');
  await text('Advance recording confirmed');
  await click('Back to salary periods');
}
async function project() {
  const r=await get('/api/finance/opening');
  const id=r.documents.find(d=>d.reference==='Season contract').ownerId;
  const read=()=>get('/api/work/projects/'+id);
  await go('/projects/'+id);
  await text('Cannot finish: this project has unfinished orders.');
  assert.equal((await read()).unfinishedChildCount,1);
  await receipt(300000);
  await until(async()=> (await read()).settlementState==='settled');
  assert.equal((await read()).workFinishedAt,null);
  await text('Season insert');
  await js(`${all('a')}.find(a=>a.textContent==='Season insert').click()`);
  await wait(`!!document.querySelector('[data-header=order]')`);
  const child=await get('/api/work'+await js('location.pathname'));
  assert.equal(child.projectId,id);
  assert.equal(child.settlementState,'not_applicable');
  assert.ok(!child.agreedPrice && !child.receivable);
  await click('Finish work');
  await until(async()=> (await read()).finishedChildCount===1);
  await go('/projects/'+id);
  await click('Finish work');
  await until(async()=> (await read()).derivedStatus==='completed');
  await shot('project');
}
async function reopen({id,route,hash}) {
  await login(route);
  await wait(`document.querySelector('img[alt="Image 1 of 1"]')?.naturalWidth>0`);
  const detail=await get('/api/work/orders/'+id);
  assert.equal(detail.settlementState,'settled');
  assert.ok(detail.workFinishedAt);
  assert.equal(detail.images.length,1);
  const downloaded=await js(`(async()=>{const r=await fetch('/api/files/${detail.images[0].fileId}/content',{cache:'no-store'});
    if(!r.ok)throw Error();return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',await r.arrayBuffer())),n=>n.toString(16).padStart(2,'0')).join('')})()`);
  assert.equal(downloaded,hash);
  assert.equal(detail.derivedStatus,'completed');
  await shot('completed');
  await go(opening);
  await text('Correct Contract A');
  await js(`${all('button')}.find(b=>b.textContent==='Correct Prior supplier invoice').scrollIntoView({block:'center'})`);
  await shot('positions');
  const r=await get('/api/finance/opening');
  assert.equal(r.positions.find(p=>p.kind==='customerDebt').remaining,30000);
  assert.equal(r.documents.find(d=>d.reference==='Poster contract').remaining,50000);
  const amounts=async path=>(await get('/api/finance/'+path+'?page=1&pageSize=50')).items;
  assert.deepEqual((await amounts('expense-advances')).map(a=>Number(a.held)).sort((a,b)=>a-b),[8000,15000]);
  assert.deepEqual((await amounts('salary-advances')).map(a=>Number(a.unapplied)).sort((a,b)=>a-b),[12000,15000]);
  await login(route,true);
  await wait(`!!document.querySelector('[data-header=order]')`);
  const limited=await get('/api/work/orders/'+id);
  assert.ok(!limited.agreedPrice && !limited.receivable);
  for(const path of ['opening','loan-events/loans','salary-periods','accounts','supplier-payments/debts',
    'supplier-payments/debts/'+r.positions.find(p=>p.kind==='supplierDebt').sourceId,
    'receipts/obligations?customerKind=company&customerId='+r.draft.sales[0].customerId])
    assert.equal(await js(`fetch('/api/finance/${path}').then(r=>r.status)`),403);
  assert.doesNotMatch(await js('document.body.innerText'),/120,?000|Synthetic lender|September arrears/);
  await shot('restricted');
}
try {
  const deps=path.resolve(process.env.R2_NODE_MODULES??'frontend/node_modules');
  for(const file of ['index.html','package.json','src','vite.config.ts'])
    await fs.cp(path.resolve('frontend',file),path.join(tmp,file),{recursive:true});
  await fs.symlink(deps,path.join(tmp,'node_modules'),'junction');
  process.env.VITE_R2_SYNTHETIC_TESTING='true';
  process.env.LITHOGRAPH_API_PROXY=seed.api;
  const vite=await import(pathToFileURL(path.join(deps,'vite/dist/node/index.js')));
  server=await vite.createServer({root:tmp,configLoader:'runner',cacheDir:path.join(tmp,'.vite'),logLevel:'silent',
    server:{host:'127.0.0.1',port:0,strictPort:false,watch:null}});
  await server.listen();
  origin=`http://127.0.0.1:${server.httpServer.address().port}`;
  await fs.mkdir(evidence,{recursive:true});
  await initialize();
  console.log('confirmed');
  assert.equal((await input.next()).value,'continue');
  await settlements();
  const order=await newOrder();
  await loan();
  await reimburse();
  await wages();
  await project();
  await reopen(order);
  await fs.copyFile(path.join(tmp,'cards.png'),path.join(evidence,'cards.png'));
  await fs.writeFile(path.join(evidence,'artwork.sha256'),order.hash+'  cards.png\n');
} catch(e) {
  // No protocol messages, request bodies, login expressions or credentials.
  console.log('failed at '+stage);
  throw e;
} finally {
  await stop();
  await server?.close();
  await fs.unlink(path.join(tmp,'node_modules')).catch(()=>{});
  await fs.rm(tmp,{recursive:true,force:true,maxRetries:5});
}
console.log('verified');
