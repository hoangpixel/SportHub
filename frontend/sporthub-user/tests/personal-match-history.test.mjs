import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server'),{MemoryRouter}=require('react-router-dom');
let server,ui,api,client;
before(async()=>{
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});
  ui=await server.ssrLoadModule('/src/user/components/personal-match-history.jsx');
  ({seasonService:api}=await server.ssrLoadModule('/src/services/seasonService.js'));
  ({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
});
after(async()=>{await server?.close();});
const row={matchId:4,tournamentId:3,rankSeasonId:1,sportId:1,roundName:'Chung kết',playedAt:'2026-11-19T11:00:00Z',ownTeamId:11,ownTeamName:'Đội đôi A',opponentTeamId:12,opponentTeamName:'Đội đôi B',ownScore:2,opponentScore:0,result:'WIN',eloBefore:31,eloDelta:16,eloAfter:47,tierAfter:'IRON',ratingEvidence:'PERSISTED_RECEIPT'};
const render=props=>renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(ui.MatchHistoryTable,props)));
test('personal match API is GET only, forwards exact bounded filters without user identity input',async()=>{
  globalThis.localStorage={getItem:()=>null};let request;
  client.defaults.adapter=async config=>{request=config;return {data:{total:1,items:[row]},status:200,headers:{},config};};
  const params={sportId:1,rankSeasonId:1,result:'WIN',page:2,size:10};
  const data=await api.matches(params);assert.equal(request.method,'get');assert.equal(request.url,'/ranked-matches/me');assert.deepEqual(request.params,params);assert.equal(data.items[0].eloAfter,47);assert.equal(request.timeout,30000);
});
test('match table displays historical scores and Elo receipts, not season totals',()=>{
  const html=render({items:[row]});
  for(const term of ['Trận #4','Đội đôi A','Đội đôi B','2 – 0','+16','>31</td>','>47</p>','Thắng'])assert.ok(html.includes(term),term);
  assert.ok(!html.includes('href='));assert.ok(!html.includes('>23</p>'));
});
test('missing rating evidence suppresses supplied numbers and tier rather than inventing a delta',()=>{
  const html=render({items:[{...row,ratingEvidence:'NOT_VERIFIED'}]});
  assert.ok(html.includes('Chưa xác minh Elo'));assert.ok(!html.includes('+16'));assert.ok(!html.includes('>47</p>'));assert.ok(!html.includes('>31</td>'));
});
test('draw remains a draw even when tie-break winner advances; negative and zero delta stay exact',()=>{
  const html=render({items:[{...row,result:'DRAW',wonTieBreak:true,eloDelta:-2,eloAfter:29}, {...row,matchId:5,result:'LOSS',eloDelta:0}]});
  for(const term of ['Hòa','Thắng tie-break · Elo tính hòa','>-2</td>','>0</td>','Thua'])assert.ok(html.includes(term),term);
});
test('empty history and initial loading are distinct accessible states',()=>{
  assert.ok(render({items:[]}).includes('Không có trận đã hoàn tất phù hợp'));
  const html=renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(ui.default,{sportId:1,seasonId:1})));
  assert.ok(html.includes('aria-busy="true"'));assert.ok(html.includes('Đang tải'));assert.ok(!html.includes('Không có trận đã hoàn tất phù hợp'));
});
