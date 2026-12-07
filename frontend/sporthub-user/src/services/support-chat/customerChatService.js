import axiosClient from '@/config/axiosClient';
import {
  supportId,
  supportVersion,
  supportPagination,
  supportCreateRequest,
  supportReplyRequest,
  supportConversation,
  supportMessage,
  supportPage,
  supportReply,
  supportRequest as runSupportRequest,
} from './support-contract.js';

export async function supportSessionRequest(send, options) {
  const bind = axiosClient.bindSupportSession?.() ?? ((config) => config);
  let notSent = false;
  try {
    return await runSupportRequest(async (config) => {
      try {
        return await send(bind(config));
      } catch (error) {
        notSent = axiosClient.isSupportNotSent?.(error) === true;
        throw error;
      }
    }, options);
  } catch (error) {
    // Only transport-owned WeakSet evidence may downgrade uncertainty to confirmed unsent.
    if (notSent && error.code === 'CANCELED') error.outcomeUnknown = false;
    throw error;
  }
}
const supportRequest = supportSessionRequest;

const base = '/support/conversations'; // Shared client already supplies /api.
// List/messages options accept signal beside page/size; it never enters query params.
// Detail and mutations accept a separate final requestOptions object (only signal is used).
const customerChatService = {
  async getMyConversations(options = {}) {
    const params = supportPagination(options);
    return supportRequest((config) => axiosClient.get(`${base}/my`, { ...config, params }), {
      decode: (data) => supportPage(data, supportConversation, params),
      requestOptions: options,
    });
  },
  async getConversation(id, requestOptions = {}) {
    const path = `${base}/${supportId(id)}`;
    return supportRequest((config) => axiosClient.get(path, config), {
      decode: (data) => supportConversation(data, id),
      requestOptions,
    });
  },
  async getMessages(id, options = {}) {
    const path = `${base}/${supportId(id)}/messages`;
    const params = supportPagination(options, 30);
    return supportRequest((config) => axiosClient.get(path, { ...config, params }), {
      decode: (data) => supportPage(data, (item) => supportMessage(item, id), params),
      requestOptions: options,
    });
  },
  // Singular name retained; now canonical zero-based Page<Message>, not the legacy envelope.
  async getMessage(id, options = {}) {
    return customerChatService.getMessages(id, options);
  },
  // Only requestOptions.signal is forwarded; timeouts are fixed per operation in supportRequest.
  async createConversation(input, requestOptions = {}) {
    const body = supportCreateRequest(input);
    return supportRequest((config) => axiosClient.post(base, body, config), {
      success: 201,
      decode: supportConversation,
      mutation: true,
      requestOptions,
    });
  },
  async sendMessage(id, input, requestOptions = {}) {
    const path = `${base}/${supportId(id)}/messages`,
      body = supportReplyRequest(input);
    return supportRequest((config) => axiosClient.post(path, body, config), {
      success: 201,
      decode: (data) => supportReply(data, id),
      mutation: true,
      requestOptions,
    });
  },
  async reopenConversation(id, expectedVersion, requestOptions = {}) {
    const path = `${base}/${supportId(id)}/reopen`,
      body = { expectedVersion: supportVersion(expectedVersion) };
    return supportRequest((config) => axiosClient.put(path, body, config), {
      decode: (data) => supportConversation(data, id),
      mutation: true,
      requestOptions,
    });
  },
};
export default customerChatService;
