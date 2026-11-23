# Rank Seasons — Release readiness checklist

DEVELOPMENT COMPLETE khác STAGING READY và PRODUCTION READY. Source/fixtures đạt không cấp phép deploy hoặc reset Elo thật. Scheduler Disabled và Production Finalize Unavailable tiếp tục là default.

Phase 15 có [guarded controlled runtime và real application E2E](../audits/rank-seasons-phase15-controlled-activation-report.md) chỉ trên `sporthub_rs_e2e_phase143b`. Kết quả đó không đánh dấu các prerequisites staging/production bên dưới là hoàn tất. Activation policy hiện tại từ chối production và source database; production vẫn cần review/release riêng. Azure rotation được owner xác nhận, còn credential history/secret-store deployment và least privilege phải được xác minh riêng.

## A. Development candidate

- Đối chiếu baseline Git, feature inventory A–R và findings trong [audit Phase 14](../audits/rank-seasons-phase14-release-audit.md).
- Official restore/Release, backend xUnit, Phase 13 wrapper cùng Phase 2–12 regression, EF/schema/trigger checks.
- Frontend tests/build, Edge general/monitoring/picker/pagination/rank palette/preview.
- Current account/strict grants/409, invalid evidence, rollback/idempotency/response-loss.
- Exact-ID cleanup, before/after content hashes/canonical schema, giữ 17 migrations.
- Không có P0/P1 còn mở trong phạm vi đã kiểm; P2/P3 có disposition.

Các mục này phải được kiểm lại ở lần release tiếp theo, không lấy PASS từ báo cáo cũ.

## B. Staging — chưa được cấp môi trường/phạm vi

| Điều kiện | Trạng thái | Evidence cần riêng |
|---|---|---|
| Target và dataset | NOT_EXECUTED | Environment/data/owners được phê duyệt |
| Actual schema/V003–V005/triggers | NOT_EXECUTED ngoài local | Read-only inventory đúng deployment/cutoff |
| Legacy provenance | NOT_EXECUTED dữ liệu thật | Proof/enrollment/sequence/receipt review, remediation được duyệt |
| DB application principal | NOT_VERIFIED | Least privilege; deny DELETE immutable snapshots/enrollments/audits |
| Backup consistency/retention/access | NOT_EXECUTED cho staging | Scope/cutoff, encryption, retention owner |
| Restore rehearsal | NOT_EXECUTED | Target cô lập được phép, không clone Phase 7 lịch sử |
| Representative workload/fault/restart | NOT_EXECUTED | Service/HTTP/transactional traffic và lost-response drills |
| Monitoring/alerting/audit retention | NOT_CONFIGURED tại deployment | Dashboards, alerts, incident owner và retention |

STAGING_REHEARSAL=NOT_EXECUTED; STAGING_READY=NO. Không tự tạo DB/clone, cấp quyền hoặc seed tài khoản thật.

## C. Production — review riêng

- [ ] Actual legacy review hoàn tất, không đổi UNKNOWN thành CLEAN vì local rỗng.
- [ ] Staging/restore/security controls có evidence và sign-off.
- [ ] Approved p95/p99/SLO, allocations, lock/deadlock/timeout budgets; không chọn thay người dùng.
- [ ] FINALIZE_RANK_SEASONS được review riêng, không auto-grant ADMIN/OWNER.
- [ ] Approved Season/version/hash/policy, maintenance window, backup cutoff và audit/recovery owners.
- [ ] Production DI promotion có code/security/release review riêng; không header/query/config bypass.
- [ ] Scheduler có approval riêng, không gọi finalize/VOID/reset.
- [ ] Mất HTTP response sau COMMIT: verify CLOSED + audit + snapshot hash/count rồi retry cùng intent, không reset bù.

PRODUCTION_READY=NO; PRODUCTION_PERFORMANCE_PASS=NO; REAL_LEGACY_REHEARSAL_VERIFIED=NO.

Read-only preflight: `scripts/verify-rank-seasons-phase13.ps1 -InspectOnly`. Full wrapper không truyền InspectOnly sẽ tạo owned fixtures trên loopback:3306/sporthub rồi cleanup. Không chạy initialize/migrate/clone/rehearse modes của runner cũ. Xử lý sự cố theo [finalization runbook](rank-seasons-finalization-runbook.md) và [performance/rollout review](rank-seasons-performance-and-rollout-readiness.md); không sửa immutable history để làm PASS.
