import {AdminReadState} from '@/admin/components/admin-read-state';
import { versionText } from '@/services/season-admin-copy';
import { useState } from 'react';
import { Card, CardContent } from '@/components/ui/card';
import { Button } from '@/components/ui/button';
import { RankTierBadge, EloValue } from '@/components/shared/rank-tier';
import { SeasonPager, SeasonStatus, localDate, useSeasonRead } from '@/components/shared/season-ui';
import { seasonService } from '@/services/seasonService';

export const previewBlockers = {
  NOT_CLOSING:'Mùa chưa ở giai đoạn đối soát cuối mùa.', END_NOT_REACHED:'Mùa chưa đến thời điểm kết thúc.',
  MISSING_ACTIVATION_PROOF:'Thiếu bằng chứng ghi nhận dữ liệu đầu mùa.', PENDING_MATCH:'Còn trận chưa hoàn tất.',
  EMPTY_SEASON_REQUIRES_VOID:'Mùa không có hoạt động xếp hạng hợp lệ; cần xem xét quy trình hủy mùa rỗng.',
  ENROLLMENT_UNVERIFIED:'Dữ liệu người chơi và thông số đầu mùa chưa khớp.',
  CANDIDATE_EVIDENCE_REJECTED:'Chứng cứ trận đấu, biên nhận hoặc dữ liệu đầu mùa chưa được xác minh đầy đủ. Hãy xem phần kiểm tra điều kiện.',
  SNAPSHOT_PLAN_INVALID:'Chưa thể lập bản ghi thành tích cuối mùa từ dữ liệu hiện tại.',
};
export function previewState(p) {
  if(p.status==='CLOSED')return 'Mùa đã chốt. Bản xem trước không thay thế thành tích cuối mùa đã lưu.';
  if(p.status==='VOIDED')return 'Mùa đã hủy, không tạo thành tích cuối mùa hoặc giảm Elo.';
  if(p.pendingMatchCount>0)return 'Mùa còn trận chưa hoàn tất.';
  if(p.blockers?.includes('EMPTY_SEASON_REQUIRES_VOID'))return 'Mùa rỗng cần xem xét quy trình hủy mùa.';
  return p.candidateGatePassed?'Dữ liệu đã được kiểm chứng. Hệ thống vẫn chưa cho phép chốt mùa.':'Dữ liệu chưa đủ điều kiện chốt mùa.';
}
export function PreviewProjection({ data:p, sportName, onPage, refresh }) {
  const terminal=['CLOSED','VOIDED'].includes(p.status);
  return <div className="space-y-5 min-w-0">
    <p className="break-words font-semibold">{p.name} · {sportName || `Môn #${p.sportId}`}</p>
    <div className="flex flex-wrap items-center gap-3 text-sm"><SeasonStatus status={p.status}/><span>Phiên bản dữ liệu: {versionText(p.version)}</span></div>
    <p role="status" className="rounded-xl border bg-muted/40 p-4 font-medium">{previewState(p)}</p>
    <p>Chức năng chốt mùa chưa được kích hoạt trên hệ thống này.</p>
    <p className="text-sm text-muted-foreground">Đây là bản xem trước. Điều kiện chốt mùa sẽ được kiểm tra lại khi thực hiện. Kiểm tra dữ liệu thành công không phải là quyền hoặc phê duyệt chốt mùa.</p>
    <dl className="grid grid-cols-2 gap-4 text-sm lg:grid-cols-4">{[
      ['Người chơi',p.playerCount],['Trận hoàn tất',p.completedMatchCount],['Trận chưa hoàn tất',p.pendingMatchCount],
      ['Số bản ghi thành tích cuối mùa dự kiến',p.expectedSnapshotCount ?? 'Chưa xác định'],
      ['Tổng Elo cuối mùa',p.totalEloBefore ?? 'Chưa xác định'],['Tổng Elo dự kiến sau giảm 50%',p.totalEloAfter ?? 'Chưa xác định'],
    ].map(([label,value])=><div key={label}><dt className="text-muted-foreground">{label}</dt><dd className="font-semibold tabular-nums">{value}</dd></div>)}</dl>
    {!terminal && p.blockers?.length>0 && <section aria-label="Vấn đề cần xử lý"><h4 className="font-semibold">Vấn đề cần xử lý</h4><ul className="list-disc pl-5 space-y-2 text-sm">{p.blockers.map(code=><li key={code}>{previewBlockers[code] || 'Có vấn đề dữ liệu chưa xác định. Cần quản trị viên đối soát.'}</li>)}</ul></section>}
    {!terminal && p.candidateGatePassed && <>
      <p className="text-sm text-muted-foreground">Thống kê dưới đây chỉ tính trong mùa này. Điểm dự kiến do máy chủ cung cấp; dữ liệu hiện tại chưa bị thay đổi.</p>
      <p className="text-xs text-muted-foreground sm:hidden">Cuộn ngang để xem điểm Elo và đầy đủ thống kê.</p>
      <div tabIndex={0} role="region" aria-label="Xếp hạng dự kiến, có thể cuộn ngang" className="overflow-x-auto rounded-lg focus-visible:outline-2 focus-visible:outline-ring"><table className="w-full min-w-[850px] text-left text-sm"><caption className="sr-only">Bảng xếp hạng dự kiến cuối mùa</caption>
        <thead><tr className="border-b">{['Hạng','Người chơi','Bậc cuối mùa','Elo cuối mùa','Elo sau giảm 50%','Trận','Thắng','Thua','Hòa'].map(label=><th scope="col" key={label} className="p-3 whitespace-nowrap">{label}</th>)}</tr></thead>
        <tbody>{p.items.map(r=><tr key={r.userId} className="border-b hover:bg-muted/40"><td className="p-3 tabular-nums font-semibold">#{r.finalPosition}</td><td className="p-3 whitespace-nowrap">Người chơi #{r.userId}</td><td className="p-3"><RankTierBadge tier={r.finalTier}/></td><td className="p-3"><EloValue value={r.finalRating} tier={r.finalTier}/></td><td className="p-3 font-semibold tabular-nums">{r.nextSeasonInitialRating}</td>{['rankedMatches','wins','losses','draws'].map(k=><td key={k} className="p-3 tabular-nums">{r[k]}</td>)}</tr>)}</tbody></table></div>
      {!p.items.length && <p>Chưa có người chơi trong trang này.</p>}
      <SeasonPager total={p.total} page={p.page} size={p.size} label="Phân trang kết quả xem trước" noun="người chơi" onPage={onPage}/>
    </>}
    <div className="flex flex-wrap items-center gap-3"><Button variant="outline" onClick={refresh}>Tải lại bản xem trước</Button><p className="text-sm text-muted-foreground">Thời điểm xem trước: {localDate(p.capturedAtUtc)}</p></div>
    <details className="rounded-lg border p-3 text-sm"><summary className="cursor-pointer rounded focus-visible:outline-2 focus-visible:outline-ring">Thông tin kỹ thuật</summary><dl className="mt-3 space-y-2 [overflow-wrap:anywhere]"><dt>Mã xác minh dữ liệu</dt><dd className="font-mono">{p.evidenceFingerprint}</dd><dt>Chính sách</dt><dd>{p.policyId}</dd></dl></details>
  </div>;
}
export function SeasonFinalizationPreview({ id, sportName, revision=0 }) {
  const [page,setPage]=useState(1), [reload,setReload]=useState(0);
  const read=useSeasonRead(()=>seasonService.preview(id,{page,size:20}),[id,page,revision,reload]);
  const refresh=()=>{setPage(1);setReload(n=>n+1);};
  return <Card><CardContent className="space-y-5 min-w-0"><h3 className="text-xl font-bold">Xem trước kết quả chốt mùa</h3>
    <AdminReadState loading={read.loading} error={read.error} retry={read.retry}/>
    {read.data && <PreviewProjection data={read.data} sportName={sportName} onPage={setPage} refresh={refresh}/>}
  </CardContent></Card>;
}
