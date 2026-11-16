import { useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { Trophy, Plus, ArrowLeft, Activity } from 'lucide-react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Textarea } from '@/components/ui/textarea';
import { Dialog, DialogContent, DialogTitle, DialogDescription, DialogFooter } from '@/components/ui/dialog';
import { seasonService as api } from '@/services/seasonService';
import { getPublicSports } from '@/services/sportService';
import { createSeasonPayload, runSeasonCommand, seasonAction, seasonError, seasonLabels, voidReason } from '@/services/season-contract';
import { localDate, ReadState, SeasonPager, SeasonStatus, SeasonSummary, useSeasonRead } from '@/components/shared/season-ui';
import { showToast } from '@/services/toast';

const selectClass = 'h-10 rounded-lg border border-input bg-background px-3 text-sm w-full';
const sportsRead = () => getPublicSports().then(r => r.data);
export function SeasonFilters({ sports, sportId, onSport }) {
  return <label className="space-y-1 text-sm font-medium">Môn thể thao<select className={selectClass} aria-label="Môn thể thao" value={sportId} onChange={e => onSport(e.target.value)}><option value="">Tất cả môn</option>{sports.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}</select></label>;
}
export function CreateSeasonDialog({ open, close, sports, onCreated, onError }) {
  const [form, setForm] = useState({ sportId:'', seasonNumber:'', name:'', startAt:'', endAt:'' });
  const [busy, setBusy] = useState(false), [error, setError] = useState('');
  const lock = useRef(false);
  async function submit(e) {
    e.preventDefault(); if (lock.current) return;
    let payload; try { payload = createSeasonPayload(form); } catch (err) { setError(err.message); return; }
    lock.current = true; setBusy(true); setError('');
    try {
      const result = await api.create(payload);
      if (!['Created','AlreadyExists'].includes(result.code)) throw new Error(`Kết quả không xác định: ${result.code}`);
      showToast(result.httpStatus === 201 ? 'Đã tạo mùa.' : 'Mùa đã tồn tại, đã tải lại.', 'success');
      onCreated(); close();
    } catch (err) { setError(err.response ? seasonError(err) : err.message); onError(err); }
    finally { lock.current = false; setBusy(false); }
  }
  return <Dialog open={open} onOpenChange={value => { if (!value && !busy) close(); }}><DialogContent className="max-h-[90vh] overflow-y-auto" showCloseButton={!busy}>
    <DialogTitle>Tạo mùa xếp hạng</DialogTitle><DialogDescription>Nhập giờ địa phương ({Intl.DateTimeFormat().resolvedOptions().timeZone}). Tỉ lệ chuyển mùa cố định 50% theo chính sách; việc tạo mùa không reset Elo.</DialogDescription>
    <form onSubmit={submit} className="space-y-4"><SeasonFilters sports={sports} sportId={form.sportId} onSport={sportId => setForm({ ...form, sportId })}/>
      {[['seasonNumber','Số mùa','number'],['name','Tên mùa','text'],['startAt','Bắt đầu (giờ địa phương)','datetime-local'],['endAt','Kết thúc (giờ địa phương)','datetime-local']].map(([key,label,type]) => <div key={key} className="space-y-1"><Label htmlFor={key}>{label}</Label><Input id={key} type={type} required min={type === 'number' ? 1 : undefined} maxLength={key === 'name' ? 150 : undefined} value={form[key]} onChange={e => setForm({ ...form, [key]:e.target.value })}/></div>)}
      {error && <p role="alert" className="text-destructive">{error}</p>}<DialogFooter><Button type="button" variant="outline" disabled={busy} onClick={close}>Hủy</Button><Button type="submit" disabled={busy}>{busy ? 'Đang tạo…' : 'Tạo mùa'}</Button></DialogFooter>
    </form></DialogContent></Dialog>;
}
export default function RankSeasonsPage() {
  const [sportId, setSport] = useState(''), [status, setStatus] = useState(''), [category, setCategory] = useState(''), [search, setSearch] = useState(''), [page, setPage] = useState(1), [create, setCreate] = useState(false), [denied, setDenied] = useState(null);
  const sports = useSeasonRead(sportsRead);
  const list = useSeasonRead(() => api.list({ sportId:sportId || undefined, status:status || undefined, category:category || undefined, page, size:20 }), [sportId,status,category,page]);
  const failure = denied || list.error;
  const forbidden = failure?.response?.status === 403;
  const items = (list.data?.items || []).filter(s => `${s.name} ${s.seasonNumber}`.toLocaleLowerCase().includes(search.toLocaleLowerCase()));
  const change = setter => value => { setter(value); setPage(1); };
  return <div className="space-y-6"><header className="flex flex-wrap items-center justify-between gap-4"><div><p className="text-sm font-semibold text-primary flex items-center gap-2"><Trophy size={18}/> Quản trị xếp hạng</p><h1 className="text-3xl font-bold mt-2">Mùa xếp hạng</h1><p className="text-muted-foreground mt-2">Theo dõi vòng đời mùa theo từng môn thể thao.</p></div>{!forbidden && <Button onClick={() => setCreate(true)}><Plus size={16}/> Tạo mùa</Button>}</header>
    {forbidden ? <ReadState error={failure} retry={() => { setDenied(null); list.retry(); }}/>: <>
    <div className="flex flex-wrap gap-3"><Link className="text-primary underline" to="/admin/rank-seasons/readiness">Đánh giá readiness</Link><Link className="text-primary underline" to="/admin/rank-seasons/scheduler">Giám sát scheduler</Link></div>
    <Card><CardContent className="space-y-5"><div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4"><SeasonFilters sports={sports.data || []} sportId={sportId} onSport={change(setSport)}/><label className="text-sm space-y-1">Nhóm<select aria-label="Nhóm mùa" className={selectClass} value={category} onChange={e => change(setCategory)(e.target.value)}><option value="">Tất cả</option><option value="current">Hiện tại</option><option value="upcoming">Sắp diễn ra</option><option value="history">Lịch sử</option></select></label><label className="text-sm space-y-1">Trạng thái<select aria-label="Trạng thái mùa" className={selectClass} value={status} onChange={e => change(setStatus)(e.target.value)}><option value="">Tất cả</option>{Object.entries(seasonLabels).map(([key,label]) => <option key={key} value={key}>{label}</option>)}</select></label><label className="text-sm space-y-1">Tìm trong trang hiện tại<Input aria-label="Tìm trong trang hiện tại" value={search} onChange={e => setSearch(e.target.value)}/></label></div>
      {sports.error && <ReadState error={sports.error} retry={sports.retry}/>}
      <p className="text-xs text-muted-foreground">Bộ lọc môn/nhóm/trạng thái và phân trang do máy chủ xử lý. Tìm tên/số mùa chỉ áp dụng trên trang hiện tại. Chi tiết trận và readiness được tải khi mở mùa.</p>
      <ReadState loading={list.loading} error={list.error} retry={list.retry} empty={!!list.data && !items.length}/>
      {list.data && <><div className="overflow-x-auto"><table className="w-full text-left text-sm"><thead><tr className="border-b">{['Mùa','Môn','Trạng thái','Thời gian địa phương','Enrollments','Phiên bản','Chi tiết'].map(t => <th scope="col" className="p-3" key={t}>{t}</th>)}</tr></thead><tbody>{items.map(s => <tr key={s.id} className="border-b hover:bg-muted/40"><td className="p-3 font-semibold">#{s.seasonNumber} · {s.name}</td><td className="p-3">{sports.data?.find(x => x.id === s.sportId)?.name || `#${s.sportId}`}</td><td className="p-3"><SeasonStatus status={s.status}/></td><td className="p-3 whitespace-nowrap">{localDate(s.startAt)}<br/>{localDate(s.endAt)}</td><td className="p-3">{s.enrollmentCount ?? '—'}</td><td className="p-3">v{s.version}</td><td className="p-3"><Link className="text-primary underline" to={`/admin/rank-seasons/${s.id}`}>Xem mùa #{s.seasonNumber}</Link></td></tr>)}</tbody></table></div><SeasonPager {...list.data} onPage={setPage}/></>}
    </CardContent></Card><CreateSeasonDialog open={create} close={() => setCreate(false)} sports={sports.data || []} onCreated={list.retry} onError={err => { if (err.response?.status === 403) { setDenied(err); setCreate(false); } }}/></>}
  </div>;
}
export function LifecycleAudit({ audits }) {
  return <div className="overflow-x-auto"><table className="w-full text-sm text-left"><caption className="text-left font-semibold py-3">Lịch sử chuyển trạng thái</caption><thead><tr className="border-b">{['Nguồn / Actor','Chuyển trạng thái','Phiên bản','Thời điểm địa phương'].map(t => <th key={t} scope="col" className="p-2">{t}</th>)}</tr></thead><tbody>{audits.items.map(a => <tr className="border-b" key={a.id}><td className="p-2">{a.source === 'SCHEDULER' ? 'Scheduler (hệ thống)' : `Manual · User #${a.actorUserId}`}</td><td className="p-2">{a.previousStatus || 'Tạo mới'} → {a.newStatus}</td><td className="p-2">{a.previousVersion} → {a.newVersion}</td><td className="p-2">{localDate(a.occurredAt)}</td></tr>)}</tbody></table>{audits.total === 0 && <p className="py-3 text-muted-foreground">Chưa có audit chuyển trạng thái; các luồng cũ có thể không có audit.</p>}</div>;
}
export function RankSeasonDetailPage() {
  const { id } = useParams();
  return <SeasonDetail key={id} id={id}/>;
}
export function SeasonDetail({ id }) {
  const [auditPage,setAuditPage] = useState(1), [action,setAction] = useState(null), [reason,setReason] = useState(''), [busy,setBusy] = useState(false), [commandError,setCommandError] = useState(null), [denied,setDenied] = useState(null), [readyOpen,setReadyOpen] = useState(false), [readyRevision,setReadyRevision] = useState(0), [ready,setReady] = useState(null), [fresh,setFresh] = useState(null);
  const lock = useRef(false);
  const detail = useSeasonRead(() => api.detail(id,{ auditPage, auditSize:10 }), [id,auditPage]);
  const sports = useSeasonRead(sportsRead);
  // A command refresh is awaited; its version supersedes the pre-command detail response.
  const data = fresh || detail.data, s = data?.season;
  async function refresh() { const next = await api.detail(id,{ auditPage, auditSize:10 }); setFresh(next); if (readyOpen) setReadyRevision(n => n+1); }
  async function refreshView() {
    if(lock.current)return;lock.current=true;setBusy(true);setCommandError(null);
    try { await refresh(); } catch(err) { setCommandError(err);if(err.response?.status===403)setDenied(err); }
    finally {lock.current=false;setBusy(false);}
  }
  async function submit(e) {
    e.preventDefault(); if (lock.current || !s) return;
    if (action === 'void') { try { voidReason(reason); } catch (err) { setCommandError(err); return; } }
    lock.current = true; setBusy(true); setCommandError(null);
    try {
      const result = await runSeasonCommand(() => action === 'void' ? api.void(id,reason) : api.transition(id,action,s.version), refresh);
      if (!['Transitioned','AlreadyActive','AlreadyClosing','Voided','AlreadyVoided'].includes(result.code)) throw new Error(`Không thực hiện được: ${result.code}`);
      showToast(({ Transitioned:'Đã chuyển trạng thái mùa.',AlreadyActive:'Mùa đã được kích hoạt.',AlreadyClosing:'Mùa đã ngừng nhận trận ranked mới.',Voided:'Đã hủy mùa, không reset Elo.',AlreadyVoided:'Mùa đã được hủy trước đó.' })[result.code]);setAction(null);
    } catch (err) { setCommandError(err); if (err.response?.status === 403) { setDenied(err); setAction(null); } if (err.response?.status === 409) { setAction(null); setReadyOpen(true); setReadyRevision(n => n+1); } }
    finally { setBusy(false); lock.current = false; }
  }
  const possible = seasonAction(s);
  const voidAllowed = s?.status === 'CLOSING' && ready?.version === s.version && ready.emptyVoidReviewEligible === true;
  return <div className="space-y-6"><div className="flex flex-wrap items-center justify-between gap-3"><Link className="text-primary inline-flex gap-2" to="/admin/rank-seasons"><ArrowLeft size={18}/> Danh sách mùa</Link>{!denied && <Button variant="outline" disabled={busy || detail.loading} onClick={refreshView}>Làm mới trạng thái mùa</Button>}</div><ReadState loading={!fresh && detail.loading} error={denied || detail.error} retry={() => {setDenied(null);setFresh(null);detail.retry();}}/>
    {s && !denied && <><Card><CardContent className="space-y-5"><SeasonSummary season={{ ...s,sportName:sports.data?.find(x => x.id === s.sportId)?.name }}/><dl className="grid sm:grid-cols-2 gap-3 text-sm">{[['Phiên bản',`v${s.version}`],['Proof enrollment',localDate(s.enrollmentActivatedAt)],['Đã chốt lúc',localDate(s.closedAt)],['VOID lúc',localDate(s.voidedAt)]].map(([k,v]) => <div key={k}><dt className="text-muted-foreground">{k}</dt><dd className="font-medium">{v}</dd></div>)}</dl>
      <p className="rounded-xl bg-muted p-4 text-sm">Ngừng nhận trận ranked mới chỉ chuyển sang CLOSING sau giờ kết thúc. Trận đã bắt đầu hợp lệ vẫn có thể hoàn tất. Chưa có snapshot/reset Elo; CLOSING cần được đối soát.</p>
      <div className="flex flex-wrap gap-3">{possible && <Button disabled={busy} onClick={() => {setAction(possible);setCommandError(null);}}>{possible === 'activate' ? 'Kích hoạt mùa' : 'Ngừng nhận trận ranked mới'}</Button>}<Button variant="outline" onClick={() => setReadyOpen(true)}>Xem readiness / điều kiện VOID</Button>{voidAllowed && <Button variant="destructive" disabled={busy} onClick={() => {setAction('void');setReason('');setCommandError(null);}}>Hủy mùa rỗng (VOID)</Button>}</div>
      {commandError && !action && <p role="alert" className="text-destructive">{commandError.response ? seasonError(commandError) : commandError.message}</p>}
      <LifecycleAudit audits={data.lifecycleAudits}/><SeasonPager total={data.lifecycleAudits.total} page={auditPage} size={10} onPage={p => {setFresh(null);setAuditPage(p);}}/>
      {data.voidAudit && <section aria-label="Audit VOID" className="rounded-xl border p-4 space-y-2"><h3 className="font-bold">Audit VOID #{data.voidAudit.id}</h3><p>Manual · User #{data.voidAudit.actorUserId} · {localDate(data.voidAudit.voidedAt)}</p><p>Lý do: {data.voidAudit.reason}</p><p>Chính sách: {data.voidAudit.policyId} · {data.voidAudit.emptyClassification}</p><p>Không reset Elo. Không có achievement snapshot.</p></section>}
    </CardContent></Card>{readyOpen && <ReadinessPanel id={id} revision={readyRevision} onData={setReady} onForbidden={setDenied}/>}
    <Dialog open={!!action} onOpenChange={value => {if(!value && !busy)setAction(null);}}><DialogContent showCloseButton={!busy}><DialogTitle>{action === 'void' ? 'Xác nhận VOID terminal' : action === 'close' ? 'Ngừng nhận trận ranked mới' : 'Xác nhận kích hoạt mùa'}</DialogTitle><DialogDescription>{s.name} · {sports.data?.find(x => x.id === s.sportId)?.name || `Môn #${s.sportId}`} · phiên bản {s.version}. {action === 'void' ? 'Không thể hoàn tác. Không reset Elo, không tạo season achievement snapshot.' : action === 'close' ? 'Các trận đã bắt đầu hợp lệ vẫn có thể hoàn tất. Chưa tạo snapshot hoặc reset Elo.' : 'Backend sẽ kiểm tra thời gian, enrollment và điều kiện hiện tại.'}</DialogDescription><form onSubmit={submit} className="space-y-4">{action === 'void' && <div className="space-y-2"><Label htmlFor="void-reason">Lý do hủy mùa (1–500 ký tự)</Label><Textarea id="void-reason" required maxLength={500} value={reason} onChange={e => setReason(e.target.value)}/></div>}{commandError && <p role="alert">{commandError.response ? seasonError(commandError) : commandError.message}</p>}<DialogFooter><Button variant="outline" type="button" disabled={busy} onClick={() => setAction(null)}>Hủy</Button><Button type="submit" disabled={busy}>{busy ? 'Đang xử lý…' : 'Xác nhận'}</Button></DialogFooter></form></DialogContent></Dialog>
    </>}
  </div>;
}
export function Findings({ findings = [] }) { return <ul className="space-y-2 text-sm">{findings.map((f,i) => <li className="rounded-lg border p-3 break-words" key={i}><strong>{f.blocksEvidence ? 'Chặn: ' : 'Thông tin: '}{f.code}</strong><p>{f.detail}</p></li>)}</ul>; }
export function ReadinessView({ data }) {
  return <div className="space-y-4"><p className="font-semibold">{data.dataReadiness}</p><p className="text-sm text-muted-foreground">Đánh giá lúc {localDate(data.capturedAtUtc)}. Readiness là thông tin đánh giá, không phải quyền finalize.</p>{data.seasonId && <><dl className="grid sm:grid-cols-2 gap-3 text-sm">{[['Proof',localDate(data.activationProof)],['Phân loại hoạt động',data.activity],['Evidence nhất quán',data.evidenceConsistent ? 'Có' : 'Chưa'],['Candidate finalize',data.candidateGateEligible ? 'Đủ evidence cho candidate gate' : 'Chưa đủ'],['Enrollments',data.enrollmentCount],['Trận gắn mùa',data.boundMatchCount],['Trận hoàn tất',data.completedMatchCount],['Trận pending',data.pendingMatchCount],['Walkover quan sát',data.observedUnboundWalkovers]].map(([k,v]) => <div key={k}><dt className="text-muted-foreground">{k}</dt><dd>{v}</dd></div>)}</dl><Findings findings={data.findings}/>{data.ranks?.items.map(r => <section key={r.id}><p className="text-sm font-semibold">Rank #{r.id} · User #{r.userId}</p><Findings findings={r.findings}/></section>)}{data.matches?.items.map(m => <section key={m.id}><p className="text-sm font-semibold">Trận #{m.id} · {m.status}</p><Findings findings={m.findings}/></section>)}</>}{data.items?.map(s => <section className="rounded-xl border p-4 space-y-2" key={s.id}><h3 className="font-bold">Môn #{s.id} · {s.dataReadiness}</h3><p>{s.seasonCount} mùa · {s.matchCount} trận</p><Findings findings={s.findings}/></section>)}</div>;
}
function ReadinessPanel({ id, revision, onData, onForbidden }) {
  const [page,setPage] = useState(1);
  const state = useSeasonRead(() => api.readiness(id,{page,size:10}),[id,page,revision]);
  useEffect(() => { onData?.(state.data); if(state.error?.response?.status===403)onForbidden?.(state.error); },[state.data,state.error]);
  return <Card><CardContent className="space-y-4"><div className="flex justify-between gap-3"><h2 className="font-bold flex items-center gap-2"><Activity size={18}/> Readiness</h2><Button variant="outline" onClick={state.retry} disabled={state.loading}>Làm mới đánh giá</Button></div><ReadState {...state}/>{state.data && <><ReadinessView data={state.data}/><SeasonPager total={id ? Math.max(state.data.ranks.total,state.data.matches.total) : state.data.total} page={page} size={10} onPage={setPage}/></>}</CardContent></Card>;
}
export function RankReadinessPage() { return <div className="space-y-6"><h1 className="text-2xl font-bold">Đánh giá readiness</h1><p className="text-muted-foreground">Chỉ tải khi mở hoặc làm mới. Không có quyền finalize từ màn hình này.</p><ReadinessPanel/></div>; }
export function SchedulerView({ data }) { return <div className="space-y-4"><p className="font-bold">Scheduler: {data.enabled ? 'Đang bật' : 'Đã tắt'}</p><p>Chu kỳ: {data.pollIntervalSeconds} giây · Batch: {data.batchSize}</p><p className="break-all">Instance: {data.instanceId}</p><p>Tick gần nhất: {localDate(data.lastTick?.completedAtUtc)}</p>{data.lastTick && <><p>{data.lastTick.items.filter(i => i.changed).length} chuyển trạng thái · {data.lastTick.items.filter(i => i.outcome.startsWith('BLOCKED')).length} bị chặn · {data.lastTick.cancelled ? 'Tick bị hủy' : 'Tick hoàn tất'}</p><ul className="space-y-2 text-sm">{data.lastTick.items.map((i,n) => <li className="border rounded-lg p-3" key={n}>Mùa #{i.seasonId} · {i.action} · {i.outcome}</li>)}</ul></>}<p className="text-sm text-muted-foreground">Chỉ giám sát instance trả lời request, không đại diện toàn cluster. Scheduler mặc định tắt. Production finalize chưa mở.</p></div>; }
export function RankSchedulerPage() { const state = useSeasonRead(api.scheduler); return <div className="space-y-6"><h1 className="text-2xl font-bold">Giám sát scheduler</h1><Card><CardContent className="space-y-4"><Button variant="outline" onClick={state.retry} disabled={state.loading}>Làm mới trạng thái</Button><ReadState {...state}/>{state.data && <SchedulerView data={state.data}/>}</CardContent></Card></div>; }
