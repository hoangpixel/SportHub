import ContractsPage from '@/admin/pages/contracts';
import { OwnerOperationsProvider } from '@/components/shared/owner-operations';
import { Routes, Route, Navigate, useLocation } from 'react-router-dom';
import { lazy, Suspense } from 'react';
import { RouteLoading, RouteLoadBoundary } from '@/components/shared/route-loading';

// Admin Shell & Pages
const AdminShell = lazy(() =>
  import('@/admin/components/admin-shell').then((module) => ({ default: module.AdminShell }))
);
const DashboardPage = lazy(() => import('@/admin/pages/dashboard'));
const BookingsPage = lazy(() => import('@/admin/pages/bookings'));
const MessagesPage = lazy(() => import('@/admin/pages/messages'));
const PermissionsPage = lazy(() => import('@/admin/pages/permissions'));
const PaymentsPage = lazy(() => import('@/admin/pages/payments'));
const ReviewsPage = lazy(() => import('@/admin/pages/reviews'));
const SchedulePage = lazy(() => import('@/admin/pages/schedule'));
const TeamsPage = lazy(() => import('@/admin/pages/teams'));
const TournamentsPage = lazy(() => import('@/admin/pages/tournaments'));
const TournamentDetailPage = lazy(() => import('@/admin/pages/tournament-detail'));
const UsersPage = lazy(() => import('@/admin/pages/users'));
const VenuesPage = lazy(() => import('@/admin/pages/venues'));
const VenueDetailPage = lazy(() => import('@/admin/pages/venue-detail'));
const VouchersPage = lazy(() => import('@/admin/pages/vouchers'));
const SportsPage = lazy(() => import('@/admin/pages/sports'));
const MatchesPage = lazy(() => import('@/admin/pages/matches'));

// User Layout & Pages
import { UserLayout } from '@/user/components/user-layout';
const UserHomePage = lazy(() => import('@/user/pages/home'));
const UserVenuesPage = lazy(() => import('@/user/pages/venues'));
const UserVenueDetailPage = lazy(() => import('@/user/pages/venue-detail'));
const UserCourtBookingPage = lazy(() => import('@/user/pages/court-booking'));
const UserBookingConfirmPage = lazy(() => import('@/user/pages/booking-confirm'));
const UserPaymentPage = lazy(() => import('@/user/pages/payment'));
const UserMyBookingsPage = lazy(() => import('@/user/pages/my-bookings'));
const UserReviewPage = lazy(() => import('@/user/pages/reviews'));
const UserProfilePage = lazy(() => import('@/user/pages/profile'));
const ProfileHistoryPage = lazy(() => import('@/user/pages/profile-history'));
const UserChangePasswordPage = lazy(() => import('@/user/pages/change-password'));
const UserMyTeamsPage = lazy(() => import('@/user/pages/my-teams'));
const UserTournamentsPage = lazy(() => import('@/user/pages/tournaments'));
const UserLoginPage = lazy(() => import('@/user/pages/login'));
const UserRegisterPage = lazy(() => import('@/user/pages/register'));
const UserOpenPlayPage = lazy(() => import('@/user/pages/open-play'));
const AdminOpenPlayPage = lazy(() => import('@/admin/pages/open-play'));

// Auth
import ProtectedRoute from '@/components/auth/ProtectedRoute';
import AccessRoute from '@/components/auth/AccessRoute';
import SeasonAdminRoute from '@/components/auth/SeasonAdminRoute';
const RankSeasonsPage = lazy(() => import('@/admin/pages/rank-seasons'));
const RankSeasonDetailPage = lazy(() =>
  import('@/admin/pages/rank-seasons').then((module) => ({ default: module.RankSeasonDetailPage }))
);
const RankReadinessPage = lazy(() =>
  import('@/admin/pages/rank-seasons').then((module) => ({ default: module.RankReadinessPage }))
);
const RankSchedulerPage = lazy(() =>
  import('@/admin/pages/rank-seasons').then((module) => ({ default: module.RankSchedulerPage }))
);
const LeaderboardPage = lazy(() => import('@/user/pages/leaderboard'));

export default function App() {
  const { pathname } = useLocation();
  return (
    <RouteLoadBoundary key={pathname}>
      <Suspense fallback={<RouteLoading />}>
        <Routes>
          {/* ===== Auth standalone routes ===== */}
          <Route path="/login" element={<UserLoginPage />} />
          <Route path="/register" element={<UserLoginPage />} />

          {/* ===== User Facing Routes ===== */}
          <Route
            path="/leaderboard"
            element={
              <UserLayout>
                <LeaderboardPage />
              </UserLayout>
            }
          />
          <Route
            path="/"
            element={
              <UserLayout>
                <UserHomePage />
              </UserLayout>
            }
          />
          <Route
            path="/venues"
            element={
              <UserLayout>
                <UserVenuesPage />
              </UserLayout>
            }
          />
          <Route
            path="/venues/:id"
            element={
              <UserLayout>
                <UserVenueDetailPage />
              </UserLayout>
            }
          />
          <Route
            path="/court-booking/:courtId"
            element={
              <UserLayout>
                <UserCourtBookingPage />
              </UserLayout>
            }
          />
          <Route
            path="/booking-confirm"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <UserBookingConfirmPage />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/payment"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <UserPaymentPage />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/my-bookings"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <UserMyBookingsPage />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/review-court"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <UserReviewPage />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/profile"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <UserProfilePage />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/profile/matches"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <ProfileHistoryPage mode="matches" />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/profile/seasons"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <ProfileHistoryPage mode="seasons" />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/change-password"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <UserChangePasswordPage />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/my-teams"
            element={
              <ProtectedRoute>
                <UserLayout>
                  <UserMyTeamsPage />
                </UserLayout>
              </ProtectedRoute>
            }
          />
          <Route
            path="/tournaments"
            element={
              <UserLayout>
                <UserTournamentsPage />
              </UserLayout>
            }
          />
          <Route
            path="/tournaments/:id"
            element={
              <UserLayout>
                <UserTournamentsPage />
              </UserLayout>
            }
          />
          <Route
            path="/open-play"
            element={
              <UserLayout>
                <UserOpenPlayPage />
              </UserLayout>
            }
          />
          <Route
            path="/open-play/:id"
            element={
              <UserLayout>
                <UserOpenPlayPage />
              </UserLayout>
            }
          />
          <Route
            path="/match-history"
            element={
              <ProtectedRoute>
                <Navigate to="/profile/matches" replace />
              </ProtectedRoute>
            }
          />

          {/* ===== Admin Routes ===== */}
          <Route
            path="/admin/rank-seasons"
            element={
              <SeasonAdminRoute>
                <AdminShell>
                  <RankSeasonsPage />
                </AdminShell>
              </SeasonAdminRoute>
            }
          />
          <Route
            path="/admin/rank-seasons/readiness"
            element={
              <SeasonAdminRoute>
                <AdminShell>
                  <RankReadinessPage />
                </AdminShell>
              </SeasonAdminRoute>
            }
          />
          <Route
            path="/admin/rank-seasons/scheduler"
            element={
              <SeasonAdminRoute>
                <AdminShell>
                  <RankSchedulerPage />
                </AdminShell>
              </SeasonAdminRoute>
            }
          />
          <Route
            path="/admin/rank-seasons/:id"
            element={
              <SeasonAdminRoute>
                <AdminShell>
                  <RankSeasonDetailPage />
                </AdminShell>
              </SeasonAdminRoute>
            }
          />
          <Route
            path="/admin/contracts"
            element={
              <AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}>
                <AdminShell>
                  <OwnerOperationsProvider>
                    <ContractsPage />
                  </OwnerOperationsProvider>
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin"
            element={
              <AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}>
                <AdminShell>
                  <DashboardPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/bookings"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={[
                  'MANAGE_BOOKINGS',
                  'VIEW_OWNER_BOOKINGS',
                  'MANAGE_OPEN_PLAY_PARTICIPANTS',
                ]}
              >
                <AdminShell>
                  <BookingsPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/open-play"
            element={
              <AccessRoute allowedPermissions={['MANAGE_OPEN_PLAY_PARTICIPANTS']}>
                <AdminShell>
                  <AdminOpenPlayPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/messages"
            element={
              <AccessRoute allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}>
                <AdminShell>
                  <MessagesPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/permissions"
            element={
              <AccessRoute allowedPermissions={['VIEW_ROLES', 'VIEW_PERMISSIONS']} requireAllPermissions>
                <AdminShell>
                  <PermissionsPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/payments"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_PAYMENTS', 'VIEW_OWNER_BOOKINGS']}
              >
                <AdminShell>
                  <PaymentsPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/reviews"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['MODERATE_REVIEWS']}
              >
                <AdminShell>
                  <ReviewsPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/schedule"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_COURTS']}
              >
                <AdminShell>
                  <SchedulePage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/teams"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_TEAMS']}
              >
                <AdminShell>
                  <TeamsPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/tournaments"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_TOURNAMENTS']}
              >
                <AdminShell>
                  <TournamentsPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/matches"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_MATCHES', 'MANAGE_MATCHES']}
              >
                <AdminShell>
                  <MatchesPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/tournaments/:id"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_TOURNAMENTS']}
              >
                <AdminShell>
                  <TournamentDetailPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/users"
            element={
              <AccessRoute allowedPermissions={['VIEW_USERS']}>
                <AdminShell>
                  <UsersPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/sports"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_SPORTS']}
              >
                <AdminShell>
                  <SportsPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/venues"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_VENUES']}
              >
                <AdminShell>
                  <VenuesPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/venues/:id"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_VENUES']}
              >
                <AdminShell>
                  <VenueDetailPage />
                </AdminShell>
              </AccessRoute>
            }
          />
          <Route
            path="/admin/vouchers"
            element={
              <AccessRoute
                allowedRoles={['ROLE_ADMIN', 'ROLE_OWNER', 'ROLE_STAFF']}
                allowedPermissions={['VIEW_VOUCHERS']}
              >
                <AdminShell>
                  <VouchersPage />
                </AdminShell>
              </AccessRoute>
            }
          />

          {/* ===== Fallback ===== */}
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </Suspense>
    </RouteLoadBoundary>
  );
}
