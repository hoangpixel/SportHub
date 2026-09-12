// Dữ liệu demo mô phỏng theo cấu trúc 30 bảng của hệ thống
export const sports = [
    { id: 1, name: 'Bóng đá', code: 'football' },
    { id: 2, name: 'Cầu lông', code: 'badminton' },
    { id: 3, name: 'Pickleball', code: 'pickleball' },
    { id: 4, name: 'Tennis', code: 'tennis' },
    { id: 5, name: 'Bóng rổ', code: 'basketball' },
];
export const facilities = [
    { id: 1, name: 'Bãi đỗ xe' },
    { id: 2, name: 'Phòng thay đồ' },
    { id: 3, name: 'Căng tin' },
    { id: 4, name: 'Wifi' },
    { id: 5, name: 'Đèn chiếu sáng' },
    { id: 6, name: 'Cho thuê dụng cụ' },
];
export const venues = [
    { id: 1, name: 'Sân bóng Thống Nhất', address: '138 Đào Duy Từ', district: 'Quận 10, TP.HCM', ownerId: 2, status: 'active', openTime: '05:00', closeTime: '23:00', facilityIds: [1, 2, 3, 5], rating: 4.7, reviewCount: 214, courtCount: 6, image: '/images/venue-football.png' },
    { id: 2, name: 'CLB Cầu lông Phú Thọ', address: '219 Lý Thường Kiệt', district: 'Quận 11, TP.HCM', ownerId: 3, status: 'active', openTime: '06:00', closeTime: '22:00', facilityIds: [1, 2, 4, 6], rating: 4.5, reviewCount: 98, courtCount: 8, image: '/images/venue-badminton.png' },
    { id: 3, name: 'Pickleball Sala Garden', address: '10 Mai Chí Thọ', district: 'TP. Thủ Đức', ownerId: 4, status: 'active', openTime: '05:30', closeTime: '22:30', facilityIds: [1, 3, 4, 5, 6], rating: 4.9, reviewCount: 156, courtCount: 4, image: '/images/venue-pickleball.png' },
    { id: 4, name: 'Tennis Lan Anh', address: '291 CMT8', district: 'Quận 10, TP.HCM', ownerId: 2, status: 'inactive', openTime: '06:00', closeTime: '21:00', facilityIds: [1, 2], rating: 4.2, reviewCount: 41, courtCount: 3, image: '/images/venue-tennis.png' },
    { id: 5, name: 'Sân bóng rổ Hoa Lư', address: '2 Đinh Tiên Hoàng', district: 'Quận 1, TP.HCM', ownerId: 5, status: 'pending', openTime: '06:00', closeTime: '22:00', facilityIds: [1, 5], rating: 0, reviewCount: 0, courtCount: 2, image: '/images/venue-basketball.png' },
];
export const courts = [
    { id: 1, venueId: 1, sportId: 1, name: 'Sân 5A', type: 'Sân 5 người', surface: 'Cỏ nhân tạo', status: 'available', basePrice: 300000, peakPrice: 450000 },
    { id: 2, venueId: 1, sportId: 1, name: 'Sân 5B', type: 'Sân 5 người', surface: 'Cỏ nhân tạo', status: 'available', basePrice: 300000, peakPrice: 450000 },
    { id: 3, venueId: 1, sportId: 1, name: 'Sân 7A', type: 'Sân 7 người', surface: 'Cỏ nhân tạo', status: 'maintenance', basePrice: 500000, peakPrice: 700000 },
    { id: 4, venueId: 1, sportId: 1, name: 'Sân 7B', type: 'Sân 7 người', surface: 'Cỏ nhân tạo', status: 'available', basePrice: 500000, peakPrice: 700000 },
    { id: 5, venueId: 2, sportId: 2, name: 'Sân CL 1', type: 'Sân đơn/đôi', surface: 'Thảm PVC', status: 'available', basePrice: 80000, peakPrice: 120000 },
    { id: 6, venueId: 2, sportId: 2, name: 'Sân CL 2', type: 'Sân đơn/đôi', surface: 'Thảm PVC', status: 'available', basePrice: 80000, peakPrice: 120000 },
    { id: 7, venueId: 2, sportId: 2, name: 'Sân CL 3', type: 'Sân đơn/đôi', surface: 'Thảm PVC', status: 'closed', basePrice: 80000, peakPrice: 120000 },
    { id: 8, venueId: 3, sportId: 3, name: 'Court 1', type: 'Sân tiêu chuẩn', surface: 'Acrylic', status: 'available', basePrice: 150000, peakPrice: 220000 },
    { id: 9, venueId: 3, sportId: 3, name: 'Court 2', type: 'Sân tiêu chuẩn', surface: 'Acrylic', status: 'available', basePrice: 150000, peakPrice: 220000 },
    { id: 10, venueId: 4, sportId: 4, name: 'Sân Tennis 1', type: 'Sân cứng', surface: 'Hard court', status: 'available', basePrice: 200000, peakPrice: 300000 },
];
export const timeSlots = [
    { id: 1, label: '05:00', start: '05:00', end: '06:00', peak: false },
    { id: 2, label: '06:00', start: '06:00', end: '07:00', peak: true },
    { id: 3, label: '07:00', start: '07:00', end: '08:00', peak: true },
    { id: 4, label: '08:00', start: '08:00', end: '09:00', peak: false },
    { id: 5, label: '09:00', start: '09:00', end: '10:00', peak: false },
    { id: 6, label: '10:00', start: '10:00', end: '11:00', peak: false },
    { id: 7, label: '14:00', start: '14:00', end: '15:00', peak: false },
    { id: 8, label: '15:00', start: '15:00', end: '16:00', peak: false },
    { id: 9, label: '16:00', start: '16:00', end: '17:00', peak: false },
    { id: 10, label: '17:00', start: '17:00', end: '18:00', peak: true },
    { id: 11, label: '18:00', start: '18:00', end: '19:00', peak: true },
    { id: 12, label: '19:00', start: '19:00', end: '20:00', peak: true },
    { id: 13, label: '20:00', start: '20:00', end: '21:00', peak: true },
    { id: 14, label: '21:00', start: '21:00', end: '22:00', peak: false },
];
export const users = [
    { id: 1, fullName: 'Nguyễn Quản Trị', email: 'admin@sporthub.vn', phone: '0901 000 001', roles: ['admin'], status: 'active', joinedAt: '2024-01-05', bookings: 0 },
    { id: 2, fullName: 'Trần Văn Chủ', email: 'chu.tran@gmail.com', phone: '0912 345 678', roles: ['owner'], status: 'active', joinedAt: '2024-02-12', bookings: 3 },
    { id: 3, fullName: 'Lê Thị Hoa', email: 'hoa.le@gmail.com', phone: '0987 654 321', roles: ['owner', 'customer'], status: 'active', joinedAt: '2024-03-20', bookings: 12 },
    { id: 4, fullName: 'Phạm Minh Đức', email: 'duc.pham@gmail.com', phone: '0933 222 111', roles: ['owner'], status: 'active', joinedAt: '2024-05-08', bookings: 1 },
    { id: 5, fullName: 'Hoàng Anh Tuấn', email: 'tuan.hoang@gmail.com', phone: '0977 888 999', roles: ['owner'], status: 'active', joinedAt: '2025-01-15', bookings: 0 },
    { id: 6, fullName: 'Võ Thanh Long', email: 'long.vo@gmail.com', phone: '0905 111 222', roles: ['customer'], status: 'active', joinedAt: '2024-06-01', bookings: 48 },
    { id: 7, fullName: 'Đặng Ngọc Mai', email: 'mai.dang@gmail.com', phone: '0919 333 444', roles: ['customer'], status: 'active', joinedAt: '2024-07-19', bookings: 27 },
    { id: 8, fullName: 'Bùi Quốc Bảo', email: 'bao.bui@gmail.com', phone: '0968 555 666', roles: ['customer'], status: 'locked', joinedAt: '2024-09-03', bookings: 5 },
    { id: 9, fullName: 'Ngô Thu Hà', email: 'ha.ngo@gmail.com', phone: '0944 777 888', roles: ['staff'], status: 'active', joinedAt: '2025-02-10', bookings: 0 },
    { id: 10, fullName: 'Lý Gia Huy', email: 'huy.ly@gmail.com', phone: '0928 999 000', roles: ['customer'], status: 'active', joinedAt: '2025-03-22', bookings: 15 },
];
export const bookings = [
    { id: 'BK-2409', userId: 6, courtId: 1, date: '2026-09-07', slotIds: [11, 12], status: 'confirmed', total: 900000, discount: 0, paymentStatus: 'deposit', createdAt: '2026-09-05 20:12' },
    { id: 'BK-2410', userId: 7, courtId: 5, date: '2026-09-07', slotIds: [3], status: 'checked_in', total: 120000, discount: 0, paymentStatus: 'paid', createdAt: '2026-09-06 08:30' },
    { id: 'BK-2411', userId: 10, courtId: 8, date: '2026-09-07', slotIds: [10, 11], status: 'pending', total: 440000, discount: 44000, paymentStatus: 'unpaid', createdAt: '2026-09-07 06:45' },
    { id: 'BK-2412', userId: 3, courtId: 2, date: '2026-09-07', slotIds: [12, 13], status: 'confirmed', total: 900000, discount: 90000, paymentStatus: 'paid', createdAt: '2026-09-06 14:02' },
    { id: 'BK-2413', userId: 6, courtId: 9, date: '2026-09-08', slotIds: [2, 3], status: 'confirmed', total: 440000, discount: 0, paymentStatus: 'deposit', createdAt: '2026-09-06 21:17' },
    { id: 'BK-2414', userId: 8, courtId: 4, date: '2026-09-06', slotIds: [11], status: 'cancelled', total: 700000, discount: 0, paymentStatus: 'refunded', createdAt: '2026-09-04 10:00' },
    { id: 'BK-2415', userId: 7, courtId: 6, date: '2026-09-06', slotIds: [9, 10], status: 'completed', total: 200000, discount: 20000, paymentStatus: 'paid', createdAt: '2026-09-05 09:11' },
    { id: 'BK-2416', userId: 10, courtId: 10, date: '2026-09-09', slotIds: [4, 5], status: 'pending', total: 400000, discount: 0, paymentStatus: 'unpaid', createdAt: '2026-09-07 07:20' },
    { id: 'BK-2417', userId: 3, courtId: 1, date: '2026-09-07', slotIds: [7, 8], status: 'confirmed', total: 600000, discount: 0, paymentStatus: 'paid', createdAt: '2026-09-06 18:40' },
    { id: 'BK-2418', userId: 6, courtId: 5, date: '2026-09-07', slotIds: [12], status: 'confirmed', total: 120000, discount: 0, paymentStatus: 'paid', createdAt: '2026-09-07 05:55' },
];
export const bookingStatusHistory = [
    { id: 1, bookingId: 'BK-2412', from: null, to: 'pending', by: 'Lê Thị Hoa', at: '2026-09-06 14:02', note: 'Khách tạo phiếu' },
    { id: 2, bookingId: 'BK-2412', from: 'pending', to: 'confirmed', by: 'Hệ thống', at: '2026-09-06 14:05', note: 'Thanh toán MoMo thành công' },
    { id: 3, bookingId: 'BK-2414', from: 'confirmed', to: 'cancelled', by: 'Bùi Quốc Bảo', at: '2026-09-05 22:30', note: 'Khách hủy trước 12h, hoàn 100%' },
];
export const teams = [
    { id: 1, name: 'FC Sài Gòn Xanh', shortName: 'SGX', sportId: 1, captainId: 6, memberCount: 12, district: 'Quận 10', wins: 8, losses: 2, draws: 1 },
    { id: 2, name: 'Thủ Đức United', shortName: 'TDU', sportId: 1, captainId: 10, memberCount: 11, district: 'Thủ Đức', wins: 7, losses: 3, draws: 1 },
    { id: 3, name: 'Bình Thạnh Warriors', shortName: 'BTW', sportId: 1, captainId: 7, memberCount: 14, district: 'Bình Thạnh', wins: 5, losses: 4, draws: 2 },
    { id: 4, name: 'Gò Vấp Rangers', shortName: 'GVR', sportId: 1, captainId: 3, memberCount: 10, district: 'Gò Vấp', wins: 6, losses: 4, draws: 1 },
    { id: 5, name: 'Phú Nhuận FC', shortName: 'PNF', sportId: 1, captainId: 8, memberCount: 13, district: 'Phú Nhuận', wins: 3, losses: 6, draws: 2 },
    { id: 6, name: 'Tân Bình Stars', shortName: 'TBS', sportId: 1, captainId: 6, memberCount: 12, district: 'Tân Bình', wins: 4, losses: 5, draws: 2 },
    { id: 7, name: 'Quận 1 Titans', shortName: 'Q1T', sportId: 1, captainId: 10, memberCount: 11, district: 'Quận 1', wins: 9, losses: 1, draws: 1 },
    { id: 8, name: 'Quận 7 Sharks', shortName: 'Q7S', sportId: 1, captainId: 7, memberCount: 12, district: 'Quận 7', wins: 2, losses: 7, draws: 2 },
    { id: 9, name: 'Smash Bros', shortName: 'SMB', sportId: 2, captainId: 3, memberCount: 4, district: 'Quận 11', wins: 12, losses: 3, draws: 0 },
    { id: 10, name: 'Pickle Kings', shortName: 'PKG', sportId: 3, captainId: 10, memberCount: 6, district: 'Thủ Đức', wins: 6, losses: 2, draws: 0 },
];
export const teamMembers = [
    { id: 1, teamId: 1, userId: 6, role: 'Đội trưởng', number: 10, position: 'Tiền đạo', joinedAt: '2024-06-10' },
    { id: 2, teamId: 1, userId: 7, role: 'Thành viên', number: 7, position: 'Tiền vệ', joinedAt: '2024-06-15' },
    { id: 3, teamId: 1, userId: 3, role: 'Thành viên', number: 1, position: 'Thủ môn', joinedAt: '2024-07-01' },
    { id: 4, teamId: 1, userId: 10, role: 'Thành viên', number: 4, position: 'Hậu vệ', joinedAt: '2024-08-20' },
    { id: 5, teamId: 1, userId: 8, role: 'Thành viên', number: 9, position: 'Tiền đạo', joinedAt: '2025-01-11' },
];
export const tournaments = [
    { id: 1, name: 'Giải Bóng đá Phủi Sài Gòn Cup 2026', sportId: 1, venueId: 1, format: 'Loại trực tiếp', status: 'ongoing', startDate: '2026-09-01', endDate: '2026-09-20', maxTeams: 8, registeredTeams: 8, entryFee: 2000000, prizePool: 30000000, organizerId: 2 },
    { id: 2, name: 'Cầu lông Mở rộng Phú Thọ', sportId: 2, venueId: 2, format: 'Vòng tròn + Loại trực tiếp', status: 'registration', startDate: '2026-10-05', endDate: '2026-10-12', maxTeams: 16, registeredTeams: 11, entryFee: 500000, prizePool: 8000000, organizerId: 3 },
    { id: 3, name: 'Pickleball Sala Open', sportId: 3, venueId: 3, format: 'Vòng tròn', status: 'registration', startDate: '2026-10-18', endDate: '2026-10-19', maxTeams: 12, registeredTeams: 6, entryFee: 800000, prizePool: 10000000, organizerId: 4 },
    { id: 4, name: 'Giải Tennis Mùa Hè 2026', sportId: 4, venueId: 4, format: 'Loại trực tiếp', status: 'finished', startDate: '2026-06-10', endDate: '2026-06-25', maxTeams: 16, registeredTeams: 16, entryFee: 1000000, prizePool: 15000000, organizerId: 2 },
    { id: 5, name: 'Giải Bóng đá Doanh nghiệp Q4', sportId: 1, venueId: 1, format: 'Vòng tròn', status: 'draft', startDate: '2026-11-15', endDate: '2026-12-15', maxTeams: 10, registeredTeams: 0, entryFee: 3000000, prizePool: 50000000, organizerId: 2 },
];
export const tournamentTeams = [
    { tournamentId: 1, teamId: 1, seed: 1, status: 'approved', paid: true },
    { tournamentId: 1, teamId: 2, seed: 2, status: 'approved', paid: true },
    { tournamentId: 1, teamId: 3, seed: 3, status: 'approved', paid: true },
    { tournamentId: 1, teamId: 4, seed: 4, status: 'approved', paid: true },
    { tournamentId: 1, teamId: 5, seed: 5, status: 'approved', paid: true },
    { tournamentId: 1, teamId: 6, seed: 6, status: 'approved', paid: true },
    { tournamentId: 1, teamId: 7, seed: 7, status: 'approved', paid: true },
    { tournamentId: 1, teamId: 8, seed: 8, status: 'approved', paid: false },
];
export const tournamentRounds = [
    { id: 1, tournamentId: 1, name: 'Tứ kết', order: 1 },
    { id: 2, tournamentId: 1, name: 'Bán kết', order: 2 },
    { id: 3, tournamentId: 1, name: 'Chung kết', order: 3 },
];
export const matches = [
    { id: 1, tournamentId: 1, roundId: 1, homeTeamId: 1, awayTeamId: 8, homeScore: 4, awayScore: 1, courtId: 4, scheduledAt: '2026-09-02 18:00', status: 'finished' },
    { id: 2, tournamentId: 1, roundId: 1, homeTeamId: 4, awayTeamId: 5, homeScore: 2, awayScore: 2, courtId: 4, scheduledAt: '2026-09-02 19:30', status: 'finished' },
    { id: 3, tournamentId: 1, roundId: 1, homeTeamId: 2, awayTeamId: 7, homeScore: 1, awayScore: 3, courtId: 3, scheduledAt: '2026-09-03 18:00', status: 'finished' },
    { id: 4, tournamentId: 1, roundId: 1, homeTeamId: 3, awayTeamId: 6, homeScore: 2, awayScore: 0, courtId: 3, scheduledAt: '2026-09-03 19:30', status: 'finished' },
    { id: 5, tournamentId: 1, roundId: 2, homeTeamId: 1, awayTeamId: 4, homeScore: 2, awayScore: 1, courtId: 4, scheduledAt: '2026-09-07 19:00', status: 'live' },
    { id: 6, tournamentId: 1, roundId: 2, homeTeamId: 7, awayTeamId: 3, homeScore: null, awayScore: null, courtId: 4, scheduledAt: '2026-09-08 19:00', status: 'scheduled' },
    { id: 7, tournamentId: 1, roundId: 3, homeTeamId: null, awayTeamId: null, homeScore: null, awayScore: null, courtId: 4, scheduledAt: '2026-09-14 19:00', status: 'scheduled' },
];
export const paymentMethods = [
    { id: 1, name: 'MoMo', code: 'momo', active: true, share: 42 },
    { id: 2, name: 'VNPay', code: 'vnpay', active: true, share: 28 },
    { id: 3, name: 'Chuyển khoản ngân hàng', code: 'bank', active: true, share: 18 },
    { id: 4, name: 'Tiền mặt tại sân', code: 'cash', active: true, share: 12 },
    { id: 5, name: 'ZaloPay', code: 'zalopay', active: false, share: 0 },
];
export const payments = [
    { id: 'PAY-8801', bookingId: 'BK-2412', methodId: 1, amount: 810000, status: 'success', paidAt: '2026-09-06 14:05', txnRef: 'MOMO7F3A91' },
    { id: 'PAY-8802', bookingId: 'BK-2409', methodId: 2, amount: 300000, status: 'success', paidAt: '2026-09-05 20:15', txnRef: 'VNP20260905A' },
    { id: 'PAY-8803', bookingId: 'BK-2410', methodId: 4, amount: 120000, status: 'success', paidAt: '2026-09-07 07:02', txnRef: 'CASH-0007' },
    { id: 'PAY-8804', bookingId: 'BK-2411', methodId: 1, amount: 396000, status: 'pending', paidAt: '—', txnRef: 'MOMO8C11D2' },
    { id: 'PAY-8805', bookingId: 'BK-2414', methodId: 3, amount: 700000, status: 'refunded', paidAt: '2026-09-05 22:40', txnRef: 'BANK-99213' },
    { id: 'PAY-8806', bookingId: 'BK-2415', methodId: 2, amount: 180000, status: 'success', paidAt: '2026-09-05 09:14', txnRef: 'VNP20260905B' },
    { id: 'PAY-8807', bookingId: 'BK-2416', methodId: 1, amount: 400000, status: 'failed', paidAt: '2026-09-07 07:21', txnRef: 'MOMO9D22E3' },
    { id: 'PAY-8808', bookingId: 'BK-2418', methodId: 1, amount: 120000, status: 'success', paidAt: '2026-09-07 05:57', txnRef: 'MOMO1A55F0' },
];
export const vouchers = [
    { id: 1, code: 'WELCOME10', description: 'Giảm 10% cho khách mới', type: 'percent', value: 10, minOrder: 100000, usageLimit: 1000, used: 612, expiresAt: '2026-12-31', active: true },
    { id: 2, code: 'SANG50K', description: 'Giảm 50k khung giờ sáng', type: 'fixed', value: 50000, minOrder: 200000, usageLimit: 500, used: 488, expiresAt: '2026-09-30', active: true },
    { id: 3, code: 'CUP2026', description: 'Ưu đãi đội đăng ký giải', type: 'percent', value: 15, minOrder: 1000000, usageLimit: 50, used: 12, expiresAt: '2026-10-31', active: true },
    { id: 4, code: 'HE2026', description: 'Khuyến mãi hè', type: 'percent', value: 20, minOrder: 300000, usageLimit: 300, used: 300, expiresAt: '2026-08-31', active: false },
];
export const voucherUsages = [
    { id: 1, voucherId: 1, userId: 10, bookingId: 'BK-2411', discount: 44000, usedAt: '2026-09-07 06:45' },
    { id: 2, voucherId: 1, userId: 3, bookingId: 'BK-2412', discount: 90000, usedAt: '2026-09-06 14:02' },
    { id: 3, voucherId: 2, userId: 7, bookingId: 'BK-2415', discount: 20000, usedAt: '2026-09-05 09:11' },
];
export const reviews = [
    { id: 1, userId: 6, venueId: 1, courtId: 1, rating: 5, comment: 'Mặt cỏ mới, đèn sáng, chủ sân nhiệt tình. Sẽ quay lại.', createdAt: '2026-09-06', replied: true },
    { id: 2, userId: 7, venueId: 2, courtId: 5, rating: 4, comment: 'Sân tốt nhưng phòng thay đồ hơi nhỏ.', createdAt: '2026-09-05', replied: false },
    { id: 3, userId: 10, venueId: 3, courtId: 8, rating: 5, comment: 'Sân pickleball đẹp nhất Thủ Đức. Có cho thuê vợt.', createdAt: '2026-09-04', replied: true },
    { id: 4, userId: 3, venueId: 1, courtId: 4, rating: 3, comment: 'Sân 7B lưới hơi rách, cần bảo trì.', createdAt: '2026-09-03', replied: false },
    { id: 5, userId: 8, venueId: 4, courtId: 10, rating: 2, comment: 'Đặt sân xong bị hủy không báo trước.', createdAt: '2026-08-30', replied: true },
    { id: 6, userId: 7, venueId: 3, courtId: 9, rating: 5, comment: 'Giá hợp lý, chỗ đậu xe rộng.', createdAt: '2026-08-28', replied: false },
];
export const notifications = [
    { id: 1, title: 'Phiếu BK-2411 chờ xác nhận', body: 'Lý Gia Huy đặt Court 1 · 17:00–19:00', time: '5 phút trước', read: false, type: 'booking' },
    { id: 2, title: 'Thanh toán thất bại', body: 'PAY-8807 · MoMo · 400.000đ', time: '25 phút trước', read: false, type: 'payment' },
    { id: 3, title: 'Trận bán kết đang diễn ra', body: 'FC Sài Gòn Xanh 2 – 1 Gò Vấp Rangers', time: '1 giờ trước', read: false, type: 'match' },
    { id: 4, title: 'Đánh giá mới 3 sao', body: 'Sân 7B · "lưới hơi rách, cần bảo trì"', time: '4 giờ trước', read: true, type: 'review' },
    { id: 5, title: 'Cơ sở mới chờ duyệt', body: 'Sân bóng rổ Hoa Lư · Quận 1', time: 'Hôm qua', read: true, type: 'venue' },
];
export const revenueByDay = [
    { day: 'T2', revenue: 12400000, bookings: 38 },
    { day: 'T3', revenue: 10800000, bookings: 34 },
    { day: 'T4', revenue: 13900000, bookings: 42 },
    { day: 'T5', revenue: 15200000, bookings: 47 },
    { day: 'T6', revenue: 18600000, bookings: 55 },
    { day: 'T7', revenue: 26100000, bookings: 79 },
    { day: 'CN', revenue: 24300000, bookings: 72 },
];
export const bookingsBySport = [
    { sport: 'Bóng đá', value: 148 },
    { sport: 'Cầu lông', value: 96 },
    { sport: 'Pickleball', value: 84 },
    { sport: 'Tennis', value: 27 },
    { sport: 'Bóng rổ', value: 12 },
];
// Helpers
export const findUser = (id) => users.find((u) => u.id === id);
export const findCourt = (id) => courts.find((c) => c.id === id);
export const findVenue = (id) => venues.find((v) => v.id === id);
export const findSport = (id) => sports.find((s) => s.id === id);
export const findTeam = (id) => (id == null ? undefined : teams.find((t) => t.id === id));
export const findSlot = (id) => timeSlots.find((s) => s.id === id);
export const formatVND = (n) => new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND', maximumFractionDigits: 0 }).format(n);
export const formatCompactVND = (n) => {
    if (n >= 1000000000)
        return `${(n / 1000000000).toFixed(1)} tỷ`;
    if (n >= 1000000)
        return `${(n / 1000000).toFixed(1)}tr`;
    if (n >= 1000)
        return `${Math.round(n / 1000)}k`;
    return String(n);
};
export const initials = (name) => name
    .split(' ')
    .filter(Boolean)
    .slice(-2)
    .map((w) => w[0])
    .join('')
    .toUpperCase();
