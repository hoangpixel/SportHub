import { Routes, Route, Navigate } from 'react-router-dom';

// Admin Shell & Pages
import { AdminShell } from '@/admin/components/admin-shell';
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
import SportsPage from '@/admin/pages/sports';

// User Layout & Pages
import { UserLayout } from '@/user/components/user-layout';
import UserHomePage from '@/user/pages/home';
import UserVenuesPage from '@/user/pages/venues';
import UserVenueDetailPage from '@/user/pages/venue-detail';
import UserCourtBookingPage from '@/user/pages/court-booking';
import UserBookingConfirmPage from '@/user/pages/booking-confirm';
import UserPaymentPage from '@/user/pages/payment';
import UserMyBookingsPage from '@/user/pages/my-bookings';
import UserReviewPage from '@/user/pages/reviews';
import UserProfilePage from '@/user/pages/profile';
import UserChangePasswordPage from '@/user/pages/change-password';
import UserMyTeamsPage from '@/user/pages/my-teams';
import UserTournamentsPage from '@/user/pages/tournaments';
import UserLoginPage from '@/user/pages/login';
import UserRegisterPage from '@/user/pages/register';
import UserOpenPlayPage from '@/user/pages/open-play';

// Auth
import ProtectedRoute from '@/components/auth/ProtectedRoute';
import AccessRoute from '@/components/auth/AccessRoute';
import SeasonAdminRoute from '@/components/auth/SeasonAdminRoute';
import RankSeasonsPage, { RankSeasonDetailPage, RankReadinessPage, RankSchedulerPage } from '@/admin/pages/rank-seasons';
import LeaderboardPage from '@/user/pages/leaderboard';

export default function App() {
  return (
    <Routes>

      {/* ===== Auth standalone routes ===== */}
      <Route path="/login" element={<UserLoginPage />} />
      <Route path="/register" element={<UserLoginPage />} />

      {/* ===== User Facing Routes ===== */}
      <Route path="/leaderboard" element={<UserLayout><LeaderboardPage /></UserLayout>} />
      <Route path="/" element={<UserLayout><UserHomePage /></UserLayout>} />
      <Route path="/venues" element={<UserLayout><UserVenuesPage /></UserLayout>} />
      <Route path="/venues/:id" element={<UserLayout><UserVenueDetailPage /></UserLayout>} />
      <Route path="/court-booking/:courtId" element={<UserLayout><UserCourtBookingPage /></UserLayout>} />
      <Route path="/booking-confirm" element={<ProtectedRoute><UserLayout><UserBookingConfirmPage /></UserLayout></ProtectedRoute>} />
      <Route path="/payment" element={<ProtectedRoute><UserLayout><UserPaymentPage /></UserLayout></ProtectedRoute>} />
      <Route path="/my-bookings" element={<ProtectedRoute><UserLayout><UserMyBookingsPage /></UserLayout></ProtectedRoute>} />
      <Route path="/review-court" element={<UserLayout><UserReviewPage /></UserLayout>} />
      <Route path="/profile" element={<ProtectedRoute><UserLayout><UserProfilePage /></UserLayout></ProtectedRoute>} />
      <Route path="/change-password" element={<ProtectedRoute><UserLayout><UserChangePasswordPage /></UserLayout></ProtectedRoute>} />
      <Route path="/my-teams" element={<ProtectedRoute><UserLayout><UserMyTeamsPage /></UserLayout></ProtectedRoute>} />
      <Route path="/tournaments" element={<UserLayout><UserTournamentsPage /></UserLayout>} />
      <Route path="/tournaments/:id" element={<UserLayout><UserTournamentsPage /></UserLayout>} />
      <Route path="/open-play" element={<UserLayout><UserOpenPlayPage /></UserLayout>} />
      <Route path="/match-history" element={<ProtectedRoute><UserLayout><UserOpenPlayPage /></UserLayout></ProtectedRoute>} />

      {/* ===== Admin Routes ===== */}
      <Route path="/admin/rank-seasons" element={<SeasonAdminRoute><AdminShell><RankSeasonsPage /></AdminShell></SeasonAdminRoute>} />
      <Route path="/admin/rank-seasons/readiness" element={<SeasonAdminRoute><AdminShell><RankReadinessPage /></AdminShell></SeasonAdminRoute>} />
      <Route path="/admin/rank-seasons/scheduler" element={<SeasonAdminRoute><AdminShell><RankSchedulerPage /></AdminShell></SeasonAdminRoute>} />
      <Route path="/admin/rank-seasons/:id" element={<SeasonAdminRoute><AdminShell><RankSeasonDetailPage /></AdminShell></SeasonAdminRoute>} />
      <Route path="/admin" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}><AdminShell><DashboardPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/bookings" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['MANAGE_BOOKINGS', 'VIEW_OWNER_BOOKINGS']}><AdminShell><BookingsPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/messages" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_SUPPORT', 'MANAGE_SUPPORT']}><AdminShell><MessagesPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/permissions" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_ROLES', 'VIEW_PERMISSIONS']} requireAllPermissions><AdminShell><PermissionsPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/payments" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_PAYMENTS']}><AdminShell><PaymentsPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/reviews" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['MODERATE_REVIEWS']}><AdminShell><ReviewsPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/schedule" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_COURTS']}><AdminShell><SchedulePage /></AdminShell></AccessRoute>} />
      <Route path="/admin/teams" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_TEAMS']}><AdminShell><TeamsPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/tournaments" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_TOURNAMENTS']}><AdminShell><TournamentsPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/tournaments/:id" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_TOURNAMENTS']}><AdminShell><TournamentDetailPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/users" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_USERS']}><AdminShell><UsersPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/sports" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_SPORTS']}><AdminShell><SportsPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/venues" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_VENUES']}><AdminShell><VenuesPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/venues/:id" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_VENUES']}><AdminShell><VenueDetailPage /></AdminShell></AccessRoute>} />
      <Route path="/admin/vouchers" element={<AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']} allowedPermissions={['VIEW_VOUCHERS']}><AdminShell><VouchersPage /></AdminShell></AccessRoute>} />

      {/* ===== Fallback ===== */}
      <Route path="*" element={<Navigate to="/" replace />} />

    </Routes>
  );
}
