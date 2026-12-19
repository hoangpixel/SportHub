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
  for(const term of ['Trận #4','Đội đôi A','Đội đôi B','2 – 0','+16','Elo trước: </span>31','Elo sau: </span>47','Thắng'])assert.ok(html.includes(term),term);
  assert.equal((html.match(/scope="col"/g)||[]).length,6);assert.ok(html.includes('Biến động Elo'));assert.ok(html.includes('>Rank</th>'));assert.ok(html.includes('account-history-table'));assert.ok(!html.includes('min-w-[900px]'));assert.ok(!html.includes('overflow-x-auto'));
  assert.ok(!html.includes('href='));assert.ok(!html.includes('>23</p>'));
});
test('missing rating evidence suppresses supplied numbers and tier rather than inventing a delta',()=>{
  const html=render({items:[{...row,ratingEvidence:'NOT_VERIFIED'}]});
  assert.ok(html.includes('Chưa xác minh Elo'));assert.ok(!html.includes('+16'));assert.ok(!html.includes('Elo sau: </span>47'));assert.ok(!html.includes('Elo trước: </span>31'));assert.ok(!html.includes('<img'));
});
test('draw remains a draw even when tie-break winner advances; negative and zero delta stay exact',()=>{
  const html=render({items:[{...row,result:'DRAW',wonTieBreak:true,eloDelta:-2,eloAfter:29}, {...row,matchId:5,result:'LOSS',eloDelta:0}]});
  for(const term of ['Hòa','Thắng tie-break · Elo tính hòa','Thay đổi Elo: </span>-2','Thay đổi Elo: </span>0','Thua'])assert.ok(html.includes(term),term);
});
test('negative historical Elo stays signed in both layouts and deltas use their own receipt',()=>{
  const win=render({items:[{...row,eloBefore:-17,eloDelta:18,eloAfter:1}]});
  for(const term of ['Elo trước: </span>-17','Elo sau: </span>1','+18','text-primary'])assert.ok(win.includes(term),term);
  const loss=render({items:[{...row,result:'LOSS',eloBefore:0,eloDelta:-17,eloAfter:-17}]});
  for(const term of ['Elo trước: </span>0','Elo sau: </span>-17','Thay đổi Elo: </span>-17','text-destructive'])assert.ok(loss.includes(term),term);
  assert.equal((win.match(/Elo trước: <\/span>-17/g)||[]).length,2,'desktop and mobile preserve the same receipt');
});
test('desktop Rank is a separate sixth cell with one historical emblem and no inferred tier',()=>{
  const {JSDOM}=require('jsdom');
  const document=new JSDOM(render({items:[{...row,tierAfter:'SILVER'}]})).window.document;
  const cells=document.querySelector('table tbody tr').cells;assert.equal(cells.length,6);
  assert.ok(cells[4].textContent.includes('31'));assert.ok(cells[4].textContent.includes('47'));assert.ok(cells[4].textContent.includes('+16'));assert.equal(cells[4].querySelectorAll('img').length,0);
  assert.equal(cells[5].querySelectorAll('img').length,1);assert.ok(cells[5].textContent.includes('Bạc'));assert.ok(!cells[5].textContent.includes('Sắt'));
  const absent=new JSDOM(render({items:[{...row,tierAfter:'SILVER',ratingEvidence:'NOT_VERIFIED'}]})).window.document.querySelector('table tbody tr').cells[5];
  assert.equal(absent.querySelectorAll('img').length,0);assert.ok(absent.textContent.includes('Chưa xác minh Elo'));
});
test('long team and tournament labels retain the full text in focusable shared previews',()=>{
  const name='Tên đội rất dài '.repeat(12),tournament='Tên giải dài '.repeat(12);
  const html=render({items:[{...row,ownTeamName:name,tournamentName:tournament}]});
  assert.ok(html.includes(`aria-label="Đội của bạn: ${name}"`));assert.ok(html.includes(`aria-label="Vòng / giải đấu: ${row.roundName} · ${tournament}"`));assert.ok(html.includes('truncate'));
});
test('empty history and initial loading are distinct accessible states',()=>{
  assert.ok(render({items:[]}).includes('Không có trận đã hoàn tất phù hợp'));
  const html=renderToStaticMarkup(React.createElement(MemoryRouter,null,React.createElement(ui.default,{sportId:1,seasonId:1})));
  assert.ok(html.includes('aria-busy="true"'));assert.ok(html.includes('Đang tải'));assert.ok(!html.includes('Không có trận đã hoàn tất phù hợp'));
});
