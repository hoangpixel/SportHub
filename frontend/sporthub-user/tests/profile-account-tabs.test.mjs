import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server'),{MemoryRouter}=require('react-router-dom');
let server,ui,sidebar,logic,shared;
before(async()=>{
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});
  ui=await server.ssrLoadModule('/src/user/pages/profile-history.jsx');
  ({ProfileSidebar:sidebar}=await server.ssrLoadModule('/src/user/pages/profile.jsx'));
  logic=await server.ssrLoadModule('/src/services/profile-season.js');
  shared=await server.ssrLoadModule('/src/components/shared/season-ui.jsx');
});
after(async()=>{await server?.close();});
const render=(Component,props)=>renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(Component,props)));
const entry=id=>({season:{id,sportId:1,sportName:'Football',name:`Mùa ${id}`,status:'CLOSED'},dataStatus:'FINAL',final:{position:2,ratingPoints:47,rankTier:'IRON',rankedMatches:7,wins:3,losses:2,draws:2},current:{ratingPoints:23}});

test('account sidebar has seven ordered destinations and one accessible active page',()=>{
  for(const activeTab of ['profile','matches','seasons','password','bookings','teams']){
    const html=render(sidebar,{activeTab});
    let previous=-1;
    for(const label of ['Hồ sơ cá nhân','Lịch sử thi đấu','Lịch sử mùa giải','Đổi mật khẩu','Lịch đặt của tôi','Đội của tôi','Đăng xuất']){const next=html.indexOf(label);assert.ok(next>previous);previous=next;}
    assert.equal((html.match(/aria-current="page"/g)||[]).length,1);
    for(const route of ['/profile/matches','/profile/seasons','/change-password','/my-bookings','/my-teams'])assert.ok(html.includes(`href="${route}"`));
  }
});
test('season table uses immutable snapshots, separate position/tier and valid win rate',()=>{
  const html=render(ui.SeasonHistoryTable,{entries:[entry(1)],page:1,onPage(){},onDetail(){}});
  assert.ok(html.includes('>47</span>'));assert.ok(!html.includes('>23</span>'));
  for(const label of ['#2','42,9%','Thành tích cuối mùa','Xem chi tiết Mùa 1'])assert.ok(html.includes(label),label);
  const missing=entry(2);missing.final=null;missing.dataStatus='NO_SNAPSHOT_FOR_USER';
  const absent=render(ui.SeasonHistoryTable,{entries:[missing],page:1,onPage(){},onDetail(){}});
  assert.ok(!absent.includes('>23</span>'));assert.ok(absent.includes('Chưa xếp hạng'));
});
test('season pagination renders only the requested page and keeps missing data distinct',()=>{
  const entries=Array.from({length:11},(_,i)=>entry(i+1));
  const first=render(ui.SeasonHistoryTable,{entries,page:1,onPage(){},onDetail(){}});
  const last=render(ui.SeasonHistoryTable,{entries,page:2,onPage(){},onDetail(){}});
  assert.ok(first.includes('Mùa 10'));assert.ok(!first.includes('Mùa 11'));
  assert.ok(last.includes('Mùa 11'));assert.ok(!last.includes('Mùa 10'));assert.ok(last.includes('Trang 2 / 2'));
  const empty=render(ui.SeasonHistoryTable,{entries:[],page:1,onPage(){},onDetail(){}});
  assert.ok(empty.includes('Chưa có thành tích mùa giải phù hợp'));
});
test('participation reads all server pages, excludes unverified and other-sport seasons',async()=>{
  const calls=[];
  const result=await logic.participatingSeasons({mine:async p=>{calls.push(p);return {total:101,items:p.page===1?[entry(1),{...entry(2),dataStatus:'NO_SNAPSHOT_FOR_USER',final:null},{...entry(3),season:{...entry(3).season,sportId:2}}]:[entry(4)]};}},1);
  assert.deepEqual(result.map(e=>e.season.id),[1,4]);assert.deepEqual(calls.map(p=>p.page),[1,2]);assert.ok(calls.every(p=>p.sportId===1&&p.size===100));
  await assert.rejects(logic.participatingSeasons({mine:async()=>{throw Error('offline');}},1),/offline/);
});
test('win rate refuses absent, inconsistent, zero or invalid counters',()=>{
  for(const s of [null,{}, {rankedMatches:0,wins:0,losses:0,draws:0},{rankedMatches:2,wins:3,losses:0,draws:0},{rankedMatches:2,wins:1,losses:null,draws:1}])assert.equal(logic.seasonWinRate(s),'—');
});
test('ranked match summary remains snapshot-based and separate from per-match evidence',()=>{
  const html=render(ui.MatchHistorySummary,{entry:entry(1)});
  for(const term of ['snapshot bất biến','>47</dd>','không thay đổi theo bộ lọc'])assert.ok(html.includes(term),term);
  assert.ok(!html.includes('<table'));assert.ok(!html.includes('+16'));assert.ok(!html.includes('>23</dd>'));
  assert.ok(!render(ui.MatchHistorySummary,{}).includes('>0</dd>'));
});
test('sport/season selection uses shared comboboxes and keeps loading free from stale achievements',()=>{
  for(const mode of ['seasons','matches']){
    const html=render(ui.SportAccountHistory,{sportId:1,sports:[{id:1,name:'Football'},{id:2,name:'Tennis'}],mode,onSportChange(){}});
    assert.equal((html.match(/class="sporthub-select2\b/g)||[]).length,mode==='matches'?3:2);
    assert.ok(html.includes('Đang tải'));assert.ok(!html.includes('>47</span>'));
  }
});
test('read errors expose accessible retry and loading exposes status',()=>{
  const loading=render(shared.ReadState,{loading:true});assert.ok(loading.includes('role="status"'));
  const error=render(shared.ReadState,{error:new Error('timeout'),retry(){}});assert.ok(error.includes('role="alert"'));assert.ok(error.includes('Thử lại'));
});
