// Explicit, isolated visual fixture server. Never connects to a database or the real API.
// Run: node tests/rank-seasons.visual.mjs ; open http://localhost:5179/admin/rank-seasons
import { createServer } from 'vite';
import { fileURLToPath } from 'node:url';
import { readFileSync, statSync } from 'node:fs';
import path from 'node:path';
import { previewFixture } from './rank-seasons.preview-fixture.mjs';
const staticDir=process.env.SPORTHUB_VISUAL_DIST ? path.resolve(process.env.SPORTHUB_VISUAL_DIST) : null;
const now = Date.now(), iso = days => new Date(now + days*86400000).toISOString();
const season = (id, number, status) => ({id,sportId:3,sportName:'Cầu lông',seasonNumber:number,name:`SportHub · Mùa ${number}`,status,enrollmentCount:id===9?0:id===10?null:65,startAt:iso(status==='UPCOMING'?10:-40),endAt:iso(status==='ACTIVE'?20:status==='UPCOMING'?40:-10),version:status==='UPCOMING'?1:3,enrollmentActivatedAt:status==='UPCOMING'?null:iso(-39),closedAt:status==='CLOSED'?iso(-9):null,voidedAt:status==='VOIDED'?iso(-9):null});
let seasons,events;
function reset(){seasons=[{...season(9,5,'ACTIVE'),endAt:iso(-1),version:2},{...season(10,6,'UPCOMING'),sportId:4,sportName:'Bóng đá',startAt:iso(-1),endAt:iso(20),name:'Mùa_xếp_hạng_dành_cho_cộng_đồng_'.repeat(8).slice(0,150)},{...season(8,4,'CLOSING'),sportId:5,sportName:'Bóng rổ'},season(7,3,'CLOSED'),season(6,2,'VOIDED')];for(let n=12;n<34;n++)seasons.push(season(100+n,n,'CLOSED'));events=[];}
reset();
const row = n => ({userId:n,position:n,ratingPoints:650-n,rankTier:'DIAMOND',rankedMatches:12,wins:8,losses:3,draws:1});
const finalRow=n=>({...row(n),userId:n===61?1:100+n,ratingPoints:1000-n,rankTier:'CHALLENGER',nextSeasonInitialRating:Math.floor((1000-n)/2)});
const page = (items,q) => {const p=Number(q.get('page')||1),size=Number(q.get('size')||20);return {total:items.length,page:p,size,items:items.slice((p-1)*size,p*size)};};
const jwt = `e30.${Buffer.from(JSON.stringify({exp:Date.now()/1000+3600,nameid:'1',role:'ADMIN',permission:['MANAGE_RANK_SEASONS']})).toString('base64url')}.VISUAL_FIXTURE_ONLY`;
const fixturePlugin={
  name:'rank-season-visual-fixtures',
  transformIndexHtml(html,context) {
    const mode=new URL(context.originalUrl||'/', 'http://localhost:5179').searchParams.get('fixtureAuth');
    const claims={exp:Date.now()/1000+(mode==='expired'?-60:3600),nameid:'1',role:mode==='user'?'USER':'ADMIN',permission:!mode||mode==='manager'?['MANAGE_RANK_SEASONS']:[]};
    const fake=`e30.${Buffer.from(JSON.stringify(claims)).toString('base64url')}.VISUAL_FIXTURE_ONLY`;
    return html.replace('<head>',`<head><script>if(${JSON.stringify(!!mode)}||!sessionStorage.getItem('__rank_visual_seeded')){sessionStorage.setItem('__rank_visual_seeded','1');${mode==='anonymous'?"localStorage.removeItem('accessToken');":`localStorage.setItem('accessToken',${JSON.stringify(fake)});`}localStorage.setItem('user',JSON.stringify({id:1,username:'visual-fixture',fullName:'Người chơi thử nghiệm'}));}</script>`);
  },
  configureServer(vite) {vite.middlewares.use('/__fixture/api',async(req,res)=>{
    const u=new URL(req.url,'http://localhost'),p=u.pathname,q=u.searchParams;
    const body=await new Promise(resolve=>{let s='';req.on('data',d=>s+=d);req.on('end',()=>resolve(s?JSON.parse(s):{}));});
    let data={},status=200;
    if(p==='/__qa/reset'){reset();data={fixtureOnly:true};}
    else if(p==='/__qa/events')data=events;
    else if(p==='/__qa/stale'){seasons.find(s=>s.id===body.id).version++;data={fixtureOnly:true};}
    else {events.push({method:req.method,path:p,query:Object.fromEntries(q),...(req.method==='POST'?{body}:{})});}
    if(p.startsWith('/__qa/')){}
    else if(p==='/sports')data=[{id:3,name:'Cầu lông'},{id:4,name:'Bóng đá'},{id:5,name:'Bóng rổ'}];
    else if(p==='/users/me')data={id:1,username:'visual-fixture',email:'visual@example.test',fullName:'Người chơi thử nghiệm',roles:['ADMIN']};
    else if(p==='/rank-seasons/scheduler')data={enabled:false,pollIntervalSeconds:60,batchSize:50,instanceId:'visual-local-instance',lastTick:{instanceId:'visual-local-instance',startedAtUtc:iso(-1/1440),completedAtUtc:iso(0),enabled:false,cancelled:false,items:[{seasonId:9,sportId:3,action:'ACTIVATE',outcome:'Transitioned',changed:true},{seasonId:10,sportId:4,action:'ACTIVATE',outcome:'OVERDUE_REQUIRES_REVIEW',changed:false}]},productionFinalizeEnabled:false};
    else if(p.includes('readiness')){const selected=seasons.find(s=>p.includes(`/${s.id}/`));data={capturedAtUtc:iso(0),dataReadiness:'BLOCKED_EMPTY_SEASON_POLICY',seasonId:selected?.id,status:selected?.status,version:selected?.version,activationProof:iso(-39),activity:'A_ENROLLED_NO_STARTED_MATCH',enrollmentCount:65,boundMatchCount:0,observedUnboundWalkovers:0,pendingMatchCount:0,completedMatchCount:0,evidenceConsistent:false,candidateGateEligible:false,emptyVoidReviewEligible:selected?.status==='CLOSING',findings:[{code:'EMPTY_SEASON',detail:'Mùa rỗng cần quyết định VOID của quản trị viên; không reset Elo.',blocksEvidence:true}],ranks:{...page([],q)},matches:{...page([],q)},...(!selected?page([{id:3,installationProfile:'FRESH_OR_EXPLAINED_CARRY_FORWARD',dataReadiness:'BLOCKED_EMPTY_SEASON_POLICY',seasonCount:5,matchCount:0,findingCount:0,findings:[]}],q):{})};}
    else if(/^\/rank-seasons\/\d+\/finalize-preview$/.test(p)){
      const s=seasons.find(s=>s.id===Number(p.split('/')[2]));
      if(req.method!=='GET'){status=405;data={message:'Visual preview is read-only'};}
      else if(!s){status=404;data={message:'Season not found'};}
      else {data=previewFixture(s,q);if(!data){status=400;data={message:'Invalid page bounds'};}}
    }
    else if(p==='/rank-seasons' && req.method==='POST'){const s={...body,id:11,status:'UPCOMING',version:1};seasons.unshift(s);data={code:'Created',seasonId:11,changed:true};status=201;}
    else if(p==='/rank-seasons'){let rows=seasons.filter(s=>(!q.get('sportId')||s.sportId===Number(q.get('sportId')))&&(!q.get('status')||s.status===q.get('status')));const cat=q.get('category');if(cat)rows=rows.filter(s=>({current:['ACTIVE','CLOSING'],upcoming:['UPCOMING'],history:['CLOSED','VOIDED']}[cat]||[]).includes(s.status));data=page(rows,q);}
    else if(p.startsWith('/rank-seasons/')){const s=seasons.find(s=>s.id===Number(p.split('/')[2]));if(!s){status=404;}else if(req.method==='POST'){const action=p.split('/')[3];if(action!=='void' && body.expectedVersion!==s.version){res.writeHead(409,{'Content-Type':'application/json'});res.end(JSON.stringify({message:'Stale version fixture'}));return;}s.status=action==='void'?'VOIDED':action==='close'?'CLOSING':'ACTIVE';s.version++;if(action==='void')s.voidAudit={id:44,actorUserId:1,reason:body.reason,voidedAt:iso(0),policyId:'EMPTY_SEASON_VOID_V1',emptyClassification:'A'};data={code:action==='void'?'Voided':'Transitioned',changed:true};}else data={season:s,voidAudit:s.voidAudit||null,lifecycleAudits:{total:2,page:Number(q.get('auditPage')||1),size:10,items:[{id:1,source:'MANUAL',actorUserId:1,previousStatus:null,newStatus:'UPCOMING',previousVersion:0,newVersion:1,occurredAt:iso(-45)},{id:2,source:'SCHEDULER',actorUserId:null,previousStatus:'UPCOMING',newStatus:'ACTIVE',previousVersion:1,newVersion:2,occurredAt:iso(-39)}]}};}
    else if(p==='/season-rankings/me')data=page(seasons.map(s=>({season:s,dataStatus:{ACTIVE:'CURRENT',CLOSING:'PROVISIONAL_CLOSING',CLOSED:'FINAL',VOIDED:'VOIDED_NO_ACHIEVEMENT',UPCOMING:'SCHEDULED'}[s.status],current:['ACTIVE','CLOSING'].includes(s.status)?row(1):null,final:s.status==='CLOSED'?finalRow(61):null})),q);
    else if(p.endsWith('/seasons')){const term=(q.get('search')||'').trim();if((q.get('search')||'').length>150){status=400;data={message:'Search too long'};}else{const numeric=/^[0-9]+$/.test(term)&&Number(term)<=2147483647;data=page(seasons.filter(s=>s.sportId===Number(p.split('/')[3])&&(!term||s.name.toLocaleLowerCase().includes(term.toLocaleLowerCase())||numeric&&s.seasonNumber===Number(term))).sort((a,b)=>b.seasonNumber-a.seasonNumber||b.id-a.id),q);}}
    else if(p.startsWith('/season-rankings/')){const s=p.endsWith('/current')?seasons.find(s=>s.sportId===Number(p.split('/')[3]) && ['ACTIVE','CLOSING'].includes(s.status)):seasons.find(s=>s.id===Number(p.split('/')[3]));if(!s){res.writeHead(200,{'Content-Type':'application/json'});res.end(JSON.stringify({season:null,dataStatus:'NO_CURRENT_SEASON',sort:'RatingPoints DESC, UserId ASC',...page([],q)}));return;}data={season:s,dataStatus:s.status==='CLOSED'?'FINAL':['VOIDED','UPCOMING'].includes(s.status)?s.status==='VOIDED'?'VOIDED_NO_ACHIEVEMENT':'SCHEDULED':s.status==='CLOSING'?'PROVISIONAL_CLOSING':'CURRENT',sort:'RatingPoints DESC, UserId ASC',...page(['VOIDED','UPCOMING'].includes(s.status)?[]:Array.from({length:65},(_,i)=>s.status==='CLOSED'?finalRow(i+1):row(i+1)),q)};}
    res.writeHead(status,{'Content-Type':'application/json; charset=utf-8'});res.end(JSON.stringify(data));
  });
    if(staticDir)vite.middlewares.use((req,res,next)=>{
      const url=new URL(req.url,'http://localhost:5179');const candidate=path.resolve(staticDir,'.'+decodeURIComponent(url.pathname));
      if(!candidate.startsWith(staticDir+path.sep))return next();
      try{if(statSync(candidate).isFile()){const mime={'.js':'text/javascript','.css':'text/css','.png':'image/png','.svg':'image/svg+xml','.webp':'image/webp','.jpg':'image/jpeg','.ico':'image/x-icon'}[path.extname(candidate)]||'application/octet-stream';res.writeHead(200,{'Content-Type':mime});res.end(readFileSync(candidate));return;}}catch{}
      if(url.pathname.startsWith('/assets/')){res.writeHead(404);res.end();return;}
      if(!path.extname(url.pathname)){res.writeHead(200,{'Content-Type':'text/html; charset=utf-8'});res.end(fixturePlugin.transformIndexHtml(readFileSync(path.join(staticDir,'index.html'),'utf8'),{originalUrl:req.url}));return;}next();
    });
  }
};
const fixturePort = Number(process.env.SPORTHUB_VISUAL_PORT || 5179);
const server = await createServer({root:fileURLToPath(new URL('..',import.meta.url)),server:{host:'127.0.0.1',port:fixturePort,strictPort:true},define:{'import.meta.env.VITE_API_BASE_URL':JSON.stringify(`http://localhost:${fixturePort}/__fixture/api`)},plugins:[fixturePlugin]});
await server.listen();console.log(`Visual fixtures only: http://localhost:${fixturePort} — no DB, no real API.`);
