
import axiosClient from "@/config/axiosClient";

const BASE_URL = "/staff/conversations";

const staffChatService = {
  // GET /api/staff/conversations/unassigned
  async getUnassignedConversations() {
    const response = await axiosClient.get(`${BASE_URL}/unassigned`);
    return response.data;
  },

  // GET /api/staff/conversations/assigned-to-me
  async getAssignedConversations() {
    const response = await axiosClient.get(`${BASE_URL}/assigned-to-me`);
    return response.data;
  },

  // POST /api/staff/conversations/{id}/assign
  async assignConversation(id) {
    const response = await axiosClient.post(`${BASE_URL}/${id}/assign`);
    return response.data;
  },

  // PATCH /api/staff/conversations/{id}/status
  async updateConversationStatus(id, status) {
    const response = await axiosClient.patch(
      `${BASE_URL}/${id}/status`,
      { status }
    );

    return response.data;
  },

  // GET /api/staff/conversations/{id}/messages
  async getMessages(id, page = 1, pageSize = 20) {
    const response = await axiosClient.get(
      `${BASE_URL}/${id}/messages`,
      {
        params: { page, pageSize },
      }
    );

    return response.data;
  },

  // POST /api/staff/conversations/{id}/messages
  async sendMessage(id, content) {
    const response = await axiosClient.post(
      `${BASE_URL}/${id}/messages`,
      { content }
    );

    return response.data;
  },
};

export default staffChatService;
