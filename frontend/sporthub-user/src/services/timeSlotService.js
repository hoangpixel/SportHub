import axiosClient from '@/config/axiosClient';

export async function getManagedTimeSlots() {
  const response = await axiosClient.get('/admin/timeslots');
  return response.data;
}

export async function createTimeSlot(data) {
  const response = await axiosClient.post('/admin/timeslots', data);
  return response.data;
}

export async function updateTimeSlot(id, data) {
  const response = await axiosClient.put(`/admin/timeslots/${id}`, data);
  return response.data;
}

export function deactivateTimeSlot(id) {
  return axiosClient.delete(`/admin/timeslots/${id}`);
}

export async function generateStandardTimeSlots() {
  const response = await axiosClient.post('/admin/timeslots/generate-standards');
  return response.data;
}

export async function getActiveManagedTimeSlots() {
  const slots = await getManagedTimeSlots();
  if (!Array.isArray(slots)) throw new Error('Dữ liệu khung giờ không hợp lệ.');
  return slots.filter((slot) => slot.isActive);
}
