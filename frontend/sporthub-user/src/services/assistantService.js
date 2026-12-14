import axiosClient from '@/config/axiosClient';

const requestOptions = (signal) => ({ signal, timeout: 315000, skipUnauthorizedRedirect: true });

export async function assistantStatus(signal) {
  const { data } = await axiosClient.get('/assistant/status', requestOptions(signal));
  return data.enabled === true;
}

export async function askAssistantFaq(question, conversationId, signal) {
  const { data } = await axiosClient.post(
    '/assistant/faq', { question, ...(conversationId ? { conversationId } : {}) }, requestOptions(signal),
  );
  return data;
}

export async function searchWithAssistant(scope, question, conversationId, signal) {
  const { data } = await axiosClient.post(
    '/assistant/search',
    { scope, question, ...(conversationId ? { conversationId, clarificationId: conversationId } : {}) },
    requestOptions(signal),
  );
  return data;
}

export function assistantError(error) {
  const message = error?.response?.data?.message;
  return typeof message === 'string' && message
    ? message
    : 'Chưa kết nối được với trợ lý SportHub. Vui lòng thử lại sau.';
}
