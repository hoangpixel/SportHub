import test from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
test('Admin presentation preserves versions and fails closed for unknown states',async()=>{
  const server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});
  try{const c=await server.ssrLoadModule('/src/services/season-admin-copy.js');assert.equal(c.versionText(3),'Bản số 3');assert.equal(c.versionText(null),'Chưa xác định');assert.equal(c.sourceText('MANUAL'),'Thủ công');assert.equal(c.sourceText('SCHEDULER'),'Hệ thống');assert.ok(c.statusText('OTHER').includes('Chưa xác định'));assert.ok(c.finalizeNotice.includes('Trang chi tiết cho biết điều kiện chốt mùa'));assert.ok(!c.adminError({response:{status:409,data:{message:'raw backend'}}}).includes('raw backend'));}finally{await server.close();}
});
