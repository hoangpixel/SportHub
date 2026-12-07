import * as contract from '../../src/services/court-contract.mjs';
import * as bookingSelection from '../../src/services/bookingSelection.js';
import { loadComponent, render, element, wrapper, icons } from './render-component.mjs';

export const slot = (id, startTime, endTime, flags = {}) => ({ timeSlotId: id, startTime, endTime,
  price: 100000, isPast: false, isOccupied: false, isAvailable: true, ...flags });
export const court = { id: 1, venueId: 2, name: 'Sân kiểm thử', sportId: 2,
  schedules: [{ dayOfWeek: 4, openTime: '00:00:00', closeTime: '1.00:00:00', isClosed: false }] };

export async function bookingPage(slots, { now = '2026-11-19T05:31:00Z', availability = slots, courts = [court] } = {}) {
  const oldNow = Date.now;
  const calls = [];
  const navigations = [];
  const { BookingSummaryBar } = loadComponent('components/shared/booking-summary-bar.jsx', {
    'react-router-dom': { Link: ({ children, to, ...props }) => element('a', { href: to, ...props }, children) },
    'lucide-react': icons,
    './booking-summary-bar.css': {},
    '@/services/payment-slots.mjs': { groupPaymentSlots: () => [] },
    '@/components/ui/button': { Button: ({ children, ...props }) => element('button', props, children) },
  });
  const { default: Page } = loadComponent('user/pages/court-booking.jsx', {
    '@/components/shared/booking-summary-bar': { BookingSummaryBar },
    '@/services/court-contract.mjs': contract,
    '@/services/bookingSelection': bookingSelection,
    './court-booking.css': {},
    '@/components/shared/use-pending-booking': { usePendingBooking: () => ({ blocked: false }) },
    '@/user/components/recurring-booking-form': { RecurringBookingForm: () => null },
    'react-router-dom': { useParams: () => ({ courtId: '1' }), useNavigate: () => (...args) => navigations.push(args),
      useLocation: () => ({ state: null }),
      Link: ({ children, to }) => element('a', { href: to }, children) },
    'lucide-react': new Proxy({}, { get: (_, name) => name === 'Check' ? () => element('span', null, '✓') : icons[name] }),
    '@/components/ui/input': { Input: (props) => element('input', props) },
    '@/services/open-play': loadComponent('services/open-play.js', {}),
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
    '@/components/ui/button': { Button: ({ children, ...props }) => element('button', props, children) },
    '@/services/venueService': {
      getCourt: async id => courts.find(item => item.id === Number(id)), getCourts: async () => courts,
      getVenue: async () => ({ id: 2, name: 'Real Madrid' }),
      getCourtBaseSlots: async (id, date) => { calls.push(['base', id, date]); return typeof slots === 'function' ? slots(id, date) : slots; },
      getAvailability: async (id, date) => { calls.push(['availability', id, date]);
        if (availability instanceof Error) throw availability;
        return typeof availability === 'function' ? availability(id, date) : availability; },
      formatVenueTime: value => value ? String(value).slice(0, 5) : '',
      formatCourtType: value => value || 'Court',
      getCourtScheduleForDate: (schedules, date) => schedules?.find(schedule => Number(schedule.dayOfWeek) === new Date(`${date}T00:00:00Z`).getUTCDay()) || null,
      formatScheduleRange: schedule => schedule && !schedule.isClosed ? `${String(schedule.openTime).slice(0, 5)} – ${String(schedule.closeTime).slice(0, 5)}` : 'Chưa cấu hình giờ chơi',
      apiError: error => error.message,
      getDefaultCourtImage: () => '/images/court_default.jpg',
    },
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
    '@/services/toast': { showToast: () => {} },
  });
  Date.now = () => Date.parse(now);
  try {
    const view = await render(Page);
    await view.flush();
    return { ...view, calls, navigations, async cleanup() { await view.cleanup(); Date.now = oldNow; } };
  } catch (error) { Date.now = oldNow; throw error; }
}
