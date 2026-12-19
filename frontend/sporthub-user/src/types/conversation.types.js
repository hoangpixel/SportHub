/**
 * Canonical status; legacy numeric mapping: 0/1 => OPEN, 2 => CLOSED, 3 => RESOLVED.
 * @typedef {'OPEN'|'RESOLVED'|'CLOSED'} ConversationStatus
 * @typedef {0|1|2|3} LegacyConversationStatus
 * @typedef {{id:number, username:string, fullName:string|null, avatarUrl:string|null, roles:string[]}} SupportUserSummary
 * @typedef {Object} SupportConversation
 * @property {number} id
 * @property {SupportUserSummary} customer
 * @property {SupportUserSummary|null} assignedStaff
 * @property {string|null} subject
 * @property {ConversationStatus} status
 * @property {number|null} venueId
 * @property {number|null} tournamentId
 * @property {number|null} initiatedByUserId
 * @property {string} createdAt Server UTC ISO timestamp
 * @property {string} updatedAt
 * @property {string|null} lastMessageAt
 * @property {string|null} assignedAt
 * @property {string|null} resolvedAt
 * @property {string|null} closedAt
 * @property {number} version Nonnegative safe integer; send as expectedVersion, never increment locally.
 * @typedef {SupportConversation} ConversationDto Canonical alias, not the legacy flat backend DTO.
 */
/**
 * @template T
 * @typedef {Object} SupportPage
 * @property {T[]} content
 * @property {number} number Zero-based; legacy endpoints instead use page=1 and items.
 * @property {number} size Between 1 and 100
 * @property {number} totalElements
 * @property {number} totalPages
 * @property {number} numberOfElements
 * @property {boolean} first
 * @property {boolean} last
 * @property {boolean} empty
 */
export {};
