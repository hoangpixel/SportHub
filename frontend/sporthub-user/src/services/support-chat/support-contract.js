// UI validation only; backend Policy B and transition rules remain authoritative.
const statuses = new Set(['OPEN', 'RESOLVED', 'CLOSED']);
const whitespace =
  '[\\u0009-\\u000d\\u0020\\u0085\\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000]';
const edges = new RegExp('^' + whitespace + '+|' + whitespace + '+$', 'g');
const trim = (value) => value.replace(edges, ''); // .NET whitespace: includes NEL, excludes BOM.
const messages = {
  INVALID_REQUEST: 'Yêu cầu hỗ trợ không hợp lệ.',
  AUTHENTICATION_REQUIRED: 'Vui lòng đăng nhập lại.',
  ACCESS_DENIED: 'Bạn không còn quyền truy cập yêu cầu hỗ trợ này.',
  NOT_FOUND: 'Không tìm thấy yêu cầu hỗ trợ.',
  CONFLICT: 'Trạng thái hỗ trợ có xung đột. Hãy tải lại và kiểm tra trước khi thao tác tiếp.',
  UNAVAILABLE: 'Chưa xác nhận được kết quả xử lý. Không tự động gửi lại thao tác.',
  NETWORK_ERROR: 'Không nhận được kết quả từ máy chủ. Hãy kiểm tra trạng thái trước khi gửi lại.',
  UNEXPECTED_ERROR: 'Không thể xử lý yêu cầu hỗ trợ lúc này.',
  INVALID_RESPONSE: 'Phản hồi hỗ trợ không hợp lệ. Hãy kiểm tra trạng thái trước khi thao tác tiếp.',
  CANCELED: 'Yêu cầu hỗ trợ đã được hủy. Hãy kiểm tra trạng thái trước khi gửi lại thao tác.',
};
export class SupportApiError extends Error {
  constructor(code, status, outcomeUnknown = false) {
    super(messages[code]);
    this.name = 'SupportApiError';
    this.code = code;
    this.status = status;
    this.outcomeUnknown = outcomeUnknown;
    // Status compatibility, without Axios config/raw response/request/cause.
    if (status !== undefined) this.response = { status, data: { message: this.message } };
  }
}
const invalid = () => {
  throw new SupportApiError('INVALID_REQUEST', 400);
};
export function supportId(value) {
  if (!Number.isSafeInteger(value) || value <= 0) invalid();
  return value;
}
export function supportVersion(value) {
  if (!Number.isSafeInteger(value) || value < 0) invalid();
  return value;
}
export function supportStatus(value) {
  if (!statuses.has(value)) invalid();
  return value;
}
export function supportText(value, maximum) {
  if (typeof value !== 'string' || value.length > maximum || trim(value).length === 0) invalid();
  return trim(value);
}
export function supportReason(value, required = false) {
  if (value == null) {
    if (required) invalid();
    return undefined;
  }
  if (typeof value !== 'string' || value.length > 500 || (required && trim(value).length === 0)) invalid();
  return trim(value);
}
export function supportPagination(options = {}, defaultSize = 10) {
  const { page = 0, size = defaultSize } = request(options);
  if (
    !Number.isSafeInteger(page) ||
    page < 0 ||
    !Number.isSafeInteger(size) ||
    size < 1 ||
    size > 100 ||
    page * size > 2147483647
  )
    invalid();
  return { page, size };
}
export function supportKeyword(value) {
  if (value == null) return undefined;
  if (typeof value !== 'string' || trim(value).length > 100) invalid();
  return trim(value);
}
function request(value) {
  if (!value || typeof value !== 'object' || Array.isArray(value)) invalid();
  return value;
}
export function supportCreateRequest(value) {
  const input = request(value);
  return {
    subject: supportText(input.subject, 200),
    initialMessage: supportText(input.initialMessage, 10000),
  };
}
export function supportReplyRequest(value) {
  const input = request(value);
  return {
    content: supportText(input.content, 10000),
    expectedVersion: supportVersion(input.expectedVersion),
  };
}
export function supportAssignRequest(value, context = {}) {
  const { previousAssigneeId } = request(context);
  const input = request(value),
    staffId = supportId(input.staffId);
  if (previousAssigneeId != null) supportId(previousAssigneeId);
  const reason = supportReason(input.reason, previousAssigneeId != null && previousAssigneeId !== staffId);
  return {
    staffId,
    expectedVersion: supportVersion(input.expectedVersion),
    ...(reason === undefined ? {} : { reason }),
  };
}
export function supportStatusRequest(value, context = {}) {
  const { previousStatus } = request(context);
  const input = request(value),
    status = supportStatus(input.status);
  if (previousStatus != null) supportStatus(previousStatus);
  const reason = supportReason(
    input.reason,
    status === 'OPEN' && previousStatus != null && previousStatus !== 'OPEN'
  );
  return {
    status,
    expectedVersion: supportVersion(input.expectedVersion),
    ...(reason === undefined ? {} : { reason }),
  };
}
// Validate the canonical DTO boundary, then return the original values without fabrication.
// Extra fields fail closed rather than forwarding accidental account entities/credentials.
function responseRecord(data, fields) {
  request(data);
  if (Object.keys(data).some((key) => !fields.includes(key))) invalid();
}
function responseString(value) {
  if (typeof value !== 'string') invalid();
}
function timestamp(value) {
  if (typeof value !== 'string') invalid();
  // System.Text.Json DateTime may have no zone (MySQL Unspecified), or UTC/offset and 1..7 fractional digits.
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})?$/.exec(
    value
  );
  if (!match || !Number.isFinite(Date.parse(value))) invalid();
  const [year, month, day, hour, minute, second] = match.slice(1).map(Number);
  const days = [
    31,
    year % 4 === 0 && (year % 100 !== 0 || year % 400 === 0) ? 29 : 28,
    31,
    30,
    31,
    30,
    31,
    31,
    30,
    31,
    30,
    31,
  ];
  if (
    year < 1 ||
    month < 1 ||
    month > 12 ||
    day < 1 ||
    day > days[month - 1] ||
    hour > 23 ||
    minute > 59 ||
    second > 59
  )
    invalid();
}
function nullable(data, fields, validate) {
  // Nullable metadata may also be omitted; do not synthesize a null/default on the server object.
  for (const key of fields) if (data[key] != null) validate(data[key]);
}
export function supportCustomer(data) {
  responseRecord(data, ['id', 'username', 'fullName', 'avatarUrl', 'roles']);
  supportId(data.id);
  responseString(data.username);
  if (!Array.isArray(data.roles)) invalid();
  data.roles.forEach(responseString);
  nullable(data, ['fullName', 'avatarUrl'], responseString);
  return data;
}
export function supportConversation(data, expectedId) {
  responseRecord(data, [
    'id',
    'customer',
    'assignedStaff',
    'subject',
    'status',
    'venueId',
    'tournamentId',
    'initiatedByUserId',
    'createdAt',
    'updatedAt',
    'lastMessageAt',
    'assignedAt',
    'resolvedAt',
    'closedAt',
    'version',
  ]);
  supportId(data.id);
  supportVersion(data.version);
  supportStatus(data.status);
  supportCustomer(data.customer);
  if (expectedId !== undefined && data.id !== expectedId) invalid();
  timestamp(data.createdAt);
  timestamp(data.updatedAt);
  nullable(data, ['assignedStaff'], supportCustomer);
  nullable(data, ['subject'], responseString);
  nullable(data, ['venueId', 'tournamentId', 'initiatedByUserId'], supportId);
  nullable(data, ['lastMessageAt', 'assignedAt', 'resolvedAt', 'closedAt'], timestamp);
  return data;
}
export function supportMessage(data, expectedConversationId) {
  responseRecord(data, ['id', 'conversationId', 'sender', 'content', 'sentAt', 'editedAt', 'messageType']);
  supportId(data.id);
  supportId(data.conversationId);
  supportCustomer(data.sender);
  responseString(data.content);
  timestamp(data.sentAt);
  nullable(data, ['editedAt'], timestamp);
  if (
    data.messageType !== 'TEXT' ||
    (expectedConversationId !== undefined && data.conversationId !== expectedConversationId)
  )
    invalid();
  return data;
}
export function supportReply(data, expectedId) {
  responseRecord(data, ['message', 'conversation']);
  supportConversation(data.conversation, expectedId);
  supportMessage(data.message, data.conversation.id);
  return data;
}
export function supportPage(data, decode, expectedPage) {
  responseRecord(data, [
    'content',
    'number',
    'size',
    'totalElements',
    'totalPages',
    'numberOfElements',
    'first',
    'last',
    'empty',
  ]);
  if (!Array.isArray(data.content)) invalid();
  supportPagination({ page: data.number, size: data.size });
  for (const key of ['number', 'size', 'totalElements', 'totalPages', 'numberOfElements']) {
    if (!Number.isSafeInteger(data[key]) || data[key] < 0) invalid();
  }
  if (
    data.content.length > data.size ||
    data.numberOfElements !== data.content.length ||
    ['first', 'last', 'empty'].some((key) => typeof data[key] !== 'boolean')
  )
    invalid();
  if (
    data.first !== (data.number === 0) ||
    data.empty !== (data.content.length === 0) ||
    data.totalPages !== Math.ceil(data.totalElements / data.size) ||
    data.last !== data.number >= data.totalPages - 1 ||
    (expectedPage && (data.number !== expectedPage.page || data.size !== expectedPage.size))
  )
    invalid();
  for (const item of data.content) decode(item); // Do not pass Array.forEach's index as an expected ID.
  return data; // Count and page can observe different read views; do not infer a snapshot.
}
export async function supportRequest(
  send,
  { success = 200, decode = (value) => value, mutation = false, requestOptions = {} } = {}
) {
  const options = request(requestOptions);
  const signal = options.signal;
  if (
    signal != null &&
    (typeof signal !== 'object' ||
      typeof signal.aborted !== 'boolean' ||
      typeof signal.addEventListener !== 'function' ||
      typeof signal.removeEventListener !== 'function')
  )
    invalid();
  // Caller timeout/headers/URL/retry settings are intentionally not forwarded.
  const config = { timeout: mutation ? 30000 : 15000, ...(signal == null ? {} : { signal }) };
  // No transport has been invoked at this boundary. A later Axios abort is conservatively unknown for writes.
  if (signal?.aborted) throw new SupportApiError('CANCELED', undefined, false);
  let response;
  try {
    response = await send(config);
  } catch (error) {
    const rawStatus = error?.response?.status;
    const status =
      Number.isInteger(rawStatus) && rawStatus >= 100 && rawStatus <= 599 ? rawStatus : undefined;
    const canceled = status === undefined && (error?.code === 'ERR_CANCELED' || error?.__CANCEL__ === true);
    const code =
      {
        400: 'INVALID_REQUEST',
        401: 'AUTHENTICATION_REQUIRED',
        403: 'ACCESS_DENIED',
        404: 'NOT_FOUND',
        409: 'CONFLICT',
        503: 'UNAVAILABLE',
      }[status] ?? (canceled ? 'CANCELED' : status === undefined ? 'NETWORK_ERROR' : 'UNEXPECTED_ERROR');
    throw new SupportApiError(code, status, mutation && (status === undefined || status >= 500));
  }
  try {
    if (response?.status !== success) throw new Error();
    return decode(response.data);
  } catch {
    const status =
      Number.isInteger(response?.status) && response.status >= 100 && response.status <= 599
        ? response.status
        : undefined;
    throw new SupportApiError('INVALID_RESPONSE', status, mutation);
  }
}
