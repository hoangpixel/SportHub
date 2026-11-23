import test from 'node:test';
import assert from 'node:assert/strict';
import {previewFixture} from './rank-seasons.preview-fixture.mjs';
test('shared visual preview returns the preview contract for lifecycle states',()=>{
  for(const status of ['UPCOMING','ACTIVE','CLOSING','CLOSED','VOIDED']){
    const p=previewFixture({id:8,sportId:5,name:'Synthetic',status,version:3},new URLSearchParams());
    assert.equal(p.seasonId,8);assert.equal(p.status,status);assert.equal(p.season,undefined);
    assert.equal(p.candidateGatePassed,false);assert.equal(p.productionFinalizeEnabled,false);assert.deepEqual(p.items,[]);
    assert.equal(p.expectedSnapshotCount,null);assert.equal(p.evidenceFingerprint.length,64);
  }
});
test('shared visual preview respects backend pagination bounds',()=>{
  for(const q of ['page=0','size=101','page=1.5','size=-1'])assert.equal(previewFixture({},new URLSearchParams(q)),null);
  assert.equal(previewFixture({},new URLSearchParams('page=2&size=20')).page,2);
});
