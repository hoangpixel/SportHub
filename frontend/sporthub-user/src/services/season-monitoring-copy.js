// Presentation only. Machine values and API contracts remain unchanged.
export const diagnosticCopy = {
  CLEAN: ['Dữ liệu đã được xác minh', 'Các dữ liệu được kiểm tra trong mục này đã khớp.'],

  LEGACY_BASELINE_OBSERVED: [
    'Đã ghi nhận dữ liệu xếp hạng từ trước mùa',
    'Cần đối chiếu dữ liệu cũ với dữ liệu đầu mùa trước khi chốt kết quả.',
  ],

  MISSING_ACTIVATION_PROOF: [
    'Chưa xác minh quá trình khởi động mùa',
    'Xem chi tiết mùa và xác nhận dữ liệu khởi động.',
  ],
  MISSING_ENROLLMENT: [
    'Thiếu dữ liệu xếp hạng đầu mùa',
    'Một số người chơi chưa có dữ liệu đầu mùa để đối chiếu.',
  ],
  MISSING_SEASON_PROVENANCE: [
    'Chưa xác định trận đấu thuộc mùa nào',
    'Xem lại thông tin liên kết mùa của trận đấu.',
  ],
  MISSING_RESULT_SEQUENCE: [
    'Thiếu thứ tự ghi nhận kết quả trận đấu',
    'Chưa thể đối chiếu đầy đủ thứ tự thay đổi điểm Elo.',
  ],
  RECEIPT_CHAIN_MISMATCH: [
    'Lịch sử thay đổi Elo không khớp',
    'Cần kiểm tra chuỗi kết quả và điểm Elo được ghi nhận.',
  ],
  COUNTER_BASELINE_MISMATCH: [
    'Thống kê trận đấu không khớp dữ liệu đầu mùa',
    'Đối chiếu số trận, thắng, thua và hòa với dữ liệu đầu mùa.',
  ],
  WRONG_SPORT_OR_ROSTER: [
    'Thông tin môn hoặc danh sách thi đấu không hợp lệ',
    'Kiểm tra môn thể thao và người chơi trong trận.',
  ],
  PENDING_MATCH: ['Có trận đấu chưa hoàn tất', 'Xử lý kết quả các trận còn tồn đọng trước khi chốt mùa.'],
  EMPTY_SEASON: [
    'Mùa giải chưa có hoạt động thi đấu xếp hạng',
    'Quản trị viên cần xem xét mùa rỗng theo quy trình thủ công.',
  ],
  NOT_YET_ACTIVATED: ['Mùa giải chưa bắt đầu', 'Kiểm tra lịch bắt đầu và điều kiện khởi động mùa.'],
  SNAPSHOT_MISMATCH: [
    'Dữ liệu kết quả cuối mùa không khớp',
    'Cần đối chiếu bản ghi kết quả cuối mùa với dữ liệu xác minh.',
  ],
  VOIDED_WITHOUT_RESET: [
    'Mùa đã hủy, điểm Elo được giữ nguyên',
    'Mùa này không tạo thành tích cuối mùa và không giảm điểm Elo.',
  ],
  VOID_AUDIT_MISMATCH: ['Thông tin xác nhận hủy mùa không khớp', 'Xem lịch sử và lý do hủy mùa để kiểm tra.'],
  UNKNOWN_OR_UNVERIFIABLE: [
    'Chưa đủ thông tin để xác minh',
    'Cần kiểm tra thêm dữ liệu trước khi đưa ra quyết định.',
  ],
};

export const readinessCopy = {
  NOT_ESTABLISHED_NO_DATA: ['Chưa có dữ liệu để đánh giá', 'Chưa ghi nhận dữ liệu mùa giải để kiểm tra.'],
  BLOCKED_LEGACY_OR_INCONSISTENT: [
    'Cần đối chiếu dữ liệu',
    'Dữ liệu cũ hoặc dữ liệu không khớp cần được kiểm tra thêm.',
  ],
  BLOCKED_PENDING_MATCH: ['Có trận chưa hoàn tất', 'Cần xử lý các trận đấu còn tồn đọng.'],
  BLOCKED_EMPTY_SEASON_POLICY: [
    'Cần xem xét mùa rỗng',
    'Quản trị viên cần đánh giá hoạt động và quyết định cách xử lý mùa rỗng.',
  ],
  NOT_YET_READY: [
    'Chưa đủ điều kiện dữ liệu',
    'Còn điều kiện dữ liệu chưa được đáp ứng. Xem các ghi nhận kiểm tra để xử lý.',
  ],
  EVIDENCE_CONSISTENT: [
    'Dữ liệu xác minh nhất quán',
    'Các dữ liệu được kiểm tra đã khớp. Xem chi tiết mùa để kiểm tra điều kiện chốt hiện tại.',
  ],
  BLOCKED_OR_UNPROVEN: ['Cần xử lý hoặc xác minh thêm', 'Chưa đủ cơ sở để xác nhận dữ liệu mùa giải.'],
};

export const activityCopy = {
  A_ENROLLED_NO_STARTED_MATCH: 'Đã có dữ liệu đầu mùa, chưa có trận bắt đầu',
  B_NO_ENROLLMENT_NO_STARTED_MATCH: 'Chưa có dữ liệu đầu mùa và chưa có trận bắt đầu',
  C_WALKOVERS_ONLY_OBSERVED: 'Chỉ ghi nhận trường hợp đi tiếp không qua thi đấu',
  D_PENDING_OR_UNBOUND_ACTIVITY: 'Có trận chưa hoàn tất hoặc chưa gắn mùa',
  E_FORFEIT_ONLY_WITH_STARTED_MATCH: 'Các trận đã bắt đầu đều kết thúc do bỏ cuộc',
  RANKED_ACTIVITY: 'Đã có hoạt động thi đấu xếp hạng',
};

export const lifecycleCopy = {
  WAITING_FOR_START: 'Đang chờ đến lịch bắt đầu',
  DUE_FOR_LOCKED_ACTIVATION_RECHECK: 'Đến lịch bắt đầu, cần kiểm tra điều kiện',
  OVERDUE_REQUIRES_REVIEW: 'Quá hạn, cần xem xét',
  DUE_FOR_LOCKED_CLOSING_RECHECK: 'Đến hạn chuyển sang đối soát',
  ACTIVE: 'Đang diễn ra',
  CLOSING: 'Đang đối soát',
  CLOSING_REQUIRES_ADMIN_REVIEW: 'Đang đối soát, cần quản trị viên kiểm tra',
  TERMINAL: 'Mùa đã kết thúc hoặc đã hủy',
};

export const installationCopy = {
  NO_DATA_OBSERVED: 'Chưa ghi nhận dữ liệu',
  LEGACY_OR_UNVERIFIABLE: 'Có dữ liệu cũ hoặc chưa xác minh',
  FRESH_OR_EXPLAINED_CARRY_FORWARD: 'Dữ liệu mới hoặc đã đối chiếu nguồn chuyển tiếp',
};

export const outcomeCopy = {
  Transitioned: ['Đã chuyển trạng thái', 'Đã thực hiện bước chuyển theo lịch.'],
  AlreadyActive: ['Mùa đã bắt đầu trước đó', 'Không cần kích hoạt lại mùa.'],
  Finalized: ['Đã chốt mùa', 'Đã lưu thành tích cuối mùa và áp dụng reset Elo.'],
  AlreadyFinalized: ['Mùa đã được chốt', 'Đã có bản ghi chốt mùa.'],
  BLOCKED_MatchCompletionBlocked: ['Chưa đủ điều kiện chốt mùa', 'Hệ thống sẽ kiểm tra lại trong lượt sau.'],
  BLOCKED_IntegrityConflict: [
    'Dữ liệu chốt mùa không nhất quán',
    'Hãy kiểm tra thành tích và dữ liệu xếp hạng của mùa.',
  ],
  AlreadyClosing: ['Mùa đang đối soát', 'Không cần chuyển sang đối soát lần nữa.'],
  OVERDUE_REQUIRES_REVIEW: [
    'Mùa đã quá hạn, cần quản trị viên kiểm tra',
    'Mùa được giữ nguyên để quản trị viên xem xét.',
  ],

  BLOCKED_PRECONDITION: [
    'Chưa đủ điều kiện để thực hiện',
    'Xem lý do bên dưới hoặc mở trang kiểm tra điều kiện mùa giải.',
  ],

  BLOCKED_NOT_FOUND: ['Không tìm thấy mùa giải', 'Kiểm tra lại danh sách mùa giải hiện tại.'],
  BLOCKED_ERROR: ['Thao tác không thành công', 'Cần kiểm tra nhật ký máy chủ theo quy trình vận hành.'],
};

export const actionCopy = {
  ACTIVATE: 'Bắt đầu mùa giải',
  CLOSE: 'Chuyển sang đối soát',
  FINALIZE: 'Chốt mùa và reset Elo',
};

export const unknownCopy = [
  'Chưa đủ thông tin để xác minh',
  'Máy chủ trả về thông tin chưa được nhận diện. Cần kiểm tra thêm trước khi xử lý.',
];

const lookup = (map, code, fallback) => (Object.hasOwn(map, code) ? map[code] : fallback);
export const diagnosticText = (code) => lookup(diagnosticCopy, code, unknownCopy);
export const readinessText = (code) => lookup(readinessCopy, code, unknownCopy);
export const outcomeText = (code) => lookup(outcomeCopy, code, unknownCopy);
export const activityText = (code) => lookup(activityCopy, code, 'Chưa xác định hoạt động thi đấu');
export const lifecycleText = (code) => lookup(lifecycleCopy, code, 'Chưa xác định bước xử lý');
export const installationText = (code) => lookup(installationCopy, code, 'Chưa xác định nguồn dữ liệu');
export const actionText = (code) => lookup(actionCopy, code, 'Kiểm tra mùa giải');
export const needsReview = (code) => code !== 'EVIDENCE_CONSISTENT' && code !== 'NOT_ESTABLISHED_NO_DATA';
