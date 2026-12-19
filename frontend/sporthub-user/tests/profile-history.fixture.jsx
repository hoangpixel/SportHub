// OFFLINE UI FIXTURE ONLY: no API/database, writes or actual account data.
import React from 'react';
import {createRoot} from 'react-dom/client';
import {MemoryRouter,Routes,Route} from 'react-router-dom';
import ProfileHistoryPage from '@/user/pages/profile-history';
import UserProfilePage from '@/user/pages/profile';
import UserChangePasswordPage from '@/user/pages/change-password';
import TeamWorkspace from '@/components/teams/TeamWorkspace';
import TeamInvitations from '@/components/teams/TeamInvitations';
import client from '@/config/axiosClient';
import '@/index.css';
if(import.meta.env.MODE!=='development')throw new Error('Offline development fixture only');
const state=window.historyFixture={requests:[],fail:false,delay:20};
const screen=new URLSearchParams(location.search).get('screen')??'matches';
document.documentElement.classList.toggle('dark',new URLSearchParams(location.search).get('theme')==='dark');
const isTeam=screen==='team-user'||screen==='team-admin';
const owner={id:901,name:'Đội thử offline',sportId:901,sportName:'Môn thử offline',ownerUserId:901,ownerName:'Chủ đội thử',status:'ACTIVE',currentUserRole:'OWNER',canManage:true,memberCount:1,members:[{userId:901,fullName:'Chủ đội thử',teamRole:'OWNER',status:'ACTIVE',joinedAt:'2026-01-01T00:00:00Z'}]};
const avatar=`data:image/svg+xml,${encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" width="230" height="230"><rect width="230" height="230" rx="115" fill="#137a4b"/><circle cx="115" cy="85" r="35" fill="#d5f5e5"/><path d="M45 215a70 70 0 0 1 140 0" fill="#d5f5e5"/></svg>')}`;
const invitations=[1,2].map(id=>({id,teamId:901,teamName:'Đội thử offline',sportName:'Môn thử offline',inviteeUserId:910+id,inviteeName:`Người nhận ${id} có tên thật dài để kiểm tra ellipsis trên mọi chiều rộng`,inviterName:'Chủ đội gửi lời mời',createdAt:'2026-01-15T10:00:00Z',status:'PENDING',canAccept:true,...id===1?{inviteeAvatarUrl:avatar}:{}}));
if(isTeam)localStorage.setItem('accessToken',`offline.${btoa(JSON.stringify({exp:4102444800,nameid:'901',permission:['VIEW_TEAMS','CREATE_TEAM']})).replaceAll('=','')}.fixture`);
const season=id=>({id,sportId:901,sportName:'Môn thử offline',seasonNumber:id,name:`Mùa thử ${id} — tên dài để kiểm tra bố cục responsive`,status:'CLOSED',startAt:'2026-01-01T00:00:00Z',endAt:'2026-02-01T00:00:00Z'});
const standing={position:2,ratingPoints:47,rankTier:'IRON',rankedMatches:3,wins:3,losses:0,draws:0};
const entries=[901,902,903].map(id=>({season:season(id),dataStatus:'FINAL',final:standing,current:{...standing,ratingPoints:23}}));
client.defaults.adapter=async config=>{
  state.requests.push({method:config.method,url:config.url,params:config.params});
  if(config.method!=='get')throw new Error('Offline fixture rejects all writes');
  await new Promise(r=>setTimeout(r,state.delay));
  const params=config.params??{};let data;
  if(config.url==='/sports')data=[{id:901,name:'Môn thử offline'},{id:902,name:'Môn khác offline'}];
  else if(config.url==='/users/me')data={id:901,username:'offline-player',fullName:'Người chơi thử offline',email:'offline-player@example.invalid',roles:['USER'],hasPassword:true,googleLinked:true};
  else if(config.url==='/user-sport-ranks/me')data=[{sportId:901,ratingPoints:23,rankTier:'IRON',rankedMatches:3,wins:1,losses:1,draws:1}];
  else if(config.url==='/teams/901')data=owner;
  else if(config.url==='/teams/my'||config.url==='/teams')data={totalItems:1,totalPages:1,items:[owner]};
  else if(config.url==='/teams/901/invitations'||config.url==='/team-invitations/my')data={totalItems:screen==='invitations-empty'?0:invitations.length,totalPages:1,items:screen==='invitations-empty'?[]:invitations};
  else if(config.url.endsWith('/current'))data={season:season(901),dataStatus:'FINAL'};
  else if(config.url==='/season-rankings/me')data={total:entries.length,items:entries};
  else if(config.url.endsWith('/seasons')){const items=[901,902,903].map(season).filter(s=>!params.search||s.name.includes(params.search));data={total:items.length,page:1,size:20,items};}
  else if(config.url==='/ranked-matches/me'){
    if(state.fail)throw Object.assign(new Error('offline fixture error'),{response:{status:500}});
    const items=Array.from({length:13},(_,i)=>({matchId:900+i,tournamentId:900,rankSeasonId:params.rankSeasonId??901,sportId:params.sportId??901,roundName:'Vòng thử offline',playedAt:'2026-01-15T10:00:00Z',ownTeamId:901,opponentTeamId:902,ownTeamName:'Cặp đấu thử A có tên dài để kiểm tra xuống dòng',opponentTeamName:'Cặp đấu thử B có tên dài để kiểm tra xuống dòng',ownScore:2,opponentScore:params.result==='DRAW'?2:0,result:params.result||'WIN',wonTieBreak:params.result==='DRAW'?true:null,eloBefore:i===1?-17:i===2?0:31,eloDelta:i===0?null:i===1?18:i===2?-17:16,eloAfter:i===0?null:i===1?1:i===2?-17:47,tierAfter:i===0?null:'IRON',ratingEvidence:i===0?'NOT_VERIFIED':'PERSISTED_RECEIPT'}));
    data={total:items.length,page:params.page,size:params.size,items:items.slice((params.page-1)*params.size,params.page*params.size)};
  }else throw new Error(`Unknown offline fixture path: ${config.url}`);
  return {data,status:200,headers:{},config};
};
const initialPath=isTeam?`/${screen==='team-admin'?'admin/teams':'my-teams'}?team=901`:screen==='password'?'/change-password':screen==='profile'?'/profile':screen==='seasons'?'/profile/seasons':'/profile/matches';
createRoot(document.getElementById('root')).render(<MemoryRouter initialEntries={[initialPath]}><div className="border-b p-2 text-center text-xs">OFFLINE FIXTURE — không phải dữ liệu người dùng thật</div>{isTeam?<TeamWorkspace admin={screen==='team-admin'}/>:screen.startsWith('invitations')?<div className="mx-auto max-w-5xl p-4"><TeamInvitations onChanged={()=>{}}/></div>:<Routes><Route path="/profile" element={<UserProfilePage/>}/><Route path="/profile/matches" element={<ProfileHistoryPage mode="matches"/>}/><Route path="/profile/seasons" element={<ProfileHistoryPage mode="seasons"/>}/><Route path="/change-password" element={<UserChangePasswordPage/>}/></Routes>}</MemoryRouter>);
// Reference uses the exact container classes from user-layout.jsx; no production navbar edit.
const navbarReference=document.createElement('div');navbarReference.dataset.navbarReference='';navbarReference.className='mx-auto flex h-16 max-w-7xl items-center justify-between gap-4 px-4 sm:px-6 lg:px-8';navbarReference.textContent='Navbar container reference — offline';document.body.prepend(navbarReference);

// Geometry-only browser evidence. All HTTP below is intercepted by the GET-only adapter above.
if(isTeam){const timer=setInterval(()=>{const tab=[...document.querySelectorAll('[role="tab"]')].find(el=>el.textContent.includes('Lời mời'));if(tab){tab.click();clearInterval(timer);}},100);setTimeout(()=>clearInterval(timer),2500);}
window.measureAccountGeometry=()=>{
  const visible=el=>Boolean(el.getClientRects().length)&&getComputedStyle(el).visibility!=='hidden';
  const table=[...document.querySelectorAll('table')].find(visible);
  const filters=[...document.querySelectorAll('main [role="combobox"]')].filter(visible);
  const sidebar=document.querySelector('nav[aria-label="Quản lý tài khoản"]');
  const actualScreen=({'/profile':'profile','/profile/matches':'matches','/profile/seasons':'seasons','/change-password':'password'})[sidebar?.querySelector('[aria-current="page"]')?.getAttribute('href')]??screen;
  const box=el=>{if(!el)return null;const r=el.getBoundingClientRect();return {x:r.x,width:r.width,right:r.right};};
  const content=document.querySelector('main [data-slot="card-content"]');
  const cells=table?[...table.querySelectorAll('th,td')]:[];
  const textButtons=table?[...table.querySelectorAll('button.truncate')]:[];
  const rows=[...document.querySelectorAll('li')].filter(el=>el.textContent.includes('Đang chờ phản hồi'));
  const summary={screen:actualScreen,width:innerWidth,theme:document.documentElement.classList.contains('dark')?'dark':'light',pageOverflow:document.documentElement.scrollWidth>innerWidth,
    tableVisible:Boolean(table),tableColumns:table?.querySelectorAll('thead th').length??0,tableOverflow:table?table.scrollWidth>table.parentElement.clientWidth:false,
    filterCount:filters.length,filterTops:filters.map(el=>Math.round(el.getBoundingClientRect().top)),sidebarWidth:sidebar?Math.round(sidebar.getBoundingClientRect().width):null,
    sidebar:box(sidebar),content:box(document.querySelector('main')),cardPadding:content?getComputedStyle(content).padding:null,navbarContainer:box(navbarReference),accountContainer:box(document.querySelector('[data-account-layout]>div')),
    headersCentered:table?[...table.querySelectorAll('th')].every(el=>getComputedStyle(el).textAlign==='center'):null,
    cellsCentered:table?cells.every(el=>getComputedStyle(el).textAlign==='center'&&getComputedStyle(el).verticalAlign==='middle'):null,
    uniformCellPadding:table?new Set(cells.map(el=>getComputedStyle(el).padding)).size===1:null,
    ellipsisCount:textButtons.filter(el=>getComputedStyle(el).textOverflow==='ellipsis'&&el.scrollWidth>el.clientWidth).length,
    invitationRows:rows.length,invitationWidths:rows.map(el=>Math.round(el.getBoundingClientRect().width)),
    allRequestsGet:state.requests.every(r=>r.method==='get'),requestCount:state.requests.length,ready:actualScreen==='matches'?document.body.textContent.includes('Trận #900'):actualScreen==='password'?Boolean(document.querySelector('main form')):actualScreen==='profile'?document.body.textContent.includes('Người chơi thử offline'):isTeam?rows.length===2:actualScreen==='seasons'?Boolean(table)||document.querySelectorAll('article').length===3:screen==='invitations-empty'?document.body.textContent.includes('Không có lời mời đang chờ'):rows.length===2};
  return summary;
};
setTimeout(()=>{
  const summary=window.measureAccountGeometry();
  const output=document.createElement('script');output.type='application/json';output.id='fixture-geometry';output.textContent=JSON.stringify(summary);document.body.append(output);
},3000);
