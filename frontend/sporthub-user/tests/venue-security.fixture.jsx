// Standalone MOCK ONLY. Never import into application routes.
import React from 'react';
import {createRoot} from 'react-dom/client';
import {MemoryRouter,Routes,Route} from 'react-router-dom';
import client from '@/config/axiosClient';
import VenueDetailPage from '@/admin/pages/venue-detail';
import {saveVenueFacilityIds} from '@/services/venueService';
import '../src/index.css';

const venue={id:7,name:'Cơ sở kiểm thử offline',ownerId:3,phoneNumber:'0000000000',city:'Kiểm thử',district:'Kiểm thử',address:'Dữ liệu giả lập',
  description:'Không có metadata server',openTime:'06:00:00',closeTime:'23:00:00',isActive:true,imageUrl:''};
window.securityFixture={scope:'MOCK_ONLY_NO_API_NO_DATABASE',requests:[],fetches:[],denied:false,venue};
localStorage.setItem('accessToken','synthetic-browser-session');localStorage.setItem('user','synthetic-browser-user');
saveVenueFacilityIds(7,[1],Date.now());
window.fetch=async (...args)=>{window.securityFixture.fetches.push(String(args[0]));throw Error('Unexpected fetch in offline fixture');};
client.defaults.adapter=async config=>{
  window.securityFixture.requests.push({method:config.method,url:config.url});
  if(config.method==='put'){
    await new Promise(r=>setTimeout(r,120));
    if(window.securityFixture.denied){const error=new Error('Synthetic permission denial');error.config=config;error.response={status:403,data:{},headers:{},config};throw error;}
    Object.assign(venue,JSON.parse(config.data));return {status:204,data:null,headers:{},config};
  }
  const data=config.url==='/venues/7'?{...venue}:config.url==='/sports'?[{id:1,name:'Cầu lông'}]:[];
  return {status:200,data,headers:{},config};
};
createRoot(document.getElementById('root')).render(<MemoryRouter initialEntries={['/admin/venues/7']}><Routes><Route path="/admin/venues/:id" element={<VenueDetailPage/>}/></Routes></MemoryRouter>);
