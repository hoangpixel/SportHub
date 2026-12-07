import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {readFileSync} from 'node:fs';
import path from 'node:path';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server'),{MemoryRouter}=require('react-router-dom');
let server,assets,ui,profile,history,matches,client,service,standings;
before(async()=>{
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});
  assets=await server.ssrLoadModule('/src/services/rank-assets.js');ui=await server.ssrLoadModule('/src/components/shared/rank-emblem.jsx');profile=await server.ssrLoadModule('/src/user/components/profile-rank-summary.jsx');history=await server.ssrLoadModule('/src/user/components/profile-season-history.jsx');matches=await server.ssrLoadModule('/src/user/components/personal-match-history.jsx');
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));({userService:service}=await server.ssrLoadModule('/src/services/userService.js'));
  ({Standings:standings}=await server.ssrLoadModule('/src/components/shared/season-ui.jsx'));
});
after(async()=>{await server?.close();});
const render=(C,props)=>renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(C,props)));
const expected={IRON:['sat','Sắt'],BRONZE:['dong','Đồng'],SILVER:['bac','Bạc'],GOLD:['vang','Vàng'],PLATINUM:['bachkim','Bạch kim'],EMERALD:['lucbao','Lục bảo'],DIAMOND:['kimcuong','Kim cương'],MASTER:['caothu','Cao thủ'],GRANDMASTER:['daicaothu','Đại cao thủ'],CHALLENGER:['thachdau','Thách đấu']};
test('all ten real PNGs map to exact backend tiers and Vietnamese names with valid asset paths',()=>{
  assert.equal(Object.keys(assets.rankAssets).length,10);
  for(const [tier,[file,label]] of Object.entries(expected)){
    const a=assets.getRankAsset(tier);assert.equal(a.label,label);assert.ok(a.src.endsWith(`/ranks/${file}.png`));
    const bytes=readFileSync(path.resolve(`src/assets/ranks/${file}.png`));assert.equal(bytes.subarray(1,4).toString(),'PNG');assert.ok(bytes.readUInt32BE(16)>0&&bytes.readUInt32BE(20)>0);
    const style=assets.rankImageStyle(tier,88);assert.ok(Math.abs(style.width/style.height-bytes.readUInt32BE(16)/bytes.readUInt32BE(20))<1e-10,'Display must preserve the original PNG aspect ratio');
    const html=render(ui.RankEmblem,{tier,size:'hero'});assert.ok(html.includes(`aria-label="Bậc ${label}"`));assert.ok(html.includes('width="88"'));assert.ok(html.includes('object-contain'));assert.ok(html.includes('decoding="async"'));
  }
});
test('invalid tiers render a neutral fallback without invented emblem URLs',()=>{
  for(const tier of [null,undefined,'UNKNOWN','__proto__','toString']){const html=render(ui.RankEmblem,{tier});assert.equal(assets.getRankAsset(tier).src,null);assert.ok(!html.includes('<img'));assert.ok(html.includes('Bậc Chưa xác định'));}
});
test('live profile displays 23 from live rank and exposes no historical 47',()=>{
  const html=render(profile.ProfileRankView,{ranks:[{sportId:1,ratingPoints:23,rankTier:'IRON'}],sports:[{id:1,name:'Football'}]});
  assert.ok(html.includes('>23</span>'));assert.ok(!html.includes('>47</span>'));assert.ok(html.includes('/sat.png'));assert.ok(html.includes('Football'));assert.ok(html.includes('class="sporthub-select2'));
});
test('restored profile rank keeps the original card and shared preview trigger',()=>{
  const html=render(profile.ProfileRankView,{ranks:[{sportId:6,ratingPoints:-17,rankTier:'IRON'}],sports:[{id:6,name:'Pickleball'}]});
  assert.ok(html.includes('Xếp hạng hiện tại'));assert.ok(html.includes('>-17</span>'));assert.ok(html.includes('Pickleball'));
  assert.equal((html.match(/<img /g)||[]).length,1);assert.ok(html.includes('width="88"'));assert.ok(html.includes('aria-haspopup="dialog"'));assert.ok(html.includes('Bậc Sắt'));
});
test('no live rank never becomes zero Elo and loading/error stay distinct',()=>{
  const empty=render(profile.ProfileRankView,{});assert.ok(empty.includes('Chưa có xếp hạng'));assert.ok(!empty.includes('>0</span>'));
  assert.ok(render(profile.ProfileRankView,{loading:true}).includes('Đang tải xếp hạng hiện tại'));
  const error=render(profile.ProfileRankView,{error:new Error('offline'),retry(){}});assert.ok(error.includes('role="alert"'));assert.ok(error.includes('Thử lại'));assert.ok(!error.includes('Chưa có xếp hạng'));
});
test('multiple sports offer a current-rank selector and never add their Elo',()=>{
  const html=render(profile.ProfileRankView,{ranks:[{sportId:1,ratingPoints:23,rankTier:'IRON'},{sportId:2,ratingPoints:600,rankTier:'DIAMOND'}],sports:[{id:1,name:'Football'},{id:2,name:'Môn API'}]});
  assert.ok(html.includes('Môn xếp hạng hiện tại'));assert.ok(html.includes('class="sporthub-select2'));assert.ok(html.includes('>23</span>'));assert.ok(!html.includes('623'));
});
test('an available sport without its own rank does not borrow another sport Elo or IRON logo',()=>{
  const html=render(profile.ProfileRankView,{ranks:[{sportId:2,ratingPoints:23,rankTier:'IRON'}],sports:[{id:1,name:'Môn chưa tham gia'}]});
  assert.ok(html.includes('Môn chưa tham gia'));assert.ok(html.includes('Chưa có xếp hạng'));assert.ok(!html.includes('/sat.png'));assert.ok(!html.includes('>23</span>'));assert.ok(!html.includes('>0</span>'));
});
test('my-teams full-width rank uses one enlarged emblem and all four real API statistics',()=>{
  const html=render(profile.ProfileRankView,{variant:'team',ranks:[{sportId:1,ratingPoints:247,rankTier:'SILVER',rankedMatches:19,wins:11,losses:5,draws:3}],sports:[{id:1,name:'Football'}]});
  assert.ok(html.includes('Xếp hạng cá nhân'));assert.ok(html.includes('Theo dõi thành tích thi đấu của bạn'));
  assert.equal((html.match(/<img /g)||[]).length,1);assert.ok(html.includes('width="88"'));assert.ok(html.includes('Bạc'));assert.ok(html.includes('>247</span>'));
  for(const [label,value] of [['Trận đấu',19],['Thắng',11],['Thua',5],['Hòa',3]])assert.match(html,new RegExp(`<dt[^>]*>${label}</dt><dd[^>]*>${value}</dd>`));
  assert.ok(!html.includes('max-w-[560px]'));assert.ok(!html.includes('mx-auto'));assert.ok(html.includes('scale-125'));assert.ok(html.includes('size-28'));
  assert.ok(html.includes('lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]'));assert.ok(html.includes('sm:text-5xl'));assert.ok(html.includes('sm:text-3xl'));
  assert.ok(html.includes('grid-cols-4'));assert.ok(html.includes('class="sporthub-select2'));assert.ok(html.includes('h-11'));
  assert.ok(html.indexOf('<footer')>html.indexOf('</dl>'));assert.ok(html.includes('href="/profile/seasons"'));assert.ok(html.includes('lucide-arrow-right'));
});
test('my-teams rank keeps zero statistics real and never fabricates missing values',()=>{
  const props={variant:'team',sports:[{id:1,name:'Tennis'}]};
  const zeros=render(profile.ProfileRankView,{...props,ranks:[{sportId:1,ratingPoints:0,rankTier:'IRON',rankedMatches:0,wins:0,losses:0,draws:0}]});
  assert.equal((zeros.match(/<dd[^>]*>0<\/dd>/g)||[]).length,4);
  const partial=render(profile.ProfileRankView,{...props,ranks:[{sportId:1,ratingPoints:81,rankTier:'IRON',wins:2}]});
  assert.equal((partial.match(/<dd[^>]*>—<\/dd>/g)||[]).length,3);
  const empty=render(profile.ProfileRankView,props);assert.ok(empty.includes('Chưa có xếp hạng'));assert.ok(!empty.includes('<dl'));assert.ok(!empty.includes('<img'));
  assert.ok(render(profile.ProfileRankView,{...props,loading:true}).includes('Đang tải xếp hạng hiện tại'));
  const error=render(profile.ProfileRankView,{...props,error:new Error('offline'),retry(){}});assert.ok(error.includes('role="alert"'));assert.ok(error.includes('Thử lại'));assert.ok(!error.includes('Chưa có xếp hạng'));
});
test('leaderboard logo follows API tier rather than leaderboard position',()=>{
  const html=render(standings,{items:[{userId:2,position:99,ratingPoints:600,rankTier:'DIAMOND',rankedMatches:1,wins:1,losses:0,draws:0}]});
  assert.ok(html.includes('#99'));assert.ok(html.includes('/kimcuong.png'));assert.ok(html.includes('Kim cương'));assert.ok(html.includes('>600</span>'));assert.ok(html.includes('width="32"'));
});
test('shared emblem has an explicit non-submit preview trigger and a static opt-out',()=>{
  const html=render(ui.RankEmblem,{tier:'IRON'});assert.ok(html.includes('aria-haspopup="dialog"'));assert.ok(html.includes('type="button"'));assert.ok(html.includes('aria-label="Bậc Sắt"'));
  const staticHtml=render(ui.RankEmblem,{tier:'IRON',enablePreview:false});assert.ok(!staticHtml.includes('<button'));assert.ok(staticHtml.includes('role="img"'));
});
test('CLOSED detail uses snapshot 47 and IRON image even with live/reset 23 present',()=>{
  const entry={season:{id:1,sportId:1,name:'Mùa 1',status:'CLOSED'},dataStatus:'FINAL',final:{position:1,ratingPoints:47,rankTier:'IRON',rankedMatches:3,wins:3,losses:0,draws:0,nextSeasonInitialRating:23},current:{ratingPoints:23,rankTier:'DIAMOND'}};
  const html=render(history.ProfileSeasonEntry,{entry});assert.ok(html.includes('>47</span>'));assert.ok(html.includes('/sat.png'));assert.ok(!html.includes('/kimcuong.png'));assert.ok(html.includes('snapshot bất biến'));
});
test('match tier comes from its own receipt and is suppressed with unverified evidence',()=>{
  const row={matchId:1,rankSeasonId:1,sportId:1,result:'WIN',ratingEvidence:'PERSISTED_RECEIPT',eloBefore:31,eloDelta:16,eloAfter:47,tierAfter:'IRON',liveTier:'DIAMOND'};
  const html=render(matches.MatchHistoryTable,{items:[row]});assert.ok(html.includes('/sat.png'));assert.ok(!html.includes('/kimcuong.png'));assert.ok(html.includes('Elo sau: </span>47'));assert.ok(html.includes('width="32"'));
  const missing=render(matches.MatchHistoryTable,{items:[{...row,tierAfter:null}]});assert.ok(!missing.includes('<img'));assert.ok(missing.includes('Chưa có bậc'));assert.ok(missing.includes('Elo sau: </span>47'));
  assert.ok(!render(matches.MatchHistoryTable,{items:[{...row,ratingEvidence:'NOT_VERIFIED'}]}).includes('<img'));
});
test('live rank client calls private GET and never substitutes season API',async()=>{
  globalThis.localStorage={getItem:()=>null};let request;
  client.defaults.adapter=async config=>{request=config;return {data:[{sportId:1,rankTier:'IRON',ratingPoints:23}],status:200,headers:{},config};};
  const rows=await service.getMyRanks();assert.equal(request.method,'get');assert.equal(request.url,'/user-sport-ranks/me');assert.equal(rows[0].ratingPoints,23);
});
