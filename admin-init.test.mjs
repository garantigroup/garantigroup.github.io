import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import vm from 'node:vm';
const source=await readFile(new URL('./upgrade.js',import.meta.url),'utf8');
test('admin page initializes with Worker config and wires all controls before login',()=>{
 const elements=new Map(['#login','#admin-status','#save-content','#save-projects','#add-project','#refresh-orders','#logout'].map(id=>[id,{}]));
 const document={querySelector:s=>elements.get(s)||null};
 vm.runInNewContext(source,{window:{GG_CONFIG:{apiBase:'https://garanti-api.sulikoananidze999.workers.dev'}},document,sessionStorage:{getItem:()=>null,removeItem(){}},location:{reload(){}},AbortSignal},{filename:'upgrade.js'});
 assert.equal(elements.get('#admin-status').textContent,undefined);
 assert.equal(typeof elements.get('#login').onsubmit,'function');
 assert.equal(typeof elements.get('#save-content').onclick,'function');
 assert.equal(typeof elements.get('#refresh-orders').onclick,'function');
});
