'use strict';
const assert=require('node:assert/strict');
const createPetWindow=require('../src/pet-pip.js');
const {getEventListeners}=require('node:events');
class PiP extends EventTarget {
  closed=false;
  close() {
    assert.equal(this.closed,false,'no repeated close');
    this.closed=true;
    this.dispatchEvent(new Event('pagehide'));
  }
}
function defer() {
  let resolve,reject;
  const ready=new Promise((res,rej)=>{resolve=res;reject=rej;});
  return {ready,resolve,reject};
}
async function run(){
  let now=100000;
  const timers=new Map();
  globalThis.setTimeout=(fn,ms)=>{timers.set(fn,now+ms);return fn;};
  globalThis.clearTimeout=fn=>timers.delete(fn);
  Date.now=()=>now;
  function advance(ms) {
    now+=ms;
    for(const [fn,deadline] of timers)if(deadline<=now){timers.delete(fn);fn();}
  }
  const host=globalThis.window=new EventTarget();
  host.top=host;
  host.isSecureContext=true;
  const log=[],errors=[],requests=[];
  let failMount=false;
  const pet=createPetWindow({
    mount(win) {
      if(failMount)throw Error('Mount failed');
      log.push(win);
      return ()=>log.push('disposed');
    },
    onError(message){errors.push(message);},
    onChange(value){log.push(value);}
  });
  const api={requestWindow(dimensions) {
    assert.deepEqual(dimensions,{width:335,height:195});
    const r=defer();requests.push(r);
    return r.ready;
  }};
  assert.equal(pet.available(),false);
  await pet.toggle();
  assert.match(errors.pop(),/网页内/);
  host.documentPictureInPicture=api;
  host.isSecureContext=false;
  assert.equal(pet.available(),false);
  host.isSecureContext=true;
  host.top={};
  assert.equal(pet.available(),false);
  host.top=host;
  assert.equal(pet.available(),true);
  assert.equal(requests.length,0);
  assert.equal(pet.isOpen(),false);

  let pending=pet.toggle();
  assert.equal(requests.length,1,'same click, before any await');
  const first=new PiP();
  requests.pop().resolve(first);await pending;
  assert.equal(pet.isOpen(),true);
  await pet.toggle();
  assert.equal(pet.isOpen(),false);
  assert.ok(first.closed);
  pet.close();
  assert.deepEqual(log.splice(0),[first,true,'disposed',false]);
  assert.equal(getEventListeners(first,'pagehide').length,0);

  // Closing during the browser prompt must never mount a late result.
  const stale=pet.toggle(),early=requests.pop();
  await pet.toggle();
  const late=new PiP(),fresh=new PiP();
  pending=pet.toggle();requests.pop().resolve(fresh);await pending;
  early.resolve(late);await stale;
  assert.ok(late.closed && !fresh.closed && pet.isOpen());
  first.dispatchEvent(new Event('pagehide'));
  assert.equal(pet.isOpen(),true);
  advance(2000);
  fresh.close();
  assert.equal(pet.isOpen(),false);
  assert.deepEqual(log.splice(0),[fresh,true,'disposed',false]);

  pending=pet.toggle();
  host.dispatchEvent(new Event('pagehide'));
  requests.pop().reject(Error('cancelled by navigation'));
  await pending;
  assert.equal(errors.length,0);
  const parentClosed=new PiP();
  pending=pet.toggle();requests.pop().resolve(parentClosed);await pending;
  host.dispatchEvent(new Event('pagehide'));
  assert.ok(parentClosed.closed);
  assert.deepEqual(log.splice(0),[parentClosed,true,'disposed',false]);
  assert.equal(errors.length,0,'normal and requested closures are silent');
  assert.equal(timers.size,0);

  const alreadyClosed=new PiP();
  alreadyClosed.closed=true;
  for(const result of [alreadyClosed,null]) {
    pending=pet.toggle();requests.pop().resolve(result);await pending;
    assert.match(errors.pop(),/未能打开.*Edge.*Chrome.*本地/);
    assert.equal(pet.isOpen(),false);
    assert.equal(timers.size,0);
  }
  for(const viaEvent of [true,false]) {
    const transient=new PiP();
    pending=pet.toggle();requests.pop().resolve(transient);await pending;
    if(viaEvent)transient.close();
    else transient.closed=true;
    advance(1800);
    assert.match(errors.pop(),/关闭.*Edge.*Chrome/);
    assert.equal(errors.length,0);
    assert.equal(timers.size,0);
    assert.equal(pet.isOpen(),false);
    assert.deepEqual(log.splice(0),[transient,true,'disposed',false]);
  }
  const used=new PiP();
  pending=pet.toggle();requests.pop().resolve(used);await pending;
  used.dispatchEvent(new Event('pointerdown'));used.close();
  assert.equal(errors.length,0);
  assert.equal(getEventListeners(used,'keydown').length,0);
  assert.deepEqual(log.splice(0),[used,true,'disposed',false]);
  const timeout=pet.toggle(),abandoned=requests.pop();
  advance(9000);
  await timeout;
  assert.match(errors.pop(),/超时.*Edge.*Chrome/);
  assert.equal(timers.size,0);
  const retry=new PiP(),staleWindow=new PiP();
  pending=pet.toggle();requests.pop().resolve(retry);await pending;
  abandoned.resolve(staleWindow);await Promise.resolve();
  assert.ok(staleWindow.closed && pet.isOpen());
  pet.close();
  assert.equal(errors.length,0);
  assert.deepEqual(log.splice(0),[retry,true,'disposed',false]);

  for (const [name,pattern] of [['NotAllowedError',/未允许/],['NotSupportedError',/停用/],['Other',/暂时/]]) {
    pending=pet.toggle();requests.pop().reject({name});await pending;
    assert.match(errors.pop(),pattern);
    assert.equal(pet.isOpen(),false);
  }
  failMount=true;
  const broken=new PiP();
  pending=pet.toggle();requests.pop().resolve(broken);await pending;
  assert.ok(broken.closed);
  assert.match(errors.pop(),/暂时/);
  host.documentPictureInPicture={requestWindow(){throw {name:'NotAllowedError'};}};
  await pet.toggle();
  assert.match(errors.pop(),/未允许/);
  assert.deepEqual(log,[]);
  assert.equal(getEventListeners(host,'pagehide').length,0);
  assert.equal(timers.size,0);
  assert.equal(requests.length,0);
  console.log('PASS: pet PiP availability, activation, cancellation, stale results, early close, timeout, retry, native close, pagehide, errors and cleanup.');
}
const original={setTimeout,clearTimeout,now:Date.now};
run().catch(error=>{console.error(error);process.exitCode=1;}).finally(()=>{
  globalThis.setTimeout=original.setTimeout;
  globalThis.clearTimeout=original.clearTimeout;
  Date.now=original.now;
  delete globalThis.window;
});
