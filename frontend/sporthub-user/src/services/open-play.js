export const openPlayLevels = ['Mới bắt đầu', 'Trung bình', 'Khá', 'Mọi trình độ'];

export function openPlayDate(offset = 0) {
  const date = new Date(Date.now() + offset * 86400000);
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit',
  }).formatToParts(date);
  return ['year', 'month', 'day'].map((type) => parts.find((part) => part.type === type).value).join('-');
}

export function createOpenPlaySessions() {
  return [
    { id: 'op-1', title: 'Cầu lông tối — tìm thêm đồng đội', sportId: 2, venueId: 1, dayOffset: 1, startTime: '18:00', endTime: '20:00', level: 'Trung bình', participants: 4, capacity: 6, fee: 60000, host: 'Minh Anh', description: 'Đánh đôi giao lưu, xoay vòng để mọi người đều được chơi. Mang theo vợt cá nhân; nhóm chuẩn bị cầu.' },
    { id: 'op-2', title: 'Bóng đá 5 người — giao lưu vui vẻ', sportId: 1, venueId: 2, dayOffset: 1, startTime: '19:00', endTime: '20:30', level: 'Mọi trình độ', participants: 8, capacity: 10, fee: 50000, host: 'Hoàng Nam', description: 'Tìm thêm hai bạn đá giao lưu. Chia đội tại sân, ưu tiên tinh thần fair-play. Mang giày phù hợp mặt cỏ nhân tạo.' },
    { id: 'op-3', title: 'Làm quen Pickleball cuối tuần', sportId: 3, venueId: 3, dayOffset: 2, startTime: '08:00', endTime: '10:00', level: 'Mới bắt đầu', participants: 3, capacity: 8, fee: 80000, host: 'Thảo Linh', description: 'Buổi chơi dành cho người mới, có hướng dẫn luật và cách tính điểm. Vui lòng tự chuẩn bị vợt và nước uống.' },
    { id: 'op-4', title: 'Tennis đánh đôi buổi sáng', sportId: 4, venueId: 6, dayOffset: 2, startTime: '07:00', endTime: '09:00', level: 'Khá', participants: 4, capacity: 4, fee: 100000, host: 'Quốc Huy', description: 'Giao lưu đánh đôi dành cho các bạn đã chơi ổn định. Có khởi động trước buổi chơi, vui lòng đến sớm 15 phút.' },
    { id: 'op-5', title: 'Cầu lông nhẹ nhàng cho người mới', sportId: 2, venueId: 1, dayOffset: 3, startTime: '17:00', endTime: '19:00', level: 'Mới bắt đầu', participants: 2, capacity: 6, fee: 50000, host: 'Ngọc Mai', description: 'Cùng tập các đường cầu cơ bản và đánh đôi giao lưu. Không yêu cầu kinh nghiệm, chỉ cần mang theo vợt và tinh thần vui vẻ.' },
    { id: 'op-6', title: 'Bóng đá sau giờ làm', sportId: 1, venueId: 4, dayOffset: 3, startTime: '18:30', endTime: '20:00', level: 'Trung bình', participants: 7, capacity: 10, fee: 45000, host: 'Đức Long', description: 'Nhóm đá phong trào tìm thêm thành viên. Chia đều thời gian thi đấu, không đá rắn và tôn trọng đồng đội.' },
  ].map((session) => ({ ...session, type: 'open_play', date: openPlayDate(session.dayOffset) }));
}
