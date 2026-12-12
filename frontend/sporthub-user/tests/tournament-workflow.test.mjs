import test,{before,after} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';
const require=createRequire(import.meta.url),React=require('react'),{renderToStaticMarkup}=require('react-dom/server');
let server,logic,api,client,ui,bracket,presentation;
const state={status:'SCHEDULED',tournamentStatus:'ONGOING',bracketType:'SINGLE_ELIMINATION',ranked:true,team1Id:10,team2Id:20,
  players:[{userId:1,tournamentTeamId:10,eligible:true},{userId:2,tournamentTeamId:20,eligible:true},{userId:3,tournamentTeamId:20,eligible:false}],selectedUserIds:[]};
before(async()=>{
  globalThis.localStorage={getItem:()=>null,removeItem:()=>{}};
  server=await createServer({configLoader:'native',resolve:{preserveSymlinks:true},server:{middlewareMode:true,ws:false},appType:'custom'});
  logic=await server.ssrLoadModule('/src/services/tournament-workflow.js');api=await server.ssrLoadModule('/src/services/venueService.js');({default:client}=await server.ssrLoadModule('/src/config/axiosClient.js'));
  ui=await server.ssrLoadModule('/src/admin/components/tournament-workflow.jsx');
  bracket=await server.ssrLoadModule('/src/admin/components/tournaments/bracket.jsx');
  presentation=await server.ssrLoadModule('/src/components/tournaments/CompetitionPresentation.jsx');
  await server.ssrLoadModule('/src/admin/pages/tournament-detail.jsx');
  await server.ssrLoadModule('/src/admin/pages/tournaments.jsx');
});
after(async()=>{await server?.close();});
test('schedule uses tournament minutes in Vietnam local time without crossing midnight',()=>{
  assert.equal(logic.matchEndTime('23:20',5),'23:25');
  assert.equal(logic.matchEndTime('08:55',30),'09:25');
  assert.equal(logic.matchEndTime('23:58',5),'');
  assert.equal(logic.matchEndTime('23:20',null),'');
  assert.deepEqual(logic.matchScheduleInput('2026-12-06T23:20:00'),{date:'2026-12-06',time:'23:20'});
  assert.deepEqual(logic.matchScheduleInput('2026-12-06T17:20:00Z'),{date:'2026-12-07',time:'00:20'});
});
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
test('group-match sportsmanship requires explicit confirmation and non-negative whole-number penalties',()=>{
  const group={...state,status:'IN_PROGRESS',bracketType:'ROUND_ROBIN',groupName:'A'};
  assert.deepEqual(logic.sportsmanshipCommand(group,{team1Penalty:'0',team2Penalty:'3',accepted:true}),
    {team1Penalty:0,team2Penalty:3});
  for(const draft of [
    {team1Penalty:'0',team2Penalty:'0'},
    {team1Penalty:'-1',team2Penalty:'0',accepted:true},
    {team1Penalty:'1.5',team2Penalty:'0',accepted:true},
    {team1Penalty:'2147483648',team2Penalty:'0',accepted:true}
  ])assert.throws(()=>logic.sportsmanshipCommand(group,draft));
  assert.throws(()=>logic.sportsmanshipCommand({...group,bracketType:'SINGLE_ELIMINATION',groupName:null},{team1Penalty:'0',team2Penalty:'0',accepted:true}));
  assert.throws(()=>logic.sportsmanshipCommand(group,{team1Penalty:'0',team2Penalty:'0',accepted:true},false));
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
test('engine knockout draws require decisive penalties and group draws preserve cards',()=>{
  const current={...state,status:'IN_PROGRESS',usesTournamentEngine:true};
  const draw={team1Score:1,team2Score:1};
  assert.throws(()=>logic.resultCommand(current,draw));
  assert.throws(()=>logic.resultCommand(current,{...draw,penaltiesHome:4,penaltiesAway:4}));
  assert.deepEqual(logic.resultCommand(current,{...draw,penaltiesHome:5,penaltiesAway:4}),
    {kind:'NORMAL',...draw,penaltiesHome:5,penaltiesAway:4});
  const group={...current,groupName:'Group A'};
  assert.throws(()=>logic.resultCommand(group,{...draw,homeCards:{yellow:-1}}));
  assert.deepEqual(logic.resultCommand(group,{...draw,homeCards:{yellow:2}}).homeCards,
    {yellow:2,indirectRed:0,directRed:0});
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
test('paused tournaments block new starts and accept results for matches already in progress', () => {
  assert.equal(logic.matchCapabilities({ ...state, tournamentStatus: 'PAUSED' }, true).start, false);
  assert.equal(logic.matchCapabilities({ ...state, tournamentStatus: 'PAUSED' }, true).walkover, false);
  assert.equal(logic.matchCapabilities({ ...state, status: 'IN_PROGRESS', tournamentStatus: 'PAUSED' }, true).result, true);
});
test('Ranked start errors explain the unmet season or player condition', () => {
  const conflict = code => ({ response: { status: 409, data: { code } } });
  assert.match(logic.tournamentError(conflict('ActiveSeasonRequired')), /mùa xếp hạng đang hoạt động/);
  assert.match(logic.tournamentError(conflict('ValidEnrollmentRequired')), /đăng ký hợp lệ/);
  assert.match(logic.tournamentError(conflict('RegisteredRanksRequired')), /chưa có Rank/);
});
test('lost response retains caller intent and only reads again; refresh denial is propagated',async()=>{
  let writes=0,reads=0;const network=new Error('network'),original=Object.freeze({userIds:[1,2]});
  await assert.rejects(logic.commandGate().run(async()=>{writes++;assert.deepEqual(original,{userIds:[1,2]});throw network;},async()=>{reads++;}),e=>e===network);
  assert.equal(writes,1);assert.equal(reads,1);
  const denied={response:{status:403}};await assert.rejects(logic.commandGate().run(async()=>({code:'Started'}),async()=>{throw denied;}),e=>e===denied);
});
test('client methods use actual endpoints and exact Start/registration/result DTOs',async()=>{
  const requests=[];client.defaults.adapter=async config=>{requests.push(config);return {data:{ok:true},status:200,headers:{},config};};
  await api.getMatchStartRoster(9);await api.startMatch(9,{userIds:[1,2]});await api.confirmMatchSportsmanship(9,{team1Penalty:0,team2Penalty:2});await api.recordMatchResult(9,{kind:'NORMAL',team1Score:1,team2Score:1,tieBreakWinnerTeamId:20,tieBreakType:'Luân lưu'});
  await api.getTournamentRegistrations(7);await api.getTournamentRegistration(7,8);await api.registerTournamentTeam(7,{teamId:4,userIds:[1,2]});await api.nominateTournamentRoster(7,8,{userIds:[1]});await api.reviewTournamentRegistration(7,8,true);await api.setTournamentStatus(7,'ONGOING');
  assert.deepEqual(requests.map(r=>[r.method,r.url]),[['get','/matches/9/start-roster'],['post','/matches/9/start'],['put','/matches/9/sportsmanship'],['post','/matches/9/result'],['get','/tournaments/7/registrations'],['get','/tournaments/7/registrations/8'],['post','/tournaments/7/registrations'],['put','/tournaments/7/registrations/8/roster'],['post','/tournaments/7/registrations/8/review'],['post','/tournaments/7/status']]);
  assert.deepEqual(JSON.parse(requests[1].data),{userIds:[1,2]});assert.deepEqual(JSON.parse(requests[2].data),{team1Penalty:0,team2Penalty:2});assert.equal(JSON.parse(requests[3].data).tieBreakWinnerTeamId,20);assert.deepEqual(JSON.parse(requests[8].data),{approve:true});
  for(const request of requests)assert.equal(request.timeout,30000);
});
test('denied match/registration views hide mutations and private roster data',()=>{
  for(const element of [React.createElement(ui.TournamentMatchWorkflow,{matchId:9,canManage:false}),React.createElement(ui.TournamentRegistrationWorkflow,{tournament:{id:7,status:'ONGOING'},canManage:false})]){
    const html=renderToStaticMarkup(element);assert.ok(html.includes('quyền'));assert.ok(!html.includes('Xác nhận bắt đầu'));assert.ok(!html.includes('Ghi kết quả'));assert.ok(!html.includes('type="checkbox"'));
  }
});
test('authoritative empty bracket does not synthesize matches for a known round ID', () => {
  const props = { bracketRounds: [{ id: 1, roundNumber: 1, name: 'Server empty', matches: [] }] };
  const html = renderToStaticMarkup(React.createElement(bracket.Bracket, props));
  assert.doesNotMatch(html, /data-bracket-match/);
});

test('the bracket mounts and measures connectors after its frame is attached', async () => {
  const view = await render(bracket.Bracket, { bracketRounds: [
    { id: 1, roundNumber: 1, name: 'Bán kết', matches: [
      { id: 1, matchNumber: 1, nextMatchId: 2, nextMatchSlot: 'TEAM1', team1Name: 'Đội Một' },
    ] },
    { id: 2, roundNumber: 2, name: 'Chung kết', matches: [{ id: 2, matchNumber: 1 }] },
  ] });
  try {
    assert.equal(view.container.querySelectorAll('[data-bracket-match]').length, 2);
    assert.match(view.container.textContent, /Đội Một/);
  } finally { await view.cleanup(); }
});

test('bracket team logos keep the shield visible until an image loads and on failure', async () => {
  const view = await render(bracket.Bracket, { bracketRounds: [
    { id: 1, roundNumber: 1, name: 'Chung kết', matches: [
      { id: 1, matchNumber: 1, team1Name: 'Đội Một', team1LogoUrl: '/team-one.png', team2Name: 'Đội Hai' },
    ] },
  ] });
  try {
    const image = view.container.querySelector('img[alt="Logo Đội Một"]');
    const logoBox = image.parentElement;
    assert.ok(image.classList.contains('invisible'));
    assert.ok(logoBox.querySelector('svg'));
    assert.ok(view.container.querySelectorAll('svg').length >= 2);

    await view.event(image, 'load');
    assert.ok(!image.classList.contains('invisible'));
    assert.equal(logoBox.querySelector('svg'), null);

    await view.event(image, 'error');
    assert.equal(view.container.querySelector('img[alt="Logo Đội Một"]'), null);
    assert.ok(logoBox.querySelector('svg'));
  } finally { await view.cleanup(); }
});

test('a 32-team knockout mirrors all rounds around the final', () => {
  const counts = [16, 8, 4, 2, 1];
  const rounds = counts.map((count, round) => ({
    id: round, roundNumber: round + 1, name: ['Vòng 32 đội', 'Vòng 16 đội', 'Tứ kết', 'Bán kết', 'Chung kết'][round],
    matches: Array.from({ length: count }, (_, index) => ({
      id: `${round}-${index}`, matchNumber: index + 1, status: 'SCHEDULED',
      nextMatchId: count > 1 ? `${round + 1}-${Math.floor(index / 2)}` : null,
      nextMatchSlot: index % 2 ? 'TEAM2' : 'TEAM1',
      team1Name: `Round ${round}, match ${index}`,
    })),
  }));
  const html = renderToStaticMarkup(React.createElement(bracket.Bracket, { bracketRounds: rounds }));
  assert.equal((html.match(/<section /g) ?? []).length, 9);
  assert.equal((html.match(/data-bracket-match=/g) ?? []).length, 31);
  assert.ok(html.indexOf('Round 0, match 0') < html.indexOf('Round 4, match 0'));
  assert.ok(html.indexOf('Round 4, match 0') < html.indexOf('Round 0, match 15'));
});

test('registration window includes the final Vietnamese calendar day even at capacity', () => {
  const tournament = {
    status: 'REGISTRATION_OPEN', registrationStart: '2026-11-22', registrationEnd: '2026-11-23',
    maxTeams: 3, approvedTeamsCount: 3,
  };
  assert.equal(logic.registrationIsOpen(tournament, new Date('2026-11-23T16:59:59Z')), true);
  assert.equal(logic.registrationIsOpen(tournament, new Date('2026-11-23T17:00:00Z')), false);
  assert.equal(logic.registrationIsOpen({ ...tournament, registrationEnd: null }, new Date('2026-11-23T16:59:59Z')), false);
  assert.equal(logic.registrationIsOpen({ ...tournament, status: 'DRAFT' }, new Date('2026-11-23T16:59:59Z')), false);
});

test('captain picks eligible teammates, saves a pending roster, and sees locked and rejected states', async () => {
  const team = { id: 41, name: 'Đội Một', representativeRole: 'CAPTAIN', members: [
    { userId: 1, name: 'An', teamRole: 'OWNER' }, { userId: 2, name: 'Bình', teamRole: 'CAPTAIN' },
  ] };
  const otherTeam = { id: 42, name: 'Đội Hai', representativeRole: 'OWNER', members: [{ userId: 3, name: 'Chi', teamRole: 'OWNER' }] };
  const row = { id: 99, teamId: 41, teamName: team.name, status: 'PENDING', nominatedUserIds: [], nominees: [] };
  let reads = 0;
  const writes = [];
  const details = () => ({
    id: 7, name: 'Demo', sportName: 'Bóng đá', status: 'REGISTRATION_OPEN', registrationStart: '2000-01-01',
    registrationEnd: '2100-01-01', approvedTeamsCount: row.status === 'APPROVED' ? 1 : 0, registeredTeamsCount: writes.length ? 1 : 0,
    maxTeams: 3, entryFee: 0, matchDurationMinutes: 40,
  });
  function saveRoster(userIds) {
    row.nominatedUserIds = userIds;
    row.nominees = team.members.filter(member => userIds.includes(member.userId));
  }
  const service = {
    details: async () => { reads++; return details(); },
    approvedTeams: async () => row.status === 'APPROVED' ? [row] : [],
    eligibleTeams: async () => [team, otherTeam, { id: 43, name: 'Đội chưa có danh sách từ API' }],
    registrations: async () => writes.length ? [{ id: row.id }] : [],
    registration: async () => ({ ...row }),
    register: async (...args) => { writes.push(args); saveRoster(args[2]); },
    nominate: async (...args) => { writes.push(args); saveRoster(args[2]); row.status = 'APPROVED'; },
  };
  const button = ({ children, variant, size, ...props }) => element('button', { type: 'button', ...props }, children);
  let groupStage = false;
  const venue = {
    apiError: error => error.message,
    getTournamentStandings: async () => [],
    getTournamentBracket: async () => groupStage ? [
      { id: 1, name: 'Group A', groupName: 'Group A', matches: [{ id: 1, team1Name: 'A1', team2Name: 'A2', status: 'SCHEDULED', team1Score: 0, team2Score: 0 }] },
      { id: 2, name: 'Group B', groupName: 'Group B', matches: [{ id: 2, team1Name: 'B1', team2Name: 'B2', status: 'SCHEDULED' }] },
    ] : [{ id: 1, name: 'Chung kết', matches: [
      { id: 2, status: 'COMPLETED', team1Id: 41, team2Id: 43, winnerTeamId: 41,
        team1Name: 'Đội Một', team2Name: 'Đội Hai', team1LogoUrl: '/winner.png', team1Score: 3, team2Score: 1 },
    ] }],
  };
  const shared = loadComponent('components/shared/venue-api.jsx', {
    '@/components/ui/input': { Input: props => element('input', props) },
    '@/components/ui/button': { Button: button }, '@/services/venueService': venue,
  });
  const pagination = loadComponent('components/shared/public-list-pagination.jsx', {
    '@/components/ui/button': { Button: button },
  });
  const { default: Workspace } = loadComponent('components/tournaments/TournamentWorkspace.jsx', {
    '@/services/toast': { showConfirmAlert: async () => true },
    './ChampionCelebration': {
      ChampionCelebration: ({ name, logoUrl }) => element('img', { alt: 'Vô địch: ' + name, src: logoUrl }),
    },
    'react-router-dom': { useParams: () => ({ id: '7' }), Link: ({ to, children }) => element('a', { href: to }, children) },
    'lucide-react': icons, '@/components/ui/button': { Button: button },
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper }, '@/components/shared/venue-api': shared,
    '@/components/shared/public-list-pagination': pagination,
    '@/services/tournamentService': { tournamentService: service }, '@/services/venueService': venue,
    '@/services/authz': { getAuthClaims: () => ({ isAuthenticated: true, permissions: ['REGISTER_TOURNAMENT'] }) },
    '@/services/tournament-workflow': logic, './CompetitionPresentation': presentation,
  });
  const view = await render(Workspace);
  try {
    assert.match(view.container.textContent, /Đội Một · Đội trưởng/);
    const select = view.container.querySelector('select');
    select.value = '43';
    await view.event(select, 'change');
    assert.match(view.container.querySelector('[role=alert]').textContent, /API chưa trả danh sách thành viên/);
    assert.equal(view.container.querySelector('button[type=submit]').disabled, true);
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(writes.length, 0);
    select.value = '41';
    await view.event(select, 'change');
    assert.match(view.container.textContent, /An · Chủ đội/);
    assert.equal(view.container.querySelectorAll('input[type=checkbox]').length, 2);
    assert.doesNotMatch(view.container.querySelector('fieldset').textContent, /Chi/);
    await React.act(async () => view.container.querySelector('input[type=checkbox]').click());
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(writes[0], [7, 41, [1]]);
    assert.match(view.container.querySelector('li').textContent, /Đội MộtChờ duyệt/);
    const edit = [...view.container.querySelectorAll('button')].find(item => item.textContent === 'Sửa đề cử');
    await view.event(edit, 'click');
    const [owner, captain] = view.container.querySelectorAll('input[type=checkbox]');
    assert.equal(owner.checked, true);
    await React.act(async () => { owner.click(); captain.click(); });
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(writes[1], [7, 99, [2]]);
    assert.match(view.container.querySelector('li').textContent, /Đội MộtĐã duyệt và chốt/);
    assert.match(view.container.textContent, /Đội hình đã khóa · Bình/);
    assert.match(view.container.textContent, /1 hồ sơ · 1\/3 đội đã duyệt · 2 chỗ còn lại/);
    assert.doesNotMatch(view.container.textContent, /Sửa đề cử/);
    assert.equal(reads, 3);
    const showBracket = [...view.container.querySelectorAll('button')].find(item => item.textContent === 'Sơ đồ nhánh đấu');
    await view.event(showBracket, 'click');
    assert.ok(view.container.querySelector('[role=region][aria-label="Sơ đồ nhánh đấu"]'));
    assert.ok(view.container.querySelector('article[aria-label="Đội Một – Đội Hai"]'));
    assert.equal(view.container.querySelector('img[alt="Vô địch: Đội Một"]')?.getAttribute('src'), '/winner.png');
    const back = [...view.container.querySelectorAll('button')].find(item => item.textContent.trim() === 'Chi tiết giải');
    await view.event(back, 'click');
    assert.equal(view.container.querySelector('[role=region][aria-label="Sơ đồ nhánh đấu"]'), null);
    groupStage = true;
    await view.event(showBracket, 'click');
    assert.match(view.container.textContent, /Vòng bảng/);
    assert.equal(view.container.querySelector('img[alt^="Vô địch:"]'), null);
    assert.equal(view.container.querySelector('[role=region][aria-label="Sơ đồ nhánh đấu"]'), null);
    assert.doesNotMatch(view.container.textContent, /0 : 0/);
  } finally { await view.cleanup(); }

  row.status = 'REJECTED';
  const rejected = await render(Workspace);
  try {
    assert.match(rejected.container.querySelector('li').textContent, /Đội MộtĐã từ chối/);
    assert.match(rejected.container.textContent, /không thể gửi lại trong demo/);
    assert.doesNotMatch(rejected.container.textContent, /Sửa đề cử/);
    assert.doesNotMatch(rejected.container.querySelector('select').textContent, /Đội Một/);
  } finally { await rejected.cleanup(); }
});

test('admin chooses a real team roster and reviews only pending registrations', async () => {
  const originalStorage = globalThis.localStorage;
  const claims = Buffer.from(JSON.stringify({
    exp: Math.floor(Date.now() / 1000) + 3600, permissions: ['REGISTER_TOURNAMENT', 'VIEW_TEAMS'],
  })).toString('base64url');
  globalThis.localStorage = { getItem: () => `eyJhbGciOiJub25lIn0.${claims}.fixture` };
  const tournament = {
    id: 7, sportId: 11, status: 'REGISTRATION_OPEN', registrationStart: '2000-01-01', registrationEnd: '2100-01-01',
    registeredTeamsCount: 0, approvedTeamsCount: 0, maxTeams: 3,
  };
  const writes = [];
  let row, refreshes = 0, view;
  client.defaults.adapter = async config => {
    const { url, method } = config;
    let data;
    if (url === '/teams') {
      assert.deepEqual(config.params, { sportId: 11, status: 'ACTIVE', size: 100 });
      data = { items: [{ id: 41, name: 'Đội Một' }], totalPages: 1 };
    } else if (url === '/teams/41/members') {
      data = [
        { userId: 5, fullName: 'An', teamRole: 'CAPTAIN', status: 'ACTIVE' },
        { userId: 6, fullName: 'Chi', teamRole: 'MEMBER', status: 'INACTIVE' },
      ];
    } else if (url === '/tournaments/7/registrations' && method === 'get') {
      data = row ? [row] : [];
    } else if (url === '/tournaments/7/registrations' && method === 'post') {
      const body = JSON.parse(config.data);
      writes.push(body);
      row = { id: 99, teamId: body.teamId, teamName: 'Đội Một', status: 'PENDING', nominatedUserIds: body.userIds };
      data = row;
    } else if (url === '/tournaments/7/registrations/99') {
      data = row;
    } else if (url === '/tournaments/7/registrations/99/review') {
      writes.push(JSON.parse(config.data));
      row = { ...row, status: 'APPROVED', frozenRoster: row.nominatedUserIds.map(userId => ({ userId })) };
      data = row;
    } else throw new Error('Unexpected URL ' + url);
    return { status: 200, data, headers: {}, config };
  };
  try {
    view = await render(ui.TournamentRegistrationWorkflow, { tournament, canManage: true, onChanged: () => { refreshes++; } });
    const select = view.container.querySelector('select');
    assert.match(select.textContent, /Đội Một/);
    select.value = '41';
    await view.event(select, 'change');
    assert.equal(view.container.querySelectorAll('input[type=checkbox]').length, 1);
    assert.doesNotMatch(view.container.textContent, /Chi/);
    await React.act(async () => view.container.querySelector('input[type=checkbox]').click());
    await view.event(view.container.querySelector('form'), 'submit');
    assert.match(view.container.textContent, /Đội Một · Chờ duyệt/);
    const approve = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Duyệt và chốt Đội Một');
    await React.act(async () => approve.click());
    assert.deepEqual(writes, [{ teamId: 41, userIds: [5] }, { approve: true }]);
    const approved = view.container.querySelector('li');
    assert.equal(approved.querySelector('h3').textContent, 'Đội Một');
    assert.equal(approved.querySelector('[data-slot="badge"]').textContent, 'Đã duyệt');
    assert.match(approved.textContent, /Đề cử 1 vận động viên/);
    assert.match(approved.textContent, /Đội hình đã chốt/);
    assert.doesNotMatch(view.container.textContent, /Sửa đề cử Đội Một|Từ chối Đội Một/);
    assert.equal(refreshes, 2);
  } finally {
    await view?.cleanup();
    globalThis.localStorage = originalStorage;
  }
});

test('approved cards show submitted nominations and actual frozen players separately', async () => {
  const rows = [
    { id: 91, teamId: 41, teamName: 'GG', status: 'APPROVED', nominatedUserIds: [5, 6],
      nominees: [{ userId: 5, name: 'Nguyễn Minh Anh' }, { userId: 6, name: 'Huy Lê' }], frozenRoster: [{ userId: 5 }] },
    { id: 92, teamId: 42, teamName: 'Đội Hai', status: 'APPROVED', nominatedUserIds: [9],
      nominees: [{ userId: 9, name: 'Vũ Thu Hương' }], frozenRoster: [] },
  ];
  client.defaults.adapter = async config => {
    const data = config.url === '/tournaments/7/registrations' ? rows
      : rows.find(row => config.url === `/tournaments/7/registrations/${row.id}`);
    assert.ok(data, config.url);
    return { status: 200, data, headers: {}, config };
  };
  const tournament = { id: 7, status: 'REGISTRATION_CLOSED', registeredTeamsCount: 2, approvedTeamsCount: 2, maxTeams: 3 };
  const view = await render(ui.TournamentRegistrationWorkflow, { tournament, canManage: true });
  try {
    const names = list => [...list.querySelectorAll('li')].map(chip => chip.textContent.trim());
    const cards = [...view.container.querySelectorAll('h3')].map(heading => heading.closest('li'));
    assert.deepEqual(cards.map(card => card.querySelector('h3').textContent), ['GG', 'Đội Hai']);
    assert.deepEqual(names(cards[0].querySelector('[aria-label="Vận động viên đề cử"]')), ['Nguyễn Minh Anh', 'Huy Lê']);
    assert.deepEqual(names(cards[0].querySelector('[aria-label="Vận động viên đã chốt"]')), ['Nguyễn Minh Anh']);
    assert.equal(cards[1].querySelector('[aria-label="Vận động viên đã chốt"]'), null);
    assert.match(cards[1].textContent, /Chưa có vận động viên đã chốt/);
  } finally { await view.cleanup(); }
});
