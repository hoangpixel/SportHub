import { seasonLabels } from './season-contract';
export const versionHelp =
  'Phiên bản của dữ liệu mùa giải, dùng để phát hiện xung đột khi nhiều quản trị viên cùng cập nhật.';
export const versionText = (value) =>
  Number.isInteger(value) && value > 0 ? `Bản số ${value}` : 'Chưa xác định';
export const sourceText = (value) =>
  ({ MANUAL: 'Thủ công', SCHEDULER: 'Hệ thống' })[value] || 'Chưa xác định nguồn thao tác';
export const statusText = (value) => seasonLabels[value] || 'Chưa xác định';
export const finalizeNotice =
  'Trang chi tiết cho biết điều kiện chốt mùa và cho phép quản trị viên có quyền chốt thủ công.';
const runtimeModes = {
  Disabled: 'Chưa kích hoạt',
  ControlledE2E: 'E2E có kiểm soát',
  ControlledManualSandbox: 'Sandbox thủ công có kiểm soát',
  LocalDevelopment: 'Phát triển cục bộ',
  Production: 'Vận hành chính thức',
};
export const runtimeModeText = (value) => (Object.hasOwn(runtimeModes, value) ? runtimeModes[value] : value);
export const navStyle =
  'season-action-link inline-flex shrink-0 items-center justify-center gap-2 rounded-lg border border-border bg-background px-4 py-2 text-sm font-semibold shadow-sm hover:bg-muted focus-visible:outline-2 focus-visible:outline-ring motion-reduce:transition-none';
export const technicalLabels = {
  code: 'Mã kiểm tra',
  detail: 'Mô tả từ máy chủ',
  blocksEvidence: 'Chặn xác minh',
  id: 'Mã định danh',
  status: 'Trạng thái',
  lifecycle: 'Bước xử lý',
  activity: 'Hoạt động',
  dataReadiness: 'Tình trạng dữ liệu',
  readConsistency: 'Chế độ đọc',
  installationProfile: 'Loại dữ liệu ban đầu',
  instanceId: 'Mã máy chủ',
  lastTickInstanceId: 'Máy chủ của lần chạy gần nhất',
  enabled: 'Trạng thái bật lịch',
  seasonId: 'Mã mùa',
  sportId: 'Mã môn',
  action: 'Thao tác',
  outcome: 'Kết quả',
  changed: 'Có thay đổi dữ liệu',
};
export const adminError = (error) =>
  ({
    400: 'Dữ liệu nhập không hợp lệ. Vui lòng kiểm tra các trường.',
    401: 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.',
    403: 'Bạn không còn quyền quản lý mùa.',
    404: 'Không tìm thấy dữ liệu.',
    409: 'Dữ liệu hoặc điều kiện đã thay đổi. Hãy tải lại trạng thái mới nhất.',
  })[error.response?.status] || 'Không thể hoàn tất yêu cầu. Vui lòng thử lại.';
export function technicalView(value) {
  if (Array.isArray(value)) return value.map(technicalView);
  if (value && typeof value === 'object')
    return Object.fromEntries(
      Object.entries(value)
        .filter(([key]) => key !== 'detail')
        .map(([key, val]) => [technicalLabels[key] || `Thông số khác (${key})`, technicalView(val)])
    );
  return typeof value === 'boolean' ? (value ? 'Có' : 'Không') : value;
}
