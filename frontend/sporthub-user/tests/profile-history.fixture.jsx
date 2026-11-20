// OFFLINE UI FIXTURE ONLY: no API/database, writes or actual account data.
import React from 'react';
import {createRoot} from 'react-dom/client';
import {MemoryRouter} from 'react-router-dom';
import ProfileHistoryPage from '@/user/pages/profile-history';
import client from '@/config/axiosClient';
import '@/index.css';
if(import.meta.env.MODE!=='development')throw new Error('Offline development fixture only');
const state=window.historyFixture={requests:[],fail:false,delay:20};
const season=id=>({id,sportId:901,sportName:'Môn thử offline',seasonNumber:id,name:`Mùa thử ${id} — tên dài để kiểm tra bố cục responsive`,status:'CLOSED',startAt:'2026-01-01T00:00:00Z',endAt:'2026-02-01T00:00:00Z'});
const standing={position:2,ratingPoints:47,rankTier:'IRON',rankedMatches:3,wins:3,losses:0,draws:0};
const entries=[901,902,903].map(id=>({season:season(id),dataStatus:'FINAL',final:standing,current:{...standing,ratingPoints:23}}));
client.defaults.adapter=async config=>{
  state.requests.push({method:config.method,url:config.url,params:config.params});
  if(config.method!=='get')throw new Error('Offline fixture rejects all writes');
  await new Promise(r=>setTimeout(r,state.delay));
  const params=config.params??{};let data;
  if(config.url==='/sports')data=[{id:901,name:'Môn thử offline'},{id:902,name:'Môn khác offline'}];
  else if(config.url.endsWith('/current'))data={season:season(901),dataStatus:'FINAL'};
  else if(config.url==='/season-rankings/me')data={total:entries.length,items:entries};
  else if(config.url.endsWith('/seasons')){const items=[901,902,903].map(season).filter(s=>!params.search||s.name.includes(params.search));data={total:items.length,page:1,size:20,items};}
  else if(config.url==='/ranked-matches/me'){
    if(state.fail)throw Object.assign(new Error('offline fixture error'),{response:{status:500}});
    const items=Array.from({length:13},(_,i)=>({matchId:900+i,tournamentId:900,rankSeasonId:params.rankSeasonId??901,sportId:params.sportId??901,roundName:'Vòng thử offline',playedAt:'2026-01-15T10:00:00Z',ownTeamId:901,opponentTeamId:902,ownTeamName:'Cặp đấu thử A',opponentTeamName:'Cặp đấu thử B',ownScore:2,opponentScore:params.result==='DRAW'?2:0,result:params.result||'WIN',wonTieBreak:params.result==='DRAW'?true:null,eloBefore:31,eloDelta:i===0?null:16,eloAfter:i===0?null:47,tierAfter:i===0?null:'IRON',ratingEvidence:i===0?'NOT_VERIFIED':'PERSISTED_RECEIPT'}));
    data={total:items.length,page:params.page,size:params.size,items:items.slice((params.page-1)*params.size,params.page*params.size)};
  }else throw new Error(`Unknown offline fixture path: ${config.url}`);
  return {data,status:200,headers:{},config};
};
createRoot(document.getElementById('root')).render(<MemoryRouter><div className="border-b p-2 text-center text-xs">OFFLINE FIXTURE — không phải dữ liệu người dùng thật</div><ProfileHistoryPage mode={new URLSearchParams(location.search).get('screen')==='seasons'?'seasons':'matches'}/></MemoryRouter>);
