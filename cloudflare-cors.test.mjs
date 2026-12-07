import test from 'node:test';
import assert from 'node:assert/strict';
import worker from './ai-worker/worker.js';
for (const origin of ['https://teslamap.github.io','https://garantigroup.github.io','https://garanti-group.pages.dev','https://untrusted.example']) {
 test('CORS '+origin,async()=>{
  for(const method of ['OPTIONS','GET']){
   const response=await worker.fetch(new Request('https://example.test/health',{method,headers:{Origin:origin}}),{});
   const allowed=!origin.includes('untrusted');
   assert.equal(response.status,allowed?(method==='OPTIONS'?204:200):403);
   assert.equal(response.headers.get('Access-Control-Allow-Origin'),allowed?origin:null);
  }
 });
}
