import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server');
let server,logic,api,client,ui,bracket,mock;
const state={status:'SCHEDULED',tournamentStatus:'ONGOING',bracketType:'SINGLE_ELIMINATION',ranked:true,team1Id:10,team2Id:20,
  players:[{userId:1,tournamentTeamId:10,eligible:true},{userId:2,tournamentTeamId:20,eligible:true},{userId:3,tournamentTeamId:20,eligible:false}],selectedUserIds:[]};
before(async()=>{
  globalThis.localStorage={getItem:()=>null,removeItem:()=>{}};
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom'});
  logic=await server.ssrLoadModule('/src/services/tournament-workflow.js');api=await server.ssrLoadModule('/src/services/venueService.js');({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
  ui=await server.ssrLoadModule('/src/admin/components/tournament-workflow.jsx');
  bracket=await server.ssrLoadModule('/src/admin/components/tournaments/bracket.jsx');mock=await server.ssrLoadModule('/src/services/mock-data.js');
  await server.ssrLoadModule('/src/admin/pages/tournament-detail.jsx');
});
after(async()=>{await server?.close();});
test('start only uses the selected eligible frozen players from both sides',()=>{
  assert.deepEqual(logic.startCommand(state,[1,2]),{userIds:[1,2]});
  for(const users of [[],[1],[1,1,2],[1,3],[1,2,99]])assert.throws(()=>logic.startCommand(state,users));
  assert.throws(()=>logic.startCommand(state,[1,2],false));
});
test('ranked and unranked use the same valid Start DTO without client Elo',()=>{
  assert.deepEqual(logic.startCommand({...state,ranked:false},[1,2]),{userIds:[1,2]});
  assert.equal(logic.matchCapabilities(state,true).result,false);
  for(const status of ['COMPLETED','UNKNOWN','IN_PROGRESS'])assert.equal(logic.matchCapabilities({...state,status},true).start,false);
  assert.equal(logic.matchCapabilities({...state,tournamentStatus:'REGISTRATION_CLOSED'},true).start,false);
  assert.equal(logic.matchCapabilities({...state,players:[]},true).start,false);
});
test('registration nominations are explicit unique positive existing-member IDs',()=>{
  assert.deepEqual(logic.nominatedUsers('1, 2; 3'),[1,2,3]);
  for(const s of ['', '1,1','-1,2','1.5,2','abc',Array.from({length:101},(_,i)=>i+1).join(',')])assert.throws(()=>logic.nominatedUsers(s));
});
test('NORMAL result requires IN_PROGRESS and strips stale tie-break/admin fields',()=>{
  const draft={team1Score:2,team2Score:1,tieBreakWinnerTeamId:20,tieBreakType:'stale',forfeitingTeamId:10,reason:'stale'};
  assert.throws(()=>logic.resultCommand(state,draft));
  assert.deepEqual(logic.resultCommand({...state,status:'IN_PROGRESS'},draft),{kind:'NORMAL',team1Score:2,team2Score:1});
  assert.throws(()=>logic.resultCommand({...state,status:'COMPLETED'},draft));
  assert.throws(()=>logic.resultCommand({...state,status:'IN_PROGRESS'},draft,false));
});
test('every Single Elimination draw including final needs a tie-break but remains NORMAL score DTO',()=>{
  const current={...state,status:'IN_PROGRESS',nextMatchId:null};
  assert.throws(()=>logic.resultCommand(current,{team1Score:1,team2Score:1}));
  assert.throws(()=>logic.resultCommand(current,{team1Score:1,team2Score:1,tieBreakWinnerTeamId:999,tieBreakType:'Luân lưu'}));
  assert.deepEqual(logic.resultCommand(current,{team1Score:1,team2Score:1,tieBreakWinnerTeamId:20,tieBreakType:'Luân lưu'}),
    {kind:'NORMAL',team1Score:1,team2Score:1,tieBreakWinnerTeamId:20,tieBreakType:'Luân lưu'});
});
test('FORFEIT and WALKOVER preserve the distinct before/after-start contracts',()=>{
  const admin={forfeitingTeamId:10,reason:' Không thể thi đấu '};
  assert.deepEqual(logic.resultCommand(state,{...admin,kind:'WALKOVER'}),{kind:'WALKOVER',forfeitingTeamId:10,reason:'Không thể thi đấu'});
  assert.deepEqual(logic.resultCommand({...state,status:'IN_PROGRESS'},{...admin,kind:'FORFEIT'}),{kind:'FORFEIT',forfeitingTeamId:10,reason:'Không thể thi đấu'});
  assert.throws(()=>logic.resultCommand(state,{...admin,kind:'FORFEIT'}));
  assert.throws(()=>logic.resultCommand({...state,status:'IN_PROGRESS'},{...admin,kind:'WALKOVER'}));
  assert.throws(()=>logic.resultCommand(state,{kind:'WALKOVER',forfeitingTeamId:10,reason:''}));
});
test('duplicate clicks issue one mutation and one authoritative refresh',async()=>{
  const gate=logic.commandGate();let writes=0,reads=0,release;
  const first=gate.run(async()=>{writes++;await new Promise(r=>release=r);return 'server';},async()=>{reads++;});
  assert.equal(gate.running,true);assert.deepEqual(await gate.run(()=>{writes++;},()=>{reads++;}),{ignored:true});
  release();assert.equal(await first,'server');assert.equal(writes,1);assert.equal(reads,1);assert.equal(gate.running,false);
});
for(const status of [400,401,403,404,409])test(`real-client contract ${status} refreshes once, does not retry a write, has Vietnamese error`,async()=>{
  const error={response:{status,data:{message:'untrusted server details'}}};let writes=0,reads=0;
  await assert.rejects(logic.commandGate().run(async()=>{writes++;throw error;},async()=>{reads++;}),e=>e===error);
  assert.equal(writes,1);assert.equal(reads,1);assert.ok(logic.tournamentError(error).length>10);assert.ok(!logic.tournamentError(error).includes('untrusted'));
});
test('lost response retains caller intent and only reads again; refresh denial is propagated',async()=>{
  let writes=0,reads=0;const network=new Error('network'),original=Object.freeze({userIds:[1,2]});
  await assert.rejects(logic.commandGate().run(async()=>{writes++;assert.deepEqual(original,{userIds:[1,2]});throw network;},async()=>{reads++;}),e=>e===network);
  assert.equal(writes,1);assert.equal(reads,1);
  const denied={response:{status:403}};await assert.rejects(logic.commandGate().run(async()=>({code:'Started'}),async()=>{throw denied;}),e=>e===denied);
});
test('client methods use actual endpoints and exact Start/registration/result DTOs',async()=>{
  const requests=[];client.defaults.adapter=async config=>{requests.push(config);return {data:{ok:true},status:200,headers:{},config};};
  await api.getMatchStartRoster(9);await api.startMatch(9,{userIds:[1,2]});await api.recordMatchResult(9,{kind:'NORMAL',team1Score:1,team2Score:1,tieBreakWinnerTeamId:20,tieBreakType:'Luân lưu'});
  await api.getTournamentRegistrations(7);await api.getTournamentRegistration(7,8);await api.registerTournamentTeam(7,{teamId:4,userIds:[1,2]});await api.nominateTournamentRoster(7,8,{userIds:[1]});await api.reviewTournamentRegistration(7,8,true);await api.setTournamentStatus(7,'ONGOING');
  assert.deepEqual(requests.map(r=>[r.method,r.url]),[['get','/matches/9/start-roster'],['post','/matches/9/start'],['post','/matches/9/result'],['get','/tournaments/7/registrations'],['get','/tournaments/7/registrations/8'],['post','/tournaments/7/registrations'],['put','/tournaments/7/registrations/8/roster'],['post','/tournaments/7/registrations/8/review'],['post','/tournaments/7/status']]);
  assert.deepEqual(JSON.parse(requests[1].data),{userIds:[1,2]});assert.equal(JSON.parse(requests[2].data).tieBreakWinnerTeamId,20);assert.deepEqual(JSON.parse(requests[7].data),{approve:true});
  for(const request of requests)assert.equal(request.timeout,30000);
});
test('denied match/registration views hide mutations and private roster data',()=>{
  for(const element of [React.createElement(ui.TournamentMatchWorkflow,{matchId:9,canManage:false}),React.createElement(ui.TournamentRegistrationWorkflow,{tournament:{id:7,status:'ONGOING'},canManage:false})]){
    const html=renderToStaticMarkup(element);assert.ok(html.includes('quyền'));assert.ok(!html.includes('Xác nhận bắt đầu'));assert.ok(!html.includes('Ghi kết quả'));assert.ok(!html.includes('type="checkbox"'));
  }
});
test('authoritative empty bracket cannot display teams from a colliding mock round ID',()=>{
  const round=mock.tournamentRounds.find(r=>{const m=mock.matches.find(m=>m.roundId===r.id);return m&&mock.findTeam(m.homeTeamId);});assert.ok(round);
  const first=mock.matches.find(m=>m.roundId===round.id),team=mock.findTeam(first.homeTeamId),name=team.shortName||team.name;
  const props={tournamentId:round.tournamentId,bracketRounds:[{id:round.id,roundNumber:1,name:'Server empty',matches:[]}]};
  const authoritative=renderToStaticMarkup(React.createElement(bracket.Bracket,{...props,allowMock:false}));
  const historicalFixture=renderToStaticMarkup(React.createElement(bracket.Bracket,props));
  assert.ok(!authoritative.includes(name));assert.ok(historicalFixture.includes(name));
});
