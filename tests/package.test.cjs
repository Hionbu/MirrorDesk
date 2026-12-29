'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const read = file => fs.readFileSync(path.join(__dirname,'..',file),'utf8');

test('offline UI references only files included in the Windows resource list',()=>{
  const page=read('index.html');
  const host=read('windows/Program.cs');
  const files=[...page.matchAll(/(?:src|href)="([^"]+)"/g)].map(m=>m[1]);
  assert.deepEqual(files,['src/style.css','src/sessions.js','src/mock.js','src/art.js','src/ui.js']);
  for(const file of ['index.html',...files]) {
    assert.ok(read(file).length>0);
    assert.ok(host.includes('"'+file+'"'));
  }
  assert.ok(page.includes("connect-src 'none'"));
});

test('single-file desktop publish and embedded assets are configured',()=>{
  const project=read('windows/MirrorDesk.csproj');
  for (const option of ['SelfContained','PublishSingleFile','IncludeNativeLibrariesForSelfExtract'])
    assert.ok(project.includes('<'+option+'>true</'+option+'>'));
  for (const path of ['../index.html','../src/*.js','../src/*.css'])
    assert.ok(project.includes(path));
});
