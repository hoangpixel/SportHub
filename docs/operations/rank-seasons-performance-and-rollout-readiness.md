# Rank Seasons — Performance và rollout readiness

Phase 13 chỉ tối ưu evidence reads và kiểm chứng trên localhost:3306/sporthub. **Production Finalize Unavailable; Scheduler Disabled.** Tài liệu này không phê duyệt promotion DI, cấp quyền, staging database mới hoặc restore. Clone Phase 7 lịch sử nằm ngoài phạm vi.

Phase 15 bổ sung controlled runtime chỉ trên `sporthub_rs_e2e_phase143b`; xem [activation runbook](rank-seasons-finalization-runbook.md) và [báo cáo](../audits/rank-seasons-phase15-controlled-activation-report.md). Các lệnh source-write bên dưới là bằng chứng lịch sử Phase 13, **không chạy trong Phase 15**, khi `sporthub` và `sporthub_rs_e2e` chỉ được đọc. Bounded measurements Phase 15 không thay matrix Phase 13 hoặc production SLO approval.

## Kiểm tra kỹ thuật hiện có

- [x] Graph operation-local trong transaction của caller; batch Match/receipt tối đa 256 IDs/command, parameterized, không cache qua request/transaction.
- [x] Preview READ ONLY/REPEATABLE READ; raw ADO và EF dùng cùng transaction. Không SaveChanges/approval/version/reset.
- [x] Giữ full-population proof, enrollment, sequence, roster/hash/count/selected-player, Team Elo V1, receipt/counter chain và unbound/pending rules.
- [x] Controlled finalize capture lại evidence dưới Sport → Season → UserId locks; không dùng preview làm approval. Các writer locks không đổi.
- [x] So graph/projection/fingerprint của batch và per-row reference trong cùng snapshot, cùng IDs. Snapshot/audit hash serialization không đổi.
- [x] Giữ API/permission/frontend GET-only; default unavailable gate; 17 migrations. Không thêm index khi chưa có bằng chứng cần thiết.

## Runner và bằng chứng

```powershell
# Chỉ inspect schema/model, không fixture/migration.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase13.ps1 -InspectOnly

# Restore/build/xUnit + tất cả source-only Phase 2–13 fixtures/regressions.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase13.ps1

# Matrix riêng sau build; không thay thế full regression.
dotnet run --project tests/SportHub.RankSeasons.Phase11.Verify -c Release -- --verify-phase13
```

Tất cả dùng preflight và exact-ID `rs_p11_` registry/recovery Phase 11. Không chạy initialize/migrate/clone modes. Nếu bị ngắt: giữ `parents.json`/`fixtures.json`, dùng `scripts/verify-rank-seasons-phase11.ps1 -RecoverRegistryFile <exact registry>`. Cleanup kiểm ownership/dependencies/FKs; không mở rộng DELETE. Đối chiếu content hashes + canonical schema sau cleanup, không reset AUTO_INCREMENT.

Đọc `phase12-performance.json`, `phase13-population.json`, `phase13-http-latency.json`, `phase13-explain-*.json`, case-results và cleanup-comparison trong artifact folder của runner. Không đưa dump, credentials, tokens hoặc PII vào Git/log. EF statement chỉ ghi SHA-256 template và execution duration, không parameters. MySQL session Questions bao gồm cả raw ADO; EF count riêng không được coi là tổng query count.

Matrix có resource bound rõ: 14/214/514 target players × empty/pending/1 NORMAL/7 NORMAL, ba sample/page size 1/20/100; Phase 12 giữ mixed DRAW/FORFEIT/WALKOVER và concurrent preview/result. Đây là first-in-run/warm samples, không server-cold benchmark: không flush buffer pool hoặc đổi DB config. So reference/batch cùng snapshot là loader comparison; service preview timing gồm permission + READ ONLY setup/restore; HTTP timing có JWT/current DB auth, MVC và serialization; finalize timing còn có fixture commit journal. Không trộn các số này thành một latency SLO.

Giới hạn còn lại: roster vẫn một query/Match; enrollment lookup CPU còn có các phép quét population; diagnostics vẫn quan sát graph database hiện hữu rồi lọc theo scope như trước. Chunking giới hạn SQL parameter list, không giới hạn tổng graph memory. Cần profile cardinality production trước thay đổi tiếp. Không giảm validation hoặc page 1 chỉ kiểm top N để làm số đo đẹp.

## Chưa được phê duyệt cho production

| Điều kiện | Trạng thái Phase 13 | Bằng chứng cần ở đợt riêng |
|---|---|---|
| Actual deployment inventory/model/V003–V005/FK/CHECK/triggers | NOT_EXECUTED ngoài local | Read-only inventory đúng deployment/cutoff |
| Legacy provenance, proof/enrollment/sequence/receipt | NOT_EXECUTED dữ liệu thật | Review/reconciliation plan; không auto-backfill |
| Writer/barrier coverage ở deployment | BLOCKED approval | Kiểm mọi writer, schema owner/direct SQL, version/lock ordering |
| App DB principal least privilege, deny DELETE immutable tables | NOT_EXECUTED | Review GRANTs principal thật; không coi local admin fixture user là bằng chứng |
| Backup consistency/encryption/access/retention | BLOCKED rollout approval | Backup đầy đủ scope và cutoff; retention ownership |
| Restore rehearsal | NOT_EXECUTED | Môi trường cô lập được phép riêng; không clone Phase 7 |
| Staging rehearsal | NOT_EXECUTED | Workload/data/traffic đại diện và fault/restart drills |
| p95/p99/performance SLO | NOT_APPROVED | Business/operations định nghĩa budgets, không chọn thay người dùng |
| Lock contention/deadlock/timeout budget | NOT_APPROVED | Nhiều writer, thời gian dài, monitoring và escalation |
| Monitoring/alerting | BLOCKED deployment setup | HTTP outcomes/latency, query/row reads, lock waits, audit integrity alerts |
| FINALIZE_RANK_SEASONS | BLOCKED grant approval | Review actor/intent/version/hash/policy; không auto-grant ADMIN/OWNER |
| Audit retention/incident response | BLOCKED operations approval | Retention, integrity checks, tamper investigation/runbook owners |
| Lost response sau COMMIT | VERIFIED synthetic only | Rehearsal staging; verify CLOSED + audit + snapshot hash/count; retry cùng intent, không reset bù |
| Production DI promotion | BLOCKED separate review | Code/approval riêng sau prerequisites; không config/header bypass |

Khi evidence/version stale: đọc lại và điều tra; không auto-retry mutation với version mới. Khi không rõ commit: kiểm durable decision và snapshots, không “rollback Elo” thủ công. Khi hash/audit lệch: dừng writes và review forward recovery, không sửa immutable history. Xem [finalization runbook](rank-seasons-finalization-runbook.md), [checklist preview/staging](../qa/rank-seasons-finalization-preview-checklist.md) và [báo cáo Phase 13](../audits/rank-seasons-phase13-report.md).
