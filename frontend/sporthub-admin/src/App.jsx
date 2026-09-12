import { Routes, Route, Navigate } from 'react-router-dom';
import { AppShell } from '@/components/app-shell';
import DashboardPage from '@/pages/dashboard';
import BookingsPage from '@/pages/bookings';
import MessagesPage from '@/pages/messages';
import PermissionsPage from '@/pages/permissions';
import PaymentsPage from '@/pages/payments';
import ReviewsPage from '@/pages/reviews';
import SchedulePage from '@/pages/schedule';
import TeamsPage from '@/pages/teams';
import TournamentsPage from '@/pages/tournaments';
import TournamentDetailPage from '@/pages/tournament-detail';
import UsersPage from '@/pages/users';
import VenuesPage from '@/pages/venues';
import VenueDetailPage from '@/pages/venue-detail';
import VouchersPage from '@/pages/vouchers';

export default function App() {
  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<DashboardPage />} />
        <Route path="/bookings" element={<BookingsPage />} />
        <Route path="/messages" element={<MessagesPage />} />
        <Route path="/permissions" element={<PermissionsPage />} />
        <Route path="/payments" element={<PaymentsPage />} />
        <Route path="/reviews" element={<ReviewsPage />} />
        <Route path="/schedule" element={<SchedulePage />} />
        <Route path="/teams" element={<TeamsPage />} />
        <Route path="/tournaments" element={<TournamentsPage />} />
        <Route path="/tournaments/:id" element={<TournamentDetailPage />} />
        <Route path="/users" element={<UsersPage />} />
        <Route path="/venues" element={<VenuesPage />} />
        <Route path="/venues/:id" element={<VenueDetailPage />} />
        <Route path="/vouchers" element={<VouchersPage />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </AppShell>
  );
}
