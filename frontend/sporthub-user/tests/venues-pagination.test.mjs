import test from 'node:test';
import assert from 'node:assert/strict';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

async function venuesPage() {
  const { VenueRating } = loadComponent('components/shared/venue-rating.jsx', { 'lucide-react': icons });
  const venues = Array.from({ length: 13 }, (_, index) => ({ id: index + 1, name: `Venue ${String(index + 1).padStart(2, '0')}`, averageRating: index === 0 ? 3.5 : null, publicReviewCount: index === 0 ? 4 : 0 }));
  const courts = venues.map(venue => ({ id: venue.id, venueId: venue.id, name: `Court ${String(venue.id).padStart(2, '0')}` }));
  const { default: Page } = loadComponent('user/pages/venues.jsx', {
    '@/components/shared/venue-rating': { VenueRating },
    'react-router-dom': { useSearchParams: () => [new URLSearchParams()], Link: ({ to, children }) => element('a', { href: to }, children) },
    'lucide-react': icons,
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
    '@/components/ui/input': { Input: props => element('input', props) },
    '@/components/ui/button': { Button: ({ asChild, children, ...props }) => asChild ? children : element('button', props, children) },
    '@/components/ui/select': Object.fromEntries(['Select', 'SelectContent', 'SelectItem', 'SelectTrigger', 'SelectValue'].map(name => [name, wrapper])),
    '@/services/venueService': {
      getVenues: async () => venues, getCourts: async () => courts, getSports: async () => [],
      apiError: error => error.message, formatVND: String, getDefaultVenueImage: () => '/venue.png',
      getDefaultCourtImage: () => '/court.png', formatVenueTime: value => value || '', formatCourtType: value => value || 'Court',
      getVenueActiveFacilityNames: () => [], cleanVenueDescription: () => '',
    },
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
    '@/components/shared/AddressFilters': { __esModule: true, default: () => null },
    '@/services/venue-location': { getDistrict: () => '', getWard: () => '', sameLocation: (left, right) => left === right },
    '@/components/shared/ScrollReveal': { ScrollReveal: wrapper },
    '../components/venue-area-map': { VenueAreaMap: () => element('div', { 'data-venue-map': true }) },
  });
  return render(Page);
}

test('venue and court pagination stays below results and retains page navigation', async () => {
  const view = await venuesPage();
  try {
    const pagination = () => view.container.querySelector('nav[aria-label="Phân trang danh sách sân và cơ sở"]');
    const links = prefix => [...view.container.querySelectorAll(`a[href^="${prefix}"]`)];
    const assertBelowResults = prefix => {
      const nav = pagination();
      const results = links(prefix);
      assert.ok(results.length > 0);
      assert.ok(results.every(link => link.compareDocumentPosition(nav) & view.window.Node.DOCUMENT_POSITION_FOLLOWING));
      assert.equal(nav.parentElement.lastElementChild, nav);
      assert.equal(view.container.querySelectorAll('nav').length, 1);
    };
    assertBelowResults('/venues/');
    assert.match(pagination().textContent, /Trang 1 \/ 2/);
    assert.equal(pagination().querySelector('button').disabled, true);
    await view.event([...pagination().querySelectorAll('button')].find(button => button.textContent === 'Sau'), 'click');
    assert.match(pagination().textContent, /Trang 2 \/ 2/);
    assert.match(links('/venues/').map(link => link.textContent).join(' '), /Venue 13/);
    assertBelowResults('/venues/');
    await view.event([...view.container.querySelectorAll('button')].find(button => button.textContent === 'Danh sách sân'), 'click');
    assert.match(pagination().textContent, /Trang 1 \/ 2/);
    assertBelowResults('/court-booking/');
    await view.event([...pagination().querySelectorAll('button')].find(button => button.textContent === 'Sau'), 'click');
    assert.match(pagination().textContent, /Trang 2 \/ 2/);
    assertBelowResults('/court-booking/');
    assert.equal(links('/court-booking/').length, 1);
    await view.event([...pagination().querySelectorAll('button')].find(button => button.textContent === 'Trước'), 'click');
    assert.match(pagination().textContent, /Trang 1 \/ 2/);
    assert.equal(links('/court-booking/').length, 12);
  } finally { await view.cleanup(); }
});

test('venue cards show the aggregate returned with the list under the venue name', async () => {
  const view = await venuesPage();
  try {
    const ratings = view.container.querySelectorAll('[aria-label="Đánh giá công khai của cơ sở"]');
    assert.equal(ratings.length, 12); assert.match(ratings[0].textContent, /3,5 trên 5 sao\(4\) đánh giá công khai/);
    assert.equal(ratings[0].previousElementSibling.textContent.trim(), 'Venue 01');
    assert.equal(ratings[1].textContent, 'Chưa có đánh giá');
  } finally { await view.cleanup(); }
});
