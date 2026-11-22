// Synthetic visual data only; never calls a real API or creates an approval.
export function previewFixture(s, query) {
  const page=Number(query.get('page')||1),size=Number(query.get('size')||20);
  if(!Number.isInteger(page)||page<1||!Number.isInteger(size)||size<1||size>100)return null;
  const blockers=s.status==='CLOSING'?['EMPTY_SEASON_REQUIRES_VOID','CANDIDATE_EVIDENCE_REJECTED']:['NOT_CLOSING'];
  if(!s.enrollmentActivatedAt)blockers.push('MISSING_ACTIVATION_PROOF');
  return {seasonId:s.id,sportId:s.sportId,name:s.name,status:s.status,version:s.version,playerCount:65,
    completedMatchCount:0,pendingMatchCount:0,candidateGatePassed:false,blockers,expectedSnapshotCount:null,
    totalEloBefore:null,totalEloAfter:null,policyId:'RANK_SEASON_FINALIZATION_V1',evidenceFingerprint:'A'.repeat(64),
    capturedAtUtc:new Date().toISOString(),total:0,page,size,items:[],productionFinalizeEnabled:false,
    notice:'Đây là bản xem trước. Điều kiện chốt mùa sẽ được kiểm tra lại khi thực hiện.',operationalBlockers:['PRODUCTION_GATE_UNAVAILABLE']};
}
