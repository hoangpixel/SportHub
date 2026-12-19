// Offline UI-only fixture. Adapter rejects everything except the simulated creation command.
import React,{useRef,useState} from 'react';
import {createRoot} from 'react-dom/client';
import {CreateSeasonDialog} from '@/admin/pages/rank-seasons';
import client from '@/config/axiosClient';
import '@/index.css';
if(import.meta.env.MODE!=='development')throw new Error('Development fixture only');
const state=window.createFixture={requests:[],created:0};
client.defaults.adapter=async config=>{
  if(config.method!=='post'||config.url!=='/rank-seasons')throw new Error('Unexpected offline fixture operation');
  state.requests.push(JSON.parse(config.data));
  await new Promise(r=>setTimeout(r,300));
  return {data:{code:'Created'},status:201,headers:{},config};
};
function Fixture(){const [open,setOpen]=useState(false),opener=useRef(null);return <main className="min-h-screen bg-background p-6 text-foreground"><p>OFFLINE FIXTURE — không có API/database thật</p><button ref={opener} className="mt-5 rounded-lg border p-3" onClick={()=>setOpen(true)}>Mở tạo mùa</button><CreateSeasonDialog open={open} close={()=>setOpen(false)} openerRef={opener} sports={new URLSearchParams(location.search).has('empty')?[]:[{id:901,name:'Football thử offline'}]} onCreated={()=>state.created++} onError={()=>{}}/></main>;}
createRoot(document.getElementById('root')).render(<Fixture/>);
