import { useEffect, useRef, useState } from 'react';
import { Button } from '@/components/ui/button';
import { Card, CardContent } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import * as api from '@/services/venueService';
import { commandGate, matchCapabilities, matchStates, nextTournamentStatus, nominatedUsers, resultCommand, startCommand, tournamentError, tournamentStates } from '@/services/tournament-workflow';

const selectClass='h-10 w-full rounded-lg border bg-background px-3 text-foreground';
export function TournamentMatchWorkflow({matchId,canManage,onChanged,onBusy,externalBusy=false}) {
  const [state,setState]=useState(null),[loading,setLoading]=useState(true),[error,setError]=useState(null),[busy,setBusy]=useState(false),[intent,setIntent]=useState(null);
  const [users,setUsers]=useState([]),[draft,setDraft]=useState({kind:'NORMAL',team1Score:0,team2Score:0,tieBreakType:'',tieBreakWinnerTeamId:'',reason:'',forfeitingTeamId:''});
  const gate=useRef(commandGate()),generation=useRef(0);
  async function read(){
    const request=++generation.current;setLoading(true);setState(null);
    try{const next=await api.getMatchStartRoster(matchId);if(request===generation.current){setState(next);setError(null);setUsers([]);if(next.status==='COMPLETED')setIntent(null);}return next;}
    catch(e){if(request===generation.current){setState(null);setError(e);}throw e;}
    finally{if(request===generation.current)setLoading(false);}
  }
  useEffect(()=>{if(canManage)read().catch(()=>{});else setLoading(false);return()=>{generation.current++;};},[matchId,canManage]);
  const available=matchCapabilities(state,canManage),disabled=busy||externalBusy||loading||!!intent;
  const change=(key,value)=>setDraft(d=>({...d,[key]:value}));
  async function submit(original){
    if(gate.current.running||externalBusy)return;
    try{
      await gate.current.run(async()=>{
        setBusy(true);onBusy?.(true);setError(null);
        try{return await (original.action==='start'?api.startMatch(matchId,original.body):api.recordMatchResult(matchId,original.body));}
        catch(e){if(!e.response)setIntent(original);throw e;}
      },async()=>{await read();await onChanged?.();});
      setIntent(null);
    }catch(e){setError(e);if(e.response)setIntent(null);if(e.response?.status===403||e.response?.status===404)setState(null);}
    finally{setBusy(false);onBusy?.(false);}
  }
  function start(){try{submit({action:'start',body:startCommand(state,users,canManage)});}catch(e){setError(e);}}
  function result(){try{submit({action:'result',body:resultCommand(state,draft,canManage)});}catch(e){setError(e);}}
  if(!canManage)return <p role="status">Bạn cần quyền quản lý trận đấu để xem đội hình và thực hiện thao tác.</p>;
  return <section aria-label="Quy trình trận đấu" className="space-y-4">
    {loading&&<p role="status">Đang đọc trạng thái và đội hình đã chốt…</p>}
    {error&&<div role="alert" className="rounded-lg border border-destructive/40 p-3">{error.response||error.isAxiosError?tournamentError(error):error.message}</div>}
    <Button variant="outline" disabled={busy||externalBusy} onClick={()=>read().catch(()=>{})}>Đọc lại trạng thái trận</Button>
    {intent&&<div role="alert" className="space-y-2 rounded-lg border p-3"><p>Chưa xác nhận kết quả gửi. Không tạo yêu cầu khác; đọc lại trạng thái hoặc gửi lại đúng yêu cầu trước đó.</p><Button disabled={busy||externalBusy||!state} onClick={()=>submit(intent)}>Gửi lại yêu cầu đã xác nhận</Button></div>}
    {state&&<>
      <p role="status" className="font-semibold">Trận: {matchStates[state.status]||'Trạng thái chưa hỗ trợ'} · Giải: {tournamentStates[state.tournamentStatus]||state.tournamentStatus}</p>
      <p className="text-sm text-muted-foreground">{state.ranked?'Trận xếp hạng: máy chủ kiểm tra mùa, dữ liệu đầu mùa và Elo.':'Trận không xếp hạng: vẫn cần đội hình hợp lệ; không thay đổi Elo.'}</p>
      {available.completed?<p>Kết quả đã được ghi nhận bất biến: {state.score1??'—'} : {state.score2??'—'} · {state.kind==='DRAW_WITH_TIEBREAK'?'Hòa, có phân định thắng nhánh':state.kind==='FORFEIT'?'Bỏ cuộc sau khi bắt đầu':state.kind==='WALKOVER'?'Thắng không thi đấu':'Thắng / thua'}. Đội thắng nhánh #{state.winner}.</p>:<>
        {state.status==='SCHEDULED'&&<fieldset disabled={disabled} className="space-y-3 rounded-lg border p-3"><legend className="px-1 font-semibold">Bắt đầu trận và chọn người thi đấu</legend>
          <p className="text-sm">Chỉ chọn từ đội hình đăng ký đã được duyệt và chốt. Mỗi bên cần ít nhất một người; máy chủ xác minh lại điều kiện khi bắt đầu.</p>
          {[state.team1Id,state.team2Id].filter(Boolean).map(team=><fieldset key={team} className="space-y-2"><legend className="font-medium">Đội #{team}</legend>{state.players.filter(p=>p.tournamentTeamId===team).map(p=><label key={p.userId} className="flex items-center gap-2"><input type="checkbox" checked={users.includes(p.userId)} disabled={!p.eligible||disabled} onChange={e=>setUsers(u=>e.target.checked?[...u,p.userId]:u.filter(id=>id!==p.userId))}/><span>Người chơi #{p.userId}{!p.eligible?' — hiện không đủ điều kiện':''}</span></label>)}</fieldset>)}
          {!state.players.length&&<p role="status">Chưa có đội hình hợp lệ đã chốt cho cả hai đội. Hoàn tất đăng ký và duyệt đội hình trước.</p>}
          <Button disabled={disabled||!available.start} onClick={start}>Xác nhận bắt đầu trận</Button>
        </fieldset>}
        {state.status==='IN_PROGRESS'&&<p className="text-sm">Người thi đấu đã ghi nhận: {state.selectedUserIds.map(id=>'#'+id).join(', ')||'Không có dữ liệu'}. Không chỉnh đội hình sau khi bắt đầu.</p>}
        {(available.result||available.walkover)&&<fieldset disabled={disabled} className="space-y-3 rounded-lg border p-3"><legend className="px-1 font-semibold">Ghi kết quả</legend>
          <label className="block space-y-1"><span>Loại kết quả</span><select aria-label="Loại kết quả" className={selectClass} value={available.result?draft.kind:'WALKOVER'} onChange={e=>change('kind',e.target.value)}>{available.result?<><option value="NORMAL">Tỉ số (thắng, thua hoặc hòa)</option><option value="FORFEIT">Bỏ cuộc sau khi bắt đầu</option></>:<option value="WALKOVER">Thắng không thi đấu (trận chưa bắt đầu)</option>}</select></label>
          {available.result&&draft.kind==='NORMAL'?<>
            <div className="grid grid-cols-2 gap-3">{['team1Score','team2Score'].map((key,i)=><label key={key} className="space-y-1"><span>Tỉ số đội #{i===0?state.team1Id:state.team2Id}</span><Input type="number" min="0" max="2147483647" step="1" value={draft[key]} onChange={e=>change(key,e.target.value)}/></label>)}</div>
            {Number(draft.team1Score)===Number(draft.team2Score)&&<div className="space-y-3"><p>Trận hòa vẫn tính Elo HÒA. Cần phân định đội đi tiếp/thắng chung kết.</p><label className="block space-y-1"><span>Đội thắng phân định</span><select aria-label="Đội thắng phân định" className={selectClass} value={draft.tieBreakWinnerTeamId} onChange={e=>change('tieBreakWinnerTeamId',e.target.value)}><option value="">Chọn đội</option>{[state.team1Id,state.team2Id].map(id=><option key={id} value={id}>Đội #{id}</option>)}</select></label><label className="block space-y-1"><span>Hình thức phân định</span><Input maxLength={50} value={draft.tieBreakType} onChange={e=>change('tieBreakType',e.target.value)}/></label></div>}
          </>:<><p>Không tạo điểm Elo hoặc bộ đếm trận xếp hạng từ kết quả hành chính này.</p><label className="block space-y-1"><span>Đội bỏ cuộc</span><select aria-label="Đội bỏ cuộc" className={selectClass} value={draft.forfeitingTeamId} onChange={e=>change('forfeitingTeamId',e.target.value)}><option value="">Chọn đội</option>{[state.team1Id,state.team2Id].map(id=><option key={id} value={id}>Đội #{id}</option>)}</select></label><label className="block space-y-1"><span>Lý do (1–500 ký tự)</span><textarea className={selectClass+' h-20 py-2'} maxLength={500} value={draft.reason} onChange={e=>change('reason',e.target.value)}/></label></>}
          <Button disabled={disabled} onClick={()=>{if(!available.result){try{submit({action:'result',body:resultCommand(state,{...draft,kind:'WALKOVER'},canManage)});}catch(e){setError(e);}}else result();}}>Xác nhận ghi kết quả</Button>
        </fieldset>}
      </>}
    </>}
  </section>;
}

export function TournamentRegistrationWorkflow({tournament,canManage,onChanged}) {
  const [rows,setRows]=useState([]),[loading,setLoading]=useState(false),[busy,setBusy]=useState(false),[error,setError]=useState(null),[denied,setDenied]=useState(false);
  const [team,setTeam]=useState(''),[users,setUsers]=useState(''),[editing,setEditing]=useState(null);
  const [pending,setPending]=useState(null);
  const gate=useRef(commandGate()),generation=useRef(0);
  async function read(){
    const request=++generation.current;setLoading(true);setRows([]);
    try{const list=await api.getTournamentRegistrations(tournament.id);const full=await Promise.all(list.map(r=>api.getTournamentRegistration(tournament.id,r.id)));if(request===generation.current){setRows(full);setError(null);setDenied(false);}}
    catch(e){if(request===generation.current){setError(e);setRows([]);if(e.response?.status===403)setDenied(true);}throw e;}
    finally{if(request===generation.current)setLoading(false);}
  }
  useEffect(()=>{if(canManage)read().catch(()=>{});return()=>{generation.current++;};},[tournament.id,canManage]);
  async function mutate(action){
    if(gate.current.running)return;
    if(pending&&action!==pending.write)return;
    let acknowledged=false;
    try{await gate.current.run(async()=>{setBusy(true);setError(null);const result=await action();acknowledged=true;return result;},async()=>{await read();await onChanged?.();});setPending(null);setEditing(null);setUsers('');setTeam('');}
    catch(e){setError(e);if(!e.response&&!acknowledged)setPending({write:action});else setPending(null);if(e.response?.status===403){setDenied(true);setRows([]);}}
    finally{setBusy(false);}
  }
  function nominate(){try{const ids=nominatedUsers(users);if(!editing&&(!Number.isSafeInteger(Number(team))||Number(team)<=0))throw new Error('Nhập mã đội hợp lệ.');mutate(()=>editing?api.nominateTournamentRoster(tournament.id,editing,{userIds:ids}):api.registerTournamentTeam(tournament.id,{teamId:Number(team),userIds:ids}));}catch(e){setError(e);}}
  if(!canManage)return <p className="text-sm">Quy trình đăng ký và chốt đội hình cần quyền quản lý giải đấu.</p>;
  return <Card><CardContent className="space-y-4"><h2 className="text-lg font-bold">Đăng ký và chốt đội hình</h2><p>Trạng thái máy chủ: {tournamentStates[tournament.status]||tournament.status}. Chỉ người chơi đang hoạt động, là thành viên hợp lệ và đạt điều kiện của giải mới được duyệt.</p>
    {error&&<p role="alert">{error.response||error.isAxiosError?tournamentError(error):error.message}</p>}{loading&&<p role="status">Đang đọc đăng ký và đội hình…</p>}
    <Button variant="outline" disabled={busy} onClick={()=>read().catch(()=>{})}>Đọc lại danh sách đăng ký</Button>
    {pending&&<p role="alert">Kết quả ghi chưa được xác nhận. Đọc lại trạng thái; chỉ gửi lại đúng yêu cầu trước đó.</p>}
    {pending&&!denied&&!loading&&<Button disabled={busy} onClick={()=>mutate(pending.write)}>Gửi lại yêu cầu đăng ký đã xác nhận</Button>}
    {!denied&&<>
      <ul className="space-y-3">{rows.map(r=><li key={r.id} className="space-y-2 rounded-lg border p-3"><p className="font-medium">Đội #{r.teamId} · {r.status==='APPROVED'?'Đã duyệt và chốt':r.status==='REJECTED'?'Đã từ chối':'Chờ duyệt'}</p><p className="text-sm">{r.status==='APPROVED'?'Đội hình bất biến':'Danh sách đề cử'}: {(r.status==='APPROVED'?r.frozenRoster?.map(p=>p.userId):r.nominatedUserIds)?.map(id=>'#'+id).join(', ')||'Chưa có người chơi'}</p>
        {r.status==='PENDING'&&tournament.status==='REGISTRATION_OPEN'&&<div className="flex flex-wrap gap-2"><Button disabled={busy||loading||!!pending} onClick={()=>mutate(()=>api.reviewTournamentRegistration(tournament.id,r.id,true))}>Duyệt và chốt đội #{r.teamId}</Button><Button variant="outline" disabled={busy||loading||!!pending} onClick={()=>mutate(()=>api.reviewTournamentRegistration(tournament.id,r.id,false))}>Từ chối đội #{r.teamId}</Button><Button variant="outline" disabled={busy||loading||!!pending} onClick={()=>{setEditing(r.id);setTeam(String(r.teamId));setUsers(r.nominatedUserIds.join(', '));}}>Sửa đề cử đội #{r.teamId}</Button></div>}
      </li>)}</ul>
      {!loading&&!rows.length&&<p>Chưa có đăng ký.</p>}
      {tournament.status==='REGISTRATION_OPEN'&&<fieldset disabled={busy||loading||!!pending} className="space-y-3 rounded-lg border p-3"><legend>{editing?'Sửa danh sách chưa chốt':'Đăng ký đội và đề cử người chơi'}</legend><label className="block space-y-1"><span>Mã đội</span><Input type="number" min="1" step="1" disabled={!!editing} value={team} onChange={e=>setTeam(e.target.value)}/></label><label className="block space-y-1"><span>Mã thành viên đề cử, phân cách bằng dấu phẩy</span><Input value={users} onChange={e=>setUsers(e.target.value)}/></label><p className="text-sm">Mã phải thuộc thành viên của đội. Máy chủ xác minh điều kiện; mã được nhập không tự tạo quyền hoặc điều kiện thi đấu.</p><Button onClick={nominate}>{editing?'Lưu đề cử':'Đăng ký đội'}</Button>{editing&&<Button variant="outline" onClick={()=>{setEditing(null);setUsers('');setTeam('');}}>Hủy sửa đề cử</Button>}</fieldset>}
      {nextTournamentStatus[tournament.status]&&<Button disabled={busy||loading||!!pending} variant="outline" onClick={()=>{if(window.confirm('Xác nhận chuyển giải sang '+tournamentStates[nextTournamentStatus[tournament.status]]+'?'))mutate(()=>api.setTournamentStatus(tournament.id,nextTournamentStatus[tournament.status]));}}>Chuyển sang {tournamentStates[nextTournamentStatus[tournament.status]]}</Button>}
      <p className="text-sm text-muted-foreground">Sau khi đủ 8 đội đã duyệt: khóa đăng ký, sinh nhánh đấu rồi chuyển giải sang đang thi đấu. Đội hình đã chốt không thể sửa. Máy chủ kiểm tra ngày và mọi điều kiện ở từng thao tác.</p>
    </>}
  </CardContent></Card>;
}
