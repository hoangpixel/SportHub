import axiosClient from "@/config/axiosClient";

const BASE_URL = "/customer/conversations";

const customerChatService = {

    // POST /api/customer/conversations
    async createConversation() {
        const response = await axiosClient.post(BASE_URL);
        return response.data;
    },

    // GET /api/customer/conversation/my
    async getMyConversations() {
        const response = await axiosClient.get(`${BASE_URL}/my`);
        return response.data;
    },

    // GET /api/customer/conversations/{id}/messages
    async getMessage(id, page = 1, pageSize = 20) {
        const response = await axiosClient.get(
            `${BASE_URL}/${id}/messages`,
            {
                params: { page, pageSize }
            }
        );

        return response.data;
    },

    // POST /api/customer/conversations/{id}/messages
    async sendMessage(id, content) {
        const response = await axiosClient.post(
            `${BASE_URL}/${id}/messages`,
            { content }
        );

        return response.data;
    },
};

export default customerChatService;