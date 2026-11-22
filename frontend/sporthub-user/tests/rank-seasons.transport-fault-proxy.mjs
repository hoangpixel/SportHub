// Isolated transport fault only. Every response originates at the real Program.cs API.
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const repo=fileURLToPath(new URL('../../..',import.meta.url));
const folder=path.resolve(process.argv[2]||'');
if(!folder.startsWith(path.join(repo,'.local-database','rank-seasons-phase11')+path.sep))throw new Error('Owned scenario folder required.');
const scenario=JSON.parse(fs.readFileSync(path.join(folder,'scenario-values.json'),'utf8'));
const endpoint=`/api/rank-seasons/${scenario.SeasonId}/finalize`;
let used=false;
const server=http.createServer((request,response)=>{
  if(!request.url?.startsWith('/api/')){response.writeHead(404);response.end();return;}
  let armed=false;
  try{const state=JSON.parse(fs.readFileSync(path.join(folder,'transport-fault-arm.json'),'utf8'));armed=state.seasonId===scenario.SeasonId&&state.enabled===true;}catch{}
  const fault=armed&&!used&&request.method==='POST'&&request.url===endpoint;
  const upstream=http.request({host:'127.0.0.1',port:5190,path:request.url,method:request.method,headers:{...request.headers,host:'localhost:5190'}},result=>{
    if(!fault){response.writeHead(result.statusCode||502,result.headers);result.pipe(response);return;}
    const chunks=[];result.on('data',chunk=>chunks.push(chunk));result.on('end',()=>{
      const bytes=Buffer.concat(chunks);let body;try{body=JSON.parse(bytes.toString('utf8'));}catch{}
      if(result.statusCode===200&&body?.code==='Finalized'){
        used=true;
        fs.writeFileSync(path.join(folder,'transport-fault-result.json'),JSON.stringify({Scope:'OWNED_E2E_TRANSPORT_ONLY',SeasonId:scenario.SeasonId,UpstreamStatus:200,Outcome:body.code,AuditId:body.auditId,EvidenceFingerprint:body.evidenceFingerprint,ResponseDroppedAfterCommit:true}));
        // Withhold the committed response until the actual client timeout.
        // Closing a reusable socket lets Chromium transparently retry the POST.
        // No response bytes or fabricated status are sent to the browser.
      }else{response.writeHead(result.statusCode||502,result.headers);response.end(bytes);}
    });
  });
  upstream.on('error',()=>response.destroy());request.pipe(upstream);
});
server.listen(5192,'127.0.0.1');
