/**
 * @typedef {import('./conversation.types.js').SupportUserSummary} SupportUserSummary
 * @typedef {import('./conversation.types.js').SupportConversation} SupportConversation
 * @typedef {Object} SupportMessage
 * @property {number} id Server generated, never Date.now()
 * @property {number} conversationId
 * @property {SupportUserSummary} sender No email/phone/credentials
 * @property {string} content
 * @property {string} sentAt Server UTC ISO timestamp
 * @property {string|null} editedAt
 * @property {'TEXT'} messageType Public message, no private-note flag
 * @typedef {SupportMessage} MessageDto Canonical nested sender, not the legacy flat MessageDto.
 * @typedef {{message:SupportMessage, conversation:SupportConversation}} SupportReplyResponse
 * Reply: 201 with BOTH message and conversation, including server version.
 * Create: 201 SupportConversation; reopen/assign/status: 200 SupportConversation.
 */
export {};
