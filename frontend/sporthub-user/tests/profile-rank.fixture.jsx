// Offline visual fixture only. No real account/API/database; real supplied PNG assets.
import React from 'react';
import {createRoot} from 'react-dom/client';
import {MemoryRouter} from 'react-router-dom';
import ProfilePage from '@/user/pages/profile';
import {RankBadge,RankEmblem} from '@/components/shared/rank-emblem';
import {Standings} from '@/components/shared/season-ui';
import {rankAssets} from '@/services/rank-assets';
import client from '@/config/axiosClient';
import '@/index.css';
if(import.meta.env.MODE!=='development')throw new Error('Offline fixture only');
const query=new URLSearchParams(location.search),state=window.rankFixture={requests:[]};
client.defaults.adapter=async config=>{
  state.requests.push({method:config.method,url:config.url});if(config.method!=='get')throw new Error('Offline fixture rejects writes');let data;
  if(config.url==='/users/me')data={id:901,username:'fixture',fullName:'Người chơi thử offline',email:'fixture@example.test',roles:['USER']};
  else if(config.url==='/sports')data=[{id:901,name:'Môn API A'},{id:902,name:'Môn API B'},{id:903,name:'Môn chưa có rank'}];
  else if(config.url==='/user-sport-ranks/me')data=query.has('empty')?[]:[{sportId:901,rankTier:'IRON',ratingPoints:23},{sportId:902,rankTier:'DIAMOND',ratingPoints:600}];
  else throw new Error('Unexpected offline read');
  return {data,status:200,headers:{},config};
};
createRoot(document.getElementById('root')).render(<MemoryRouter><div className="border-b p-2 text-center text-xs">OFFLINE FIXTURE — không phải API/dữ liệu thật</div><ProfilePage/><section aria-label="Mười logo rank" className="mx-auto grid max-w-6xl grid-cols-2 gap-4 p-5 sm:grid-cols-5">{Object.keys(rankAssets).map(tier=><div key={tier} className="rounded-xl border bg-card p-3 text-center"><RankBadge tier={tier} size="hero" className="flex-col"/><p className="mt-2 text-xs text-muted-foreground">{tier}</p></div>)}</section><section aria-label="Leaderboard offline" className="mx-auto max-w-6xl p-5"><Standings items={[{userId:901,position:99,rankTier:'DIAMOND',ratingPoints:600,rankedMatches:1,wins:1,losses:0,draws:0}]}/><RankEmblem tier="UNKNOWN"/></section></MemoryRouter>);
