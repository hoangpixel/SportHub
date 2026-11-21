import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server'),{MemoryRouter}=require('react-router-dom');
let server,ui,logic;
before(async()=>{server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});ui=await server.ssrLoadModule('/src/user/components/profile-season-history.jsx');logic=await server.ssrLoadModule('/src/services/profile-season.js');});
after(async()=>{await server?.close();});
const season=(id,status='CLOSED',sportId=1)=>({id,sportId,sportName:'Football',seasonNumber:id,name:`Mùa ${id}`,status,closedAt:'2026-11-19T11:50:55Z'});
const standing={userId:2,position:7,ratingPoints:47,rankTier:'IRON',rankedMatches:4,wins:2,losses:1,draws:1,nextSeasonInitialRating:23};
const finalEntry={season:season(1),dataStatus:'FINAL',final:standing,current:{...standing,ratingPoints:23}};
const render=(entry,selected)=>renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(ui.ProfileSeasonEntry,{entry,season:selected})));

test('CLOSED displays immutable 47 even if live/current Elo is 23',()=>{
  assert.equal(logic.personalStanding(finalEntry),standing);
  const html=render(finalEntry);assert.ok(html.includes('Elo cuối mùa'));assert.ok(html.includes('>47</span>'));assert.ok(html.includes('#7'));
  assert.ok(html.includes('snapshot bất biến'));assert.ok(html.includes('Elo khởi đầu mùa kế tiếp'));
});
test('missing CLOSED snapshot cannot fall back to current Elo or invent rank',()=>{
  const e={...finalEntry,dataStatus:'NO_SNAPSHOT_FOR_USER',final:null};
  assert.equal(logic.personalStanding(e),null);const html=render(e);
  assert.ok(!html.includes('#7'));assert.ok(!html.includes('>23</span>'));assert.ok(!html.includes('Thắng'));
});
for(const [status,dataStatus] of [['ACTIVE','CURRENT'],['CLOSING','PROVISIONAL_CLOSING']])test(`${status} uses season-only current contract`,()=>{
  const html=render({season:season(2,status),dataStatus,current:standing,final:{...standing,ratingPoints:999}});
  assert.ok(html.includes('Elo trong mùa'));assert.ok(html.includes('>47</span>'));assert.ok(!html.includes('999'));assert.ok(html.includes('riêng mùa đã chọn'));
});
for(const [status,dataStatus] of [['UPCOMING','SCHEDULED'],['VOIDED','VOIDED_NO_ACHIEVEMENT']])test(`${status} never invents achievement from stray current/final fields`,()=>{
  const html=render({season:season(2,status),dataStatus,current:standing,final:standing});assert.ok(!html.includes('#7'));assert.ok(!html.includes('>47</span>'));
});
test('not participating keeps selected real season and shows no made-up zero metrics',()=>{
  const html=render(null,season(3));assert.ok(html.includes('Mùa 3'));assert.ok(html.includes('Chưa có thành tích'));assert.ok(!html.includes('>0</dd>'));assert.ok(!html.includes('#7'));
});
test('default prefers server current season even when user has not participated',async()=>{
  const current=season(4,'ACTIVE');const api={current:async()=>({season:current}),mine:async()=>{throw Error('not required for season selection');}};
  assert.equal(await logic.defaultProfileSeason(api,1),current);
});
test('no current falls back to nearest personal data across history pages',async()=>{
  const calls=[];const api={current:async()=>({season:null,dataStatus:'NO_CURRENT_SEASON'}),mine:async p=>{calls.push(p);return {total:101,items:p.page===1?Array.from({length:100},(_,i)=>({season:season(102-i,'UPCOMING'),dataStatus:'SCHEDULED'})):[finalEntry]};}};
  assert.equal(await logic.defaultProfileSeason(api,1),finalEntry.season);assert.deepEqual(calls.map(p=>p.page),[1,2]);assert.ok(calls.every(p=>p.sportId===1&&p.size===100));
});
test('no personal history still permits public season selection; no seasons returns null',async()=>{
  const api={current:async()=>({season:null}),mine:async()=>({total:0,items:[]}),seasons:async()=>({items:[season(1)]})};
  assert.equal((await logic.defaultProfileSeason(api,1)).id,1);api.seasons=async()=>({items:[]});assert.equal(await logic.defaultProfileSeason(api,1),null);
});
test('sport and season switches query exact new scope and find older selected season',async()=>{
  const calls=[];const api={mine:async p=>{calls.push(p);return {total:101,items:p.page===1?[{season:season(9,'ACTIVE',p.sportId),dataStatus:'CURRENT',current:standing}]:[{...finalEntry,season:season(1,'CLOSED',p.sportId)}]};}};
  assert.equal((await logic.ownSelectedSeason(api,1,9)).season.id,9);
  assert.equal((await logic.ownSelectedSeason(api,2,1)).season.sportId,2);
  assert.deepEqual(calls.map(p=>[p.sportId,p.page]),[[1,1],[2,1],[2,2]]);
});
test('absent user entry and network errors remain distinct; ambiguous current is not guessed',async()=>{
  assert.equal(await logic.ownSelectedSeason({mine:async()=>({total:0,items:[]})},1,1),null);
  await assert.rejects(logic.ownSelectedSeason({mine:async()=>{throw Error('network');}},1,1),/network/);
  await assert.rejects(logic.defaultProfileSeason({current:async()=>({season:null,dataStatus:'AMBIGUOUS_CURRENT_SEASON'})},1),/duy nhất/);
});
test('season/sport selectors render the shared accessible combobox components',()=>{
  const html=renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(ui.SportProfileHistory,{sportId:1,sports:[{id:1,name:'Football'},{id:2,name:'Tennis'}],onSportChange:()=>{}})));
  assert.ok(html.includes('Chọn mùa giải'));assert.ok(html.includes('Môn thể thao'));assert.equal((html.match(/role="combobox"/g)||[]).length,2);
  assert.ok(!html.includes('Thứ hạng trong mùa')); // loading does not display stale metrics
});
