import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server'),{MemoryRouter}=require('react-router-dom');
let server,logic,ui,picker,matches;
before(async()=>{server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});logic=await server.ssrLoadModule('/src/services/profile-season.js');ui=await server.ssrLoadModule('/src/user/pages/profile-history.jsx');picker=await server.ssrLoadModule('/src/components/shared/sport-picker.jsx');matches=await server.ssrLoadModule('/src/user/components/personal-match-history.jsx');});
after(async()=>{await server?.close();});
const entry=(id,sportId,rating)=>({season:{id,sportId,sportName:`Môn ${sportId}`,name:`Mùa ${id}`,seasonNumber:id,status:'CLOSED'},dataStatus:'FINAL',final:{position:2,ratingPoints:rating,rankTier:'IRON',rankedMatches:1,wins:1,losses:0,draws:0}});
const render=(C,props)=>renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(C,props)));
test('all sports reads real personal history without sportId zero or NaN and preserves individual Elo',async()=>{
  const calls=[],entries=[entry(1,1,47),entry(2,2,600)];
  const api={mine:async params=>{calls.push(params);return {total:2,items:entries};}};
  const all=await logic.participatingSeasons(api,'');assert.deepEqual(all,entries);assert.ok(!Object.hasOwn(calls[0],'sportId'));
  const html=render(ui.SeasonHistoryTable,{entries:all,page:1,onPage(){},onDetail(){}});
  assert.ok(html.includes('>47</span>'));assert.ok(html.includes('>600</span>'));assert.ok(!html.includes('647'));
  assert.equal((await logic.participatingSeasons(api,'2'))[0],entries[1]);
  assert.deepEqual(await logic.participatingSeasons(api,'3'),[]);
});
test('all-sport season selection searches and paginates only verified own seasons',async()=>{
  const entries=[entry(1,1,47),entry(2,2,600),{...entry(3,3,0),dataStatus:'NO_SNAPSHOT_FOR_USER',final:null}];
  const api={mine:async()=>({total:entries.length,items:entries})};
  const result=await logic.personalSeasonOptions(api,{page:2,size:1});assert.equal(result.total,2);assert.equal(result.items[0].sportId,2);
  assert.equal((await logic.personalSeasonOptions(api,{search:'2'})).items[0].id,2);
  assert.equal((await logic.ownSelectedSeason(api,'',2)).season.sportId,2);
  assert.equal(await logic.ownSelectedSeason(api,1,2),null);
});
test('even a one-sport account gets a real sport combobox with all-sports default',()=>{
  const html=render(picker.SportPicker,{sports:[{id:1,name:'API sport name'}],includeAll:true,label:'Chọn môn thể thao',onChange(){}});
  assert.ok(html.includes('class="sporthub-select2'));assert.ok(html.includes('Chọn môn thể thao'));assert.ok(html.includes('Tất cả môn thể thao'));
  const history=render(ui.SportAccountHistory,{mode:'matches',sportId:'',sports:[{id:1,name:'API sport name'}],onSportChange(){}});
  assert.equal((history.match(/class="sporthub-select2\b/g)||[]).length,3);assert.ok(history.includes('Kết quả trận đấu'));assert.ok(!history.includes('Elo mùa'));
});
test('each match identifies its real sport independently of other match receipts',()=>{
  const items=[{matchId:1,sportId:1,rankSeasonId:11},{matchId:2,sportId:2,rankSeasonId:12}];
  const html=render(matches.MatchHistoryTable,{items,sports:[{id:1,name:'Môn API A'},{id:2,name:'Môn API B'}]});
  assert.ok(html.includes('Môn API A · Mùa #11'));assert.ok(html.includes('Môn API B · Mùa #12'));
});
