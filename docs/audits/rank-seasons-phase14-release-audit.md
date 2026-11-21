# Rank Seasons Phase 14 — Release candidate audit

17/11/2026, Asia/Bangkok. Branch `feat/rank-seasons`, baseline HEAD `19b9ec337825f28132cd97de8109b7f690891ed4`. Working tree và diff ban đầu sạch (artifacts baseline tại `.local-database/rank-seasons-phase14/`). Đọc lại reports Phase 1–13, frontend QA, README, finalization/rollout/VOID/scheduler runbooks và đối chiếu source/verification hiện tại. Không lấy flags lịch sử làm bằng chứng cho lượt audit này.

```text
PHASE14_AUDIT_COMPLETE=YES
RELEASE_CANDIDATE_CODE_READY=YES
FRONTEND_TESTS_PASS=YES
BACKEND_TESTS_PASS=YES
MYSQL_REGRESSION_PASS=YES
SECURITY_REVIEW_PASS=YES
DATA_INTEGRITY_REVIEW_PASS=YES
FIXTURES_CLEANED=YES
STAGING_REHEARSAL_VERIFIED=NOT_EXECUTED
PRODUCTION_PERFORMANCE_PASS=NO
REAL_LEGACY_REHEARSAL_VERIFIED=NO
SCHEDULER_ENABLED_BY_DEFAULT=NO
PRODUCTION_FINALIZE_ENABLED=NO
```

YES về security/data integrity chỉ áp dụng source + synthetic development regression đã chạy, không chứng nhận deployment/principal/production controls. Staging/production vẫn bị chặn riêng.

## 1. Baseline và phạm vi

API .NET 10 tại `backend/SportHub.API/SportHub.API`; xUnit `backend/SportHub.API.Tests`; frontend React/Vite tại `frontend/sporthub-user`; source-only MySQL verifiers Phase 2–13 trong tests và PowerShell scripts. Physical preflight/verification được full wrapper thực hiện trước fixtures. Baseline cần xác nhận 17 migrations/34 tables, V003–V005/FK/CHECK/unique/immutable triggers, model không pending. Không tạo migration, không sửa DI/appsettings/secrets/lockfile hoặc engine nghiệp vụ.

Không startup ứng dụng vào database trong audit: Program seed Role/Permission ở mọi environment và Development thêm dummy data. Dùng minimal integration hosts được verifier tạo cho exact-owned fixtures; browser dùng fake JWT/mock-only loopback. Không clone Phase 7, database/clone mới, migrate/initialize/rehearse modes, DROP/TRUNCATE, backfill legacy, reset/grant user thật hoặc commit/push/merge/reset.

## 2. Feature inventory Phase 1–13

Code các nhóm dưới đã triển khai; test references là suites hiện hữu chạy lại trong audit. Khi một nhóm có policy/operational limitation, không hiểu “code complete” là production enabled.

| Nhóm / mục đích | Code và API/permission | Evidence/test | Dependencies / rủi ro còn lại |
|---|---|---|---|
| A. Auth/strict grants | CurrentAccountJwtEvents thay role/grant claims bằng current DB; Season MANAGE/FINALIZE riêng, không role fallback | xUnit + Phase 8/11 HTTP 401/403/expired/inactive/revocation/forged claims | JWT/config/principal deployment chưa certified; quyền Season không auto-grant ADMIN/OWNER |
| B. User rank/tier/Elo | UserSportRankService/Repository, RankTierCalculator, EloRatingService; `/api/user-sport-ranks` | Domain/xUnit, Phase 4/5, numeric extremes | Legacy public rank routes giữ contract cũ; Season routes là read model riêng; manual rank writes bị Season barrier chặn |
| C. Team Elo V1 | TeamEloPolicyV1; current selected team averages/full delta | Phase 4 2v2/2v3, selected/reserve/current rank/overflow | Không đổi K/threshold/machine tiers hoặc allocation policy |
| D. Ranked Start/Result | `/api/matches/{id}/start`, `/result`, MANAGE_MATCHES; actor từ claims + DB checks | Phase 3/4/5, freeze/provenance/races/retries | Sport→Season/Match/users locks; approved registration/frozen roster |
| E. Result semantics | NORMAL/DRAW/tie-break/FORFEIT/WALKOVER trong RankedMatchService | Phase 4/5/11/12 mixed brackets, final draw | Tie-break chỉ bracket; FORFEIT zero Elo/counters receipts; WALKOVER chưa start không bound activity |
| F. Create/Activate/Close | `/api/rank-seasons`, `/{id}/activate`, `/close`, MANAGE; version/409, lifecycle audit | Phase 8 CRUD/lifecycle/duplicate/overlap/concurrency | Close là CLOSING, không tự reset/CLOSED; UTC/period/proof restrictions |
| G. Enrollment/baseline | SeasonEnrollmentService activation + NEW_RANK trong transaction/barrier | Phase 5 carry-forward/new-rank/races; Phase 11 600→609→304 | Baseline không giả lập zero counters cho legacy; cumulative giữ nguyên |
| H. Sequence/receipts | ResultSequence commit order + immutable receipt constraints | Phase 5/6 missing/tamper/equal timestamps, physical guards | Direct privileged SQL nằm ngoài normal writer contract; DB privileges cần review riêng |
| I. Candidate validation | MatchEvidenceCompletionGate/RankReceiptEvidence, complete identity/chain/counters/frozen hash/policy | Phase 4–6/11/13 positive/negative/reference equivalence | Candidate pass không approval hoặc production enable |
| J. Empty VOID | `/{id}/void`, MANAGE + reason + locked evidence; immutable audit | Phase 7/8/11 empty A/B/C/pending/physical/audit/retry | Terminal không reset/achievement; không VOID để che legacy/unbound |
| K. Readiness/Scheduler | `/rank-seasons/readiness`, `/{id}/readiness`, `/scheduler`, MANAGE; lifecycle tick/monitor | Phase 6/8 + browser monitoring | Worker default false; chỉ UPCOMING→ACTIVE→CLOSING, không finalize/VOID/reset |
| L. Leaderboard/Profile | `/api/season-rankings/...`, public lists/boards; `/me` authenticated own actor; backend search/page | Phase 8→Phase 9/10.2 reads, frontend/browser | Live seasonal counters từ baseline; CLOSED immutable positions; không dùng legacy top50 sort |
| M. Badges/Elo UI | RankTierBadge/EloValue dùng chung; 10 Vietnamese tiers + neutral fallback | Frontend tests + Edge rank palette/contrast/reduced motion | Không copy Riot art; không fake Elo deltas hoặc đổi thresholds |
| N. Finalize preview | GET `/{id}/finalize-preview`, MANAGE; READ ONLY/RR, backend projection | Phase 11/13 content hashes/pages/concurrent result; browser preview | Không approval, không POST button; errors/revocation ẩn stale projection |
| O. Controlled finalize | POST `/{id}/finalize`, FINALIZE; expectedVersion/hash/ack, fresh locked evidence | Phase 11 current DB/JWT/stale/503/config-header-query/revocation | Production Unavailable; only test assembly OwnedCandidateGate có thể thành công |
| P. Snapshot/reset/audit | Existing engine: all ranks sorted rating DESC/UserId ASC, floor 50%, preserve counters, CLOSED + audit atomic | Phase 2/5/11 numeric/order/fault/concurrent/lost-response/next-season | CLOSED retry verify stored audit/snapshot hash, không compare later live ranks; no legacy fake audit |
| Q. Query scaling | Batched Match/history max256 IDs + operation-local graph reuse; same validation core, roster vẫn per Match | Phase 13 population/evidence matrix, ref/hash equality, EXPLAIN/HTTP/latency/allocations | Không loại toàn bộ N+1; memory proportional graph; không approved production SLO |
| R. Legacy/readiness | RankSeasonDiagnosticsService read-only, no-data/legacy categories + operational blockers | Phase 6/7 source/8/11/13 | Local empty không CLEAN production; actual legacy/restore/staging chưa thực hiện |

## 3. Security và data integrity review

- JWT signature/lifetime/credential version/current ACTIVE account; current DB grants được thay vào principal, không tin forged/stale role claims. Season MANAGE khác FINALIZE; Program generic role fallback và admin auto-grant loại trừ cả hai quyền Season. Không tuyên bố toàn bộ policy ngoài module là strict Season policy.
- Controller lấy actor từ claims; finalize body không được cung cấp rating/actor/time/approval. Expected version/evidence/ack validation, 409 không auto-retry mutation. Permission còn được FOR SHARE recheck/giữ đến commit, kể cả CLOSED retry.
- Sport/Season barriers và per-user order được giữ; batching không dùng cache ngoài transaction hoặc làm read-only query có FOR UPDATE. Preview READ ONLY/RR, stable pages/fingerprint; controlled command capture lại sau lock.
- Snapshot/reset/CLOSED/audit một commit, mọi fault rollback cả unit; response-loss retry dùng durable audit/snapshot hash và không double-reset. VOID không reset. Team Elo, baseline/cumulative semantics không thay đổi.
- EF guards chặn UPDATE baselines/snapshots và UPDATE/DELETE decision audits; DB UPDATE triggers/unique/FK/CHECK được verify. **DELETE của privileged DB owner vẫn có thể dùng cho exact fixture cleanup**; production application principal phải bị deny DELETE immutable tables. Đây là prerequisite chưa certified, không tuyên bố local admin là least privilege/tamper-proof.
- Candidate/diagnostics không auto-fix receipt/proof/sequence hoặc đổi invalid thành CLEAN. Closed historical rank không tính lại từ live Elo. Runtime DI vẫn Unavailable, UI GET-only; scheduler chỉ lifecycle, không auto-finalize.

Không tìm thấy P0/P1 mới trong source/fixture scope đã xem; không tương đương penetration test hoặc chứng nhận deployment production. Không in credentials/JWT hoặc truy cập dữ liệu thật ngoài scope.

## 4. Findings và thay đổi có bằng chứng

| ID | Priority | Evidence / tác động | Disposition |
|---|---|---|---|
| RC-01 | P2 | Shared visual server match generic detail route cho finalize-preview; live fixture probe trả season/lifecycleAudits, thiếu candidate/items | FIXED: explicit GET preview DTO/page bounds, POST preview 405, hai unit regression mới; before/after JSON artifacts |
| RC-02 | P2 | General browser activate/close dùng global status text, strict locator match 2 badges (summary + preview) khi fixture đúng | FIXED: scope assertion vào primary SeasonSummary h2; giữ mọi business assertion và chạy lại full matrix/flows |
| RC-03 | P3 | README ghi 24 tables và setup commands không tách read-only audit khỏi migration/startup writes | FIXED: RC note/schema baseline/link demo; giữ UTF-16LE BOM của README; chỉ docs, không chạy startup/migrations |
| RC-04 | P3 | Monitoring/rank/preview runners ghi vào historical artifact folder cố định | FIXED: optional validated single-name release output, defaults không đổi; actual release QA dùng folder mới |
| RC-05 | P3 | Detail/lifecycle audit cũ còn nhãn kỹ thuật như Proof enrollment/Manual/User/Actor | OPEN non-blocking copy backlog; nội dung preview/readiness chính đã Việt hóa; không refactor rộng trong audit |
| RC-06 | P2 | Roster per-Match queries, graph memory và diagnostics population scans còn giới hạn | OPEN, đã nêu Phase 13; cần workload/SLO deployment trước tối ưu tiếp, không bỏ validation |

P0/P1 open trong phạm vi đã audit: none observed. Deployment blockers là mục chưa kiểm chứng riêng, không hạ thành cosmetic findings để tuyên bố production-ready. Các runtime business/API/DI/migrations không đổi trong Phase 14.

## 5. Verification thực tế

Không lấy inspect-only 0 cases làm PASS. Frontend baseline 91 đã chạy; sau fixture fix có **93 tests PASS / 0 skip**, production build PASS. Backend **231 PASS / 1 SKIP** (external MySQL opt-in test có skip sẵn, không thêm skip). Official restore và Release 0 warnings/errors; Phase 13 wrapper exit 0; **17 nhóm/410 assertions PASS**, source-only Phase 8→2 và Phase 9/10.2 read contracts PASS; EF no pending model changes, physical schema/FK/CHECK/trigger checks và `git diff --check` PASS. Không giảm số test cũ.

Browser gồm general 6 routes, 4 widths light/dark + interaction flows; polish Admin/picker/pagination/stale/keyboard; monitoring readiness/scheduler; palette đủ10 tiers/contrast/reduced-motion; preview 8 states desktop/mobile light/dark. Edge context/profile riêng, vi-VN/Asia-Bangkok, only loopback mock origin; không real API/DB hoặc browser user. Browser artifacts mới tách historical snapshots.

| Existing Edge suite | Captures | Named flows | Kết quả |
|---|---:|---:|---|
| General 6 routes | 48 | 28 | PASS, failures=[] |
| Monitoring | 16 | 13 | PASS |
| Polish Admin/leaderboard | 24 | 6 | PASS |
| Rank palette/Profile/Admin | 24 | 2 | PASS, đủ10 tiers/fallback, contrast ≥4.5 và reduced motion |
| Preview | 32 | Các assertions trong 4 theme/viewport contexts | PASS, 0 axe violations, GET-only/page/refresh/keyboard/error/revocation |

Tổng 144 matrix captures, thêm flow/dialog screenshots. General axe chạy tại 1440/320 theo runner hiện hữu; các suites khác theo phạm vi axe đã định trong script. Không tuyên bố screen-reader manual certification hoặc browser trên staging thật. Đã mở xem trực tiếp mobile readiness dark và rank palette light. UI không có document overflow; bảng mobile cuộn trong region có keyboard focus/label.

Lượt general đầu với fixture đúng tìm thấy 2 strict-selector failures (RC-02), không page errors; giữ evidence thất bại và chạy lại đầy đủ vào directory mới sau sửa. Không dùng focused-only pass để thay full suite. Một lượt general bị ngắt chủ động trước đó để restart fixture server sau sửa source; không tính lượt ngắt là PASS.

### Artifact và cleanup

- `.local-database/rank-seasons-phase14/`: baseline-status/diff/head, `backend-verification.log`, `frontend-tests-final.log`, `frontend-build-final.log`, browser logs, `fixture-contract-before.json`/`fixture-contract-after.json`, `final-evidence-summary.json`. README giữ UTF-16LE BOM; backup/readable diff tại `README-before.md` và `readme-text-diff.txt`.
- Full backend run `.local-database/rank-seasons-phase11/20261117-144922_63757164096e4f50a9e3042cf0acb4d6/`: case-results (17/410, failures=[]), Phase 12/13 performance/reference/HTTP/EXPLAIN artifacts, exact journals, before/after diagnostics và cleanup-comparison Verified=true. Wrapper transcript `validation-20261117-214912-676.log`.
- Regression artifacts Phase 2–8 được ghi theo dòng Evidence trong backend log; các inspect-only runs 0 cases tách biệt verify runs. Không gọi clone modes.
- General verified `.local-database/rank-seasons-phase10/phase14-release-verified/browser-results.json`; failed prior run `phase14-release-final` giữ nguyên. Polish `.local-database/rank-seasons-phase10-2/phase14-release/results.json`.
- Monitoring/ranks/preview `.local-database/rank-seasons-phase14/release/{monitoring,ranks,preview}/results.json` và screenshots. Tất cả browser command exit 0 ở lượt cuối.

Owned MySQL fixtures cleanup bằng registry/FK/ownership guards: mọi content hashes + canonical schema before/after khớp, không reset AUTO_INCREMENT. Source cuối **17 migrations, 34 tables, 33 business tables 0 rows**, diagnostics NOT_ESTABLISHED_NO_DATA. Không đổi empty local thành CLEAN hoặc chứng nhận real legacy. Visual fixtures chỉ memory/mock state, không database cleanup hoặc real grants.

## 6. Readiness và bàn giao

**DEVELOPMENT COMPLETE / RELEASE CANDIDATE CODE READY=YES**, trong phạm vi đã audit và chế độ production finalize fail-closed. Có thể demo visual và verifier controlled; không demo reset/grants/restore/legacy apply trên real users. Không có thay đổi runtime UI/backend/API/Elo/DI hoặc migrations trong Phase 14; chỉ docs, visual fixture/test harness và regression bổ sung.

**STAGING READY=NO, STAGING_REHEARSAL=NOT_EXECUTED.** Không có environment/representative dataset/backup-restore/principal/monitoring rehearsal được cấp. **PRODUCTION READY=NO**: chưa approved SLO/p95/p99/lock budgets, real legacy review, operational permission/audit-retention/security approvals hoặc DI promotion. Clone Phase 7 không phải staging hiện tại.

Khuyến nghị bàn giao RC phát triển cùng giới hạn fail-closed; thực hiện checklist staging/production trong đợt riêng được phép. Không mở finalize/scheduler để làm demo trông hoàn chỉnh.

- [Release readiness checklist](../operations/rank-seasons-release-readiness-checklist.md)
- [Demo/test guide](../qa/rank-seasons-demo-and-test-guide.md)
- [Finalization runbook](../operations/rank-seasons-finalization-runbook.md)
- [Performance/rollout review](../operations/rank-seasons-performance-and-rollout-readiness.md)
