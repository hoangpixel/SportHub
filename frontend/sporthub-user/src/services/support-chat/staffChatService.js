import axiosClient from '@/config/axiosClient';
import customerChatService, { supportSessionRequest as supportRequest } from './customerChatService.js';
import {
  supportId,
  supportPagination,
  supportKeyword,
  supportStatus,
  supportReplyRequest,
  supportAssignRequest,
  supportStatusRequest,
  supportCreateRequest,
  supportConversation,
  supportCustomer,
  supportPage,
  supportReply,
} from './support-contract.js';

const base = '/staff/support/conversations';
const staffChatService = {
  async createConversation(input, requestOptions = {}) {
    const body = { ...supportCreateRequest(input), customerUserId: supportId(input.customerUserId) };
    if (input.venueId != null) body.venueId = supportId(input.venueId);
    return supportRequest((config) => axiosClient.post(base, body, config), {
      success: 201,
      decode: (data) => {
        supportConversation(data);
        if (data.customer.id !== body.customerUserId) throw new Error();
        return data;
      },
      mutation: true,
      requestOptions,
    });
  },
  async contactVenues(customerId, requestOptions = {}) {
    return supportRequest(
      (config) => axiosClient.get(`${base}/customers/${supportId(customerId)}/venues`, config),
      {
        decode: (data) => {
          if (typeof data.requiresVenue !== 'boolean' || !Array.isArray(data.venues)) throw new Error();
          const venues = data.venues.map((venue) => {
            if (typeof venue.name !== 'string') throw new Error();
            return { id: supportId(venue.id), name: venue.name };
          });
          return { requiresVenue: data.requiresVenue, venues };
        },
        requestOptions,
      }
    );
  },
  async getConversations(options = {}) {
    const params = supportPagination(options);
    if (options.status != null) params.status = supportStatus(options.status);
    return supportRequest((config) => axiosClient.get(base, { ...config, params }), {
      decode: (data) => supportPage(data, supportConversation, params),
      requestOptions: options,
    });
  },
  async getOpenCount(signal) {
    return (await this.getConversations({ page: 0, size: 1, status: 'OPEN', signal })).totalElements;
  },
  getEvents(id, options = {}) {
    const conversationId = supportId(id),
      params = supportPagination(options);
    return supportRequest(
      (config) => axiosClient.get(`/support/conversations/${conversationId}/events`, { ...config, params }),
      {
        requestOptions: options,
        decode: (data) =>
          supportPage(
            data,
            (event) => {
              supportId(event.id);
              if (
                event.conversationId !== conversationId ||
                !Number.isFinite(Date.parse(event.createdAt)) ||
                typeof event.eventType !== 'string' ||
                (event.note != null && typeof event.note !== 'string') ||
                (event.actorDisplayName != null && typeof event.actorDisplayName !== 'string')
              )
                throw new Error();
            },
            params
          ),
      }
    );
  },
  async searchCustomers(options = {}) {
    const params = supportPagination(options),
      keyword = supportKeyword(options.keyword);
    if (keyword !== undefined) params.keyword = keyword;
    return supportRequest((config) => axiosClient.get(`${base}/customers`, { ...config, params }), {
      decode: (data) => supportPage(data, supportCustomer, params),
      requestOptions: options,
    });
  },
  getConversation: customerChatService.getConversation,
  getMessages: customerChatService.getMessages,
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
  // Optional context is a UI snapshot for reason validation ONLY, never sent as authority.
  // Backend enforces transitions independently, including omitted or stale context.
  // Fourth argument keeps cancellation separate from the existing non-authoritative context.
  async assignConversation(id, input, context, requestOptions = {}) {
    const path = `${base}/${supportId(id)}/assign`,
      body = supportAssignRequest(input, context);
    return supportRequest((config) => axiosClient.put(path, body, config), {
      decode: (data) => {
        supportConversation(data, id);
        if (data.assignedStaff?.id !== body.staffId) throw new Error();
        return data;
      },
      mutation: true,
      requestOptions,
    });
  },
  async updateConversationStatus(id, input, context, requestOptions = {}) {
    const path = `${base}/${supportId(id)}/status`,
      body = supportStatusRequest(input, context);
    return supportRequest((config) => axiosClient.put(path, body, config), {
      decode: (data) => {
        supportConversation(data, id);
        if (data.status !== body.status) throw new Error();
        return data;
      },
      mutation: true,
      requestOptions,
    });
  },
  // Old unassigned/assigned-to-me methods removed: canonical inbox has no assignment filter.
  // Filtering one page locally would misrepresent totals; no active callers existed.
};
export default staffChatService;
