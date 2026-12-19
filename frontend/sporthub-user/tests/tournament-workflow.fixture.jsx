// MOCK ONLY. The axios adapter below never opens an API connection, even outside the runner.
import React,{useState} from 'react';
import {createRoot} from 'react-dom/client';
import client from '@/config/axiosClient';
import {Dialog,DialogContent,DialogTitle,DialogDescription} from '@/components/ui/dialog';
import {TournamentMatchWorkflow,TournamentRegistrationWorkflow} from '@/admin/components/tournament-workflow';
import * as api from '@/services/venueService';
import '@/index.css';
if(import.meta.env.MODE!=='development')throw new Error('Development fixture only');
const params=new URLSearchParams(location.search),registration=params.get('screen')==='registration';
if(registration){
  const claims=btoa(JSON.stringify({exp:Math.floor(Date.now()/1000)+3600,permissions:['REGISTER_TOURNAMENT']}));
  localStorage.setItem('accessToken','eyJhbGciOiJub25lIn0.'+claims+'.fixture');
}
const fixture=window.fixture={requests:[],unknown:[],failStart:false,denied:false,
  match:{matchId:301,tournamentId:7,team1Id:10,team2Id:20,status:'SCHEDULED',tournamentStatus:'ONGOING',ranked:true,bracketType:'ROUND_ROBIN',groupName:'A',selectedUserIds:[],players:[{userId:1,tournamentTeamId:10,eligible:true,displayName:'Cầu thủ Một'},{userId:2,tournamentTeamId:20,eligible:true,displayName:'Cầu thủ Hai'},{userId:3,tournamentTeamId:20,eligible:false,displayName:'Cầu thủ Ba'}]},
  tournament:{id:7,status:'REGISTRATION_OPEN',registrationStart:'2000-01-01',registrationEnd:'2100-01-01',maxTeams:8,registeredTeamsCount:0,approvedTeamsCount:0},registrations:[]};
client.defaults.adapter=async config=>{
  const body=typeof config.data==='string'?JSON.parse(config.data):config.data;
  fixture.requests.push({method:config.method,path:config.url,body});let data;
  const fail=status=>{throw Object.assign(new Error('MOCK response'),{isAxiosError:true,response:{status,data:status===403?{message:'Bạn không còn quyền thực hiện thao tác này.'}:{},config},config});};
  if(fixture.denied)fail(403);
  if(config.url==='/matches/301/start-roster')data=structuredClone(fixture.match);
  else if(config.url==='/matches/301/start'){
    if(fixture.failStart){fixture.match.players[0].eligible=false;fail(409);}
    await new Promise(r=>setTimeout(r,250));fixture.match.status='IN_PROGRESS';fixture.match.selectedUserIds=body.userIds;data={success:true,code:'Started'};
  }else if(config.url==='/matches/301/sportsmanship'){
    fixture.match.sportsmanshipTeam1Penalty=body.team1Penalty;fixture.match.sportsmanshipTeam2Penalty=body.team2Penalty;fixture.match.sportsmanshipConfirmedAt=new Date().toISOString();data={matchId:301,...body,status:'Confirmed'};
  }else if(config.url==='/matches/301/result'){
    fixture.match.status='COMPLETED';fixture.match.kind=body.kind==='NORMAL'?(body.team1Score===body.team2Score?'DRAW_WITH_TIEBREAK':'NORMAL_WIN_LOSS'):body.kind;
    fixture.match.score1=body.team1Score??null;fixture.match.score2=body.team2Score??null;fixture.match.winner=body.tieBreakWinnerTeamId||(body.forfeitingTeamId===10?20:10);data={message:'MOCK ONLY'};
  }else if(config.url==='/tournaments/7')data={...fixture.tournament};
  else if(config.url==='/tournaments/7/registrations'&&config.method==='get')data=structuredClone(fixture.registrations);
  else if(config.url==='/tournaments/7/registrations'&&config.method==='post'){
    const r={id:9,teamId:body.teamId,status:'PENDING',nominatedUserIds:body.userIds,frozenRoster:[]};fixture.registrations.push(r);fixture.tournament.registeredTeamsCount++;data={...r};
  }else if(config.url==='/tournaments/7/registrations/9')data=structuredClone(fixture.registrations[0]);
  else if(config.url==='/tournaments/7/registrations/9/roster'){fixture.registrations[0].nominatedUserIds=body.userIds;data={...fixture.registrations[0]};}
  else if(config.url==='/tournaments/7/registrations/9/review'){
    const r=fixture.registrations[0];r.status=body.approve?'APPROVED':'REJECTED';r.frozenRoster=body.approve?r.nominatedUserIds.map(userId=>({userId,ratingPointsSnapshot:0,rankTierSnapshot:'IRON'})):[];fixture.tournament.approvedTeamsCount=Number(body.approve);data={...r};
  }else if(config.url==='/tournaments/7/status'){fixture.tournament.status=body.status;data={...fixture.tournament};}
  else{fixture.unknown.push(config.url);throw new Error('Unexpected MOCK request');}
  return {data,status:200,headers:{},config};
};
function Fixture(){
  const [open,setOpen]=useState(false),[busy,setBusy]=useState(false),[tournament,setTournament]=useState({...fixture.tournament});
  const permitted=params.get('denied')!=='1';
  return <main className="mx-auto max-w-4xl space-y-4 p-4"><h1 className="text-xl font-bold">Tournament QA — MOCK ONLY</h1>{registration?
    <TournamentRegistrationWorkflow tournament={tournament} canManage={permitted} onChanged={async()=>setTournament(await api.getTournament(7))}/>:
    <><button className="rounded-lg border p-3" onClick={()=>setOpen(true)}>Mở trận thử</button><Dialog open={open} onOpenChange={value=>{if(!busy)setOpen(value);}}><DialogContent className="sm:max-w-3xl" showCloseButton={!busy}><DialogTitle>Trận thử hợp đồng</DialogTitle><DialogDescription>Dữ liệu mô phỏng, không có API hoặc database thật.</DialogDescription><TournamentMatchWorkflow matchId={301} canManage={permitted} onBusy={setBusy}/></DialogContent></Dialog></>}
  </main>;
}
createRoot(document.getElementById('root')).render(<Fixture/>);
