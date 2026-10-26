/**
 * Trạng thái conversation từ backend.
 *
 * @typedef {"Pending" | "InProgress" | "Closed"} ConversationStatus
 */

/**
 * Dữ liệu conversation trả về từ API.
 *
 * @typedef {Object} ConversationDto
 * @property {number} id
 * @property {number} customerId
 * @property {string | null} customerName
 * @property {number | null} assignedStaffId
 * @property {string | null} assignedStaffName
 * @property {ConversationStatus} status
 * @property {string} createdAt ISO date string
 * @property {string} updatedAt ISO date string
 */

export {};