import { Routes, Route, Navigate } from 'react-router-dom';

// Admin Shell & Pages
import { AdminShell } from '@/admin/components/admin-shell';
import SportsPage from '@/admin/pages/sports';
import DashboardPage from '@/admin/pages/dashboard';
import BookingsPage from '@/admin/pages/bookings';
import MessagesPage from '@/admin/pages/messages';
import PermissionsPage from '@/admin/pages/permissions';
import PaymentsPage from '@/admin/pages/payments';
import ReviewsPage from '@/admin/pages/reviews';
import SchedulePage from '@/admin/pages/schedule';
import TeamsPage from '@/admin/pages/teams';
import TournamentsPage from '@/admin/pages/tournaments';
import TournamentDetailPage from '@/admin/pages/tournament-detail';
import UsersPage from '@/admin/pages/users';
import VenuesPage from '@/admin/pages/venues';
import VenueDetailPage from '@/admin/pages/venue-detail';
import VouchersPage from '@/admin/pages/vouchers';

// User Layout & Pages
import { UserLayout } from '@/user/components/user-layout';
import UserHomePage from '@/user/pages/home';
import UserOpenPlayPage from '@/user/pages/open-play';
import UserVenuesPage from '@/user/pages/venues';
import UserVenueDetailPage from '@/user/pages/venue-detail';
import UserCourtBookingPage from '@/user/pages/court-booking';
import UserBookingConfirmPage from '@/user/pages/booking-confirm';
import UserPaymentPage from '@/user/pages/payment';
import UserMyBookingsPage from '@/user/pages/my-bookings';
import UserReviewPage from '@/user/pages/reviews';
import UserChatSupportPage from '@/user/pages/chat-support';
import UserProfilePage from '@/user/pages/profile';
import UserChangePasswordPage from '@/user/pages/change-password';
import UserMyTeamsPage from '@/user/pages/my-teams';
import UserTournamentsPage from '@/user/pages/tournaments';
import UserLoginPage from '@/user/pages/login';
import UserRegisterPage from '@/user/pages/register';

export default function App() {
  return (
    <Routes>
      {/* ===== Auth standalone routes ===== */}
      <Route path="/login" element={<UserLoginPage />} />
      <Route path="/register" element={<UserRegisterPage />} />

      {/* ===== User Facing Routes ===== */}
      <Route path="/" element={<UserLayout><UserHomePage /></UserLayout>} />
      <Route path="/venues" element={<UserLayout><UserVenuesPage /></UserLayout>} />
      <Route path="/open-play" element={<UserLayout><UserOpenPlayPage /></UserLayout>} />
      <Route path="/venues/:id" element={<UserLayout><UserVenueDetailPage /></UserLayout>} />
      <Route path="/court-booking/:courtId" element={<UserLayout><UserCourtBookingPage /></UserLayout>} />
      <Route path="/booking-confirm" element={<UserLayout><UserBookingConfirmPage /></UserLayout>} />
      <Route path="/payment" element={<UserLayout><UserPaymentPage /></UserLayout>} />
      <Route path="/my-bookings" element={<UserLayout><UserMyBookingsPage /></UserLayout>} />
      <Route path="/review-court" element={<UserLayout><UserReviewPage /></UserLayout>} />
      <Route path="/chat-support" element={<UserLayout><UserChatSupportPage /></UserLayout>} />
      <Route path="/profile" element={<UserLayout><UserProfilePage /></UserLayout>} />
      <Route path="/change-password" element={<UserLayout><UserChangePasswordPage /></UserLayout>} />
      <Route path="/my-teams" element={<UserLayout><UserMyTeamsPage /></UserLayout>} />
      <Route path="/tournaments" element={<UserLayout><UserTournamentsPage /></UserLayout>} />
      <Route path="/tournaments/:id" element={<UserLayout><UserTournamentsPage /></UserLayout>} />

      {/* ===== Admin Routes ===== */}
      
      <Route path="/admin" element={<AdminShell><DashboardPage /></AdminShell>} />
      <Route path="/admin/sports" element={<AdminShell><SportsPage /></AdminShell>} />
      <Route path="/admin/bookings" element={<AdminShell><BookingsPage /></AdminShell>} />
      <Route path="/admin/messages" element={<AdminShell><MessagesPage /></AdminShell>} />
      <Route path="/admin/permissions" element={<AdminShell><PermissionsPage /></AdminShell>} />
      <Route path="/admin/payments" element={<AdminShell><PaymentsPage /></AdminShell>} />
      <Route path="/admin/reviews" element={<AdminShell><ReviewsPage /></AdminShell>} />
      <Route path="/admin/schedule" element={<AdminShell><SchedulePage /></AdminShell>} />
      <Route path="/admin/teams" element={<AdminShell><TeamsPage /></AdminShell>} />
      <Route path="/admin/tournaments" element={<AdminShell><TournamentsPage /></AdminShell>} />
      <Route path="/admin/tournaments/:id" element={<AdminShell><TournamentDetailPage /></AdminShell>} />
      <Route path="/admin/users" element={<AdminShell><UsersPage /></AdminShell>} />
      <Route path="/admin/venues" element={<AdminShell><VenuesPage /></AdminShell>} />
      <Route path="/admin/venues/:id" element={<AdminShell><VenueDetailPage /></AdminShell>} />
      <Route path="/admin/vouchers" element={<AdminShell><VouchersPage /></AdminShell>} />

      {/* Fallback */}
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}




