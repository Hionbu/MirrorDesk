'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const {SessionHub, project, navigate} = require('../src/sessions.js');
const checks = {mockPair:true, mockAssist:true};

function setup(n=4) {
  const feeds = [];
  const hub = new SessionHub({
    open(meta, callbacks) {
      const feed = {...meta,...callbacks, closed:0};
      feeds.push(feed);
      return () => {feed.closed++;};
    }
  });
  for (let i=0; i<n; i++) {
    const id = hub.add('same name');
    hub.connect(id);
  }
  const start = (id=hub.selected) => hub.startPreview(id,hub.read(id).epoch,checks);
  return {hub, feeds, start};
}

test('independent identities, first picture commits online, duplicate open refused', () => {
  const {hub,feeds} = setup();
  assert.equal(hub.connect(1),false);
  assert.equal(feeds.length,4);
  feeds[2].frame({scene:'C'});
  assert.deepEqual(hub.list().map(s=>s.state),['connecting','connecting','online','connecting']);
  assert.equal(hub.selected,1);
  assert.throws(()=>hub.select(77),RangeError);
  assert.throws(()=>{hub.read(1).state='online';}, TypeError);
});

test('each subsequent picture notifies only its own card',()=>{
  const {hub,feeds}=setup();
  const ids=[];
  const unsub=hub.subscribe(id=>ids.push(id));
  feeds[1].frame({});
  feeds[1].frame({});
  feeds[3].frame({});
  feeds[3].frame({});
  unsub();
  feeds[1].frame({});
  assert.deepEqual(ids,[null,2,null,4]);
});

test('both mock prerequisites, current selection and fresh connection required',()=>{
  const {hub,feeds,start}=setup();
  assert.equal(start(),null);
  feeds[0].frame({});
  feeds[1].frame({});
  for (const opts of [undefined, {}, {mockPair:true},{mockAssist:true},{mockPair:1,mockAssist:true}])
    assert.equal(hub.startPreview(1,1,opts),null);
  assert.equal(hub.startPreview(1,0,checks),null);
  assert.equal(start(2),null);
  const first=start();
  assert.ok(hub.accepts(first));
  assert.equal(start(),null);
  assert.equal(hub.accepts({...first}),false);
});

test('stopping and switching never transfer control, even to a device with the same name',()=>{
  const {hub,feeds,start}=setup();
  feeds.forEach(f=>f.frame({}));
  const old = start();
  hub.select(2);
  assert.equal(hub.active,null);
  assert.ok(!hub.accepts(old));
  const next = start();
  assert.equal(hub.active,2);
  hub.stop();
  hub.stop();
  assert.equal(hub.active,null);
  assert.ok(start());
  assert.equal(hub.accepts(next),false);
});

test('only loss of selected device stops preview, stale callbacks cannot revive or drop a new connection',()=>{
  const {hub,feeds,start}=setup();
  feeds.forEach(f=>f.frame({}));
  const old=start();
  feeds[3].lost();
  assert.ok(hub.accepts(old));
  feeds[0].lost();
  assert.equal(hub.active,null);
  assert.equal(hub.read(1).frame,null);
  assert.equal(feeds[0].closed,1);
  hub.connect(1);
  feeds[0].frame({scene:'old'});
  assert.equal(hub.read(1).state,'connecting');
  feeds[4].frame({scene:'new'});
  feeds[0].lost();
  assert.equal(hub.read(1).frame.scene,'new');
  assert.equal(hub.active,null);
  assert.equal(hub.startPreview(1,1,checks),null);
  assert.ok(start());
  assert.equal(hub.accepts(old),false);
});

test('cancel during connection, remove and add a fifth device without reusing session IDs',()=>{
  const {hub,feeds}=setup();
  hub.disconnect(1);
  hub.remove(1);
  assert.equal(hub.selected,null);
  assert.equal(hub.add('new'),5);
  feeds[0].frame({});
  feeds[0].lost();
  assert.equal(feeds[0].closed,1);
  assert.equal(hub.read(5).state,'offline');
  assert.deepEqual(hub.list().map(s=>s.id),[2,3,4,5]);
});

test('synchronous loss during open closes exactly once',()=>{
  let closes=0;
  const hub = new SessionHub({open(_,sink) {
    sink.frame({});
    sink.lost();
    return ()=>{closes++;sink.frame({});};
  }});
  hub.connect(hub.add('device'));
  assert.equal(closes,1);
  assert.equal(hub.read(1).frame,null);
  assert.equal(hub.read(1).state,'offline');
});

test('source errors fail closed without granting or retaining control',()=>{
  const hub = new SessionHub({open({id},sink) {
    if (id===1) throw Error('failed');
    sink.frame({});
    return ()=>{throw Error('cleanup failed');};
  }});
  hub.connect(hub.add('A'));
  hub.connect(hub.add('B'));
  hub.select(2);
  assert.ok(hub.startPreview(2,1,checks));
  hub.disconnect(2);
  assert.equal(hub.active,null);
  assert.deepEqual(hub.list().map(s=>s.state),['offline','offline']);
});

test('portrait and landscape projection reject black bars and degenerate rectangles',()=>{
  const r={left:10,top:20,width:200,height:200};
  assert.deepEqual(project(r,.5,110,120),{x:.5,y:.5});
  assert.deepEqual(project(r,.5,60,20),{x:0,y:0});
  assert.deepEqual(project(r,2,210,170),{x:1,y:1});
  assert.equal(project(r,.5,59,120),null);
  assert.equal(project(r,2,110,69),null);
  assert.equal(project(r,0,110,120),null);
  assert.equal(project(r,1,NaN,120),null);
});

test('keyboard preview clamps to bounds and ignores text',()=>{
  const point={x:1,y:0};
  for(const k of ['ArrowUp','ArrowRight','Enter']) assert.deepEqual(navigate(point,k),point);
  for(const k of ['q','Shift','Backspace','Escape','constructor']) assert.equal(navigate(point,k),null);
  assert.ok(navigate(point,'ArrowDown').y>0);
  assert.ok(navigate(point,'ArrowLeft').x<1);
});
