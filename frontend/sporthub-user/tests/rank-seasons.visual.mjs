// Explicit, isolated visual fixture server. Never connects to a database or the real API.
// Run: node tests/rank-seasons.visual.mjs ; open http://localhost:5179/admin/rank-seasons
import { createServer } from 'vite';
import { fileURLToPath } from 'node:url';
const now = Date.now(), iso = days => new Date(now + days*86400000).toISOString();
const season = (id, number, status) => ({id,sportId:3,sportName:'Cầu lông',seasonNumber:number,name:`SportHub · Mùa ${number}`,status,startAt:iso(status==='UPCOMING'?10:-40),endAt:iso(status==='ACTIVE'?20:status==='UPCOMING'?40:-10),version:status==='UPCOMING'?1:3,enrollmentActivatedAt:status==='UPCOMING'?null:iso(-39),closedAt:status==='CLOSED'?iso(-9):null,voidedAt:status==='VOIDED'?iso(-9):null});
const seasons = [season(9,5,'ACTIVE'),season(10,6,'UPCOMING'),season(8,4,'CLOSING'),season(7,3,'CLOSED'),season(6,2,'VOIDED')];
const row = n => ({userId:n,position:n,ratingPoints:650-n,rankTier:'DIAMOND',rankedMatches:12,wins:8,losses:3,draws:1});
const page = (items,q) => {const p=Number(q.get('page')||1),size=Number(q.get('size')||20);return {total:items.length,page:p,size,items:items.slice((p-1)*size,p*size)};};
const jwt = `e30.${Buffer.from(JSON.stringify({exp:Date.now()/1000+3600,nameid:'1',role:'ADMIN',permission:['MANAGE_RANK_SEASONS']})).toString('base64url')}.VISUAL_FIXTURE_ONLY`;
const server = await createServer({root:fileURLToPath(new URL('..',import.meta.url)),server:{host:'127.0.0.1',port:5179,strictPort:true},define:{'import.meta.env.VITE_API_BASE_URL':JSON.stringify('http://localhost:5179/__fixture/api')},plugins:[{
  name:'rank-season-visual-fixtures',
  transformIndexHtml(html) {return html.replace('<head>',`<head><script>localStorage.setItem('accessToken',${JSON.stringify(jwt)});localStorage.setItem('user',JSON.stringify({id:1,username:'visual-fixture',fullName:'Người chơi thử nghiệm'}));</script>`);},
  configureServer(vite) {vite.middlewares.use('/__fixture/api',async(req,res)=>{
    const u=new URL(req.url,'http://localhost'),p=u.pathname,q=u.searchParams;
    const body=await new Promise(resolve=>{let s='';req.on('data',d=>s+=d);req.on('end',()=>resolve(s?JSON.parse(s):{}));});
    let data={},status=200;
    if(p==='/sports')data=[{id:3,name:'Cầu lông'},{id:4,name:'Bóng đá'}];
    else if(p==='/users/me')data={id:1,username:'visual-fixture',email:'visual@example.test',fullName:'Người chơi thử nghiệm',roles:['ADMIN']};
    else if(p==='/rank-seasons/scheduler')data={enabled:false,pollIntervalSeconds:60,batchSize:50,instanceId:'visual-local-instance',lastTick:{completedAtUtc:iso(0),cancelled:false,items:[{seasonId:9,action:'ACTIVATE',outcome:'Transitioned',changed:true}]},productionFinalizeEnabled:false};
    else if(p.includes('readiness')){const selected=seasons.find(s=>p.includes(`/${s.id}/`));data={capturedAtUtc:iso(0),dataReadiness:'BLOCKED_EMPTY_SEASON_POLICY',seasonId:selected?.id,status:selected?.status,version:selected?.version,activationProof:iso(-39),activity:'A_ENROLLED_NO_STARTED_MATCH',enrollmentCount:65,boundMatchCount:0,observedUnboundWalkovers:0,pendingMatchCount:0,completedMatchCount:0,evidenceConsistent:false,candidateGateEligible:false,emptyVoidReviewEligible:selected?.status==='CLOSING',findings:[{code:'EMPTY_SEASON',detail:'Mùa rỗng cần quyết định VOID của quản trị viên; không reset Elo.',blocksEvidence:true}],ranks:{...page([],q)},matches:{...page([],q)},...(!selected?page([{id:3,dataReadiness:'BLOCKED_EMPTY_SEASON_POLICY',seasonCount:5,matchCount:0,findings:[]}],q):{})};}
    else if(p==='/rank-seasons' && req.method==='POST'){const s={...body,id:11,status:'UPCOMING',version:1};seasons.unshift(s);data={code:'Created',seasonId:11,changed:true};status=201;}
    else if(p==='/rank-seasons'){let rows=seasons.filter(s=>(!q.get('sportId')||s.sportId===Number(q.get('sportId')))&&(!q.get('status')||s.status===q.get('status')));const cat=q.get('category');if(cat)rows=rows.filter(s=>({current:['ACTIVE','CLOSING'],upcoming:['UPCOMING'],history:['CLOSED','VOIDED']}[cat]||[]).includes(s.status));data=page(rows,q);}
    else if(p.startsWith('/rank-seasons/')){const s=seasons.find(s=>s.id===Number(p.split('/')[2]));if(!s){status=404;}else if(req.method==='POST'){const action=p.split('/')[3];s.status=action==='void'?'VOIDED':action==='close'?'CLOSING':'ACTIVE';s.version++;if(action==='void')s.voidAudit={id:44,actorUserId:1,reason:body.reason,voidedAt:iso(0),policyId:'EMPTY_SEASON_VOID_V1',emptyClassification:'A'};data={code:action==='void'?'Voided':'Transitioned',changed:true};}else data={season:s,voidAudit:s.voidAudit||null,lifecycleAudits:{total:2,page:Number(q.get('auditPage')||1),size:10,items:[{id:1,source:'MANUAL',actorUserId:1,previousStatus:null,newStatus:'UPCOMING',previousVersion:0,newVersion:1,occurredAt:iso(-45)},{id:2,source:'SCHEDULER',actorUserId:null,previousStatus:'UPCOMING',newStatus:'ACTIVE',previousVersion:1,newVersion:2,occurredAt:iso(-39)}]}};}
    else if(p==='/season-rankings/me')data=page(seasons.map(s=>({season:s,dataStatus:{ACTIVE:'CURRENT',CLOSING:'PROVISIONAL_CLOSING',CLOSED:'FINAL',VOIDED:'VOIDED_NO_ACHIEVEMENT',UPCOMING:'SCHEDULED'}[s.status],current:['ACTIVE','CLOSING'].includes(s.status)?row(1):null,final:s.status==='CLOSED'?{...row(1),nextSeasonInitialRating:324}:null})),q);
    else if(p.endsWith('/seasons'))data=page(seasons,q);
    else if(p.startsWith('/season-rankings/')){const s=p.endsWith('/current')?seasons[0]:seasons.find(s=>s.id===Number(p.split('/')[3]));data={season:s,dataStatus:s.status==='CLOSED'?'FINAL':['VOIDED','UPCOMING'].includes(s.status)?s.status==='VOIDED'?'VOIDED_NO_ACHIEVEMENT':'SCHEDULED':'CURRENT',sort:'RatingPoints DESC, UserId ASC',...page(['VOIDED','UPCOMING'].includes(s.status)?[]:Array.from({length:65},(_,i)=>row(i+1)),q)};}
    res.writeHead(status,{'Content-Type':'application/json; charset=utf-8'});res.end(JSON.stringify(data));
  });}
}]});
await server.listen();console.log('Visual fixtures only: http://localhost:5179 — no DB, no real API.');
