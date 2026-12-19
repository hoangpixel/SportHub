import test from 'node:test';
import assert from 'node:assert/strict';
import { act, useState } from 'react';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

const court = (id, name) => ({ id, name, sportId: 1 });
const page = (courtId, total = 1, averageRating = 4, comment = `Review court ${courtId}`) => ({
  courtId, total, averageRating,
  items: total ? [{ id: courtId, rating: averageRating, comment, author: 'Khách đã chơi', createdAt: '2026-11-27T00:00:00Z' }] : [],
});
const deferred = () => { let resolve; const promise = new Promise(done => { resolve = done; }); return { promise, resolve }; };

async function venuePage(courtsByVenue, readReviews, { readVenue } = {}) {
  const calls = [];
  let routeId = Object.keys(courtsByVenue)[0], changeRoute;
  const common = {
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
    '@/components/ui/button': { Button: ({ children, asChild, variant, size, ...props }) => asChild ? children : element('button', props, children) },
  };
  const { VenueRating, RatingSummary } = loadComponent('components/shared/venue-rating.jsx', {
    'lucide-react': { Star: props => element('svg', props) },
  });
  const { CourtReviews } = loadComponent('components/shared/court-reviews.jsx', {
    ...common,
    './venue-rating': { RatingSummary },
    '@/services/reviewService': {
      getCourtReviews: (id, skip, take) => { calls.push({ id, skip, take }); return readReviews(id, skip, take); },
      reviewError: error => error.message,
    },
  });
  const { default: Page } = loadComponent('user/pages/venue-detail.jsx', {
    ...common,
    'react-router-dom': { useParams: () => ({ id: routeId }), Link: ({ children, to }) => element('a', { href: to }, children) },
    'lucide-react': icons,
    '@/components/shared/court-reviews': { CourtReviews },
    '@/components/shared/venue-rating': { VenueRating },
    '@/services/venueService': {
      getVenue: readVenue || (async id => ({ id: Number(id), name: `Venue ${id}` })),
      getCourts: async ({ venueId }) => courtsByVenue[venueId], getSports: async () => [],
      getCourt: async id => ({ ...Object.values(courtsByVenue).flat().find(court => court.id === id), schedules: [] }),
      formatVenueTime: value => value?.slice(0, 5) || '',
      formatCourtType: value => value || 'Chưa cập nhật loại sân',
      formatCourtScheduleSummary: () => 'Chưa cấu hình giờ chơi',
      getDefaultVenueImage: () => '/venue.png', getDefaultCourtImage: () => '/court.png',
      getVenueActiveFacilityNames: () => [], cleanVenueDescription: text => text,
      apiError: error => error.message, formatVND: price => String(price),
    },
  });
  function Host() { const [id, setId] = useState(routeId); routeId = id; changeRoute = setId; return element(Page); }
  const view = await render(Host); await view.flush();
  return { ...view, calls, async route(id) { await act(async () => changeRoute(String(id))); await view.flush(); } };
}
const reviews = view => view.container.querySelector('#court-reviews');
const next = view => [...reviews(view).querySelectorAll('button')].find(button => button.textContent === 'Sau');
async function choose(view, id) { const select = view.container.querySelector('select'); select.value = String(id); await view.event(select, 'change'); }

test('single court mounts public reviews below court cards using the real returned ID', async () => {
  const view = await venuePage({ 7: [court(443, 'Sân duy nhất')] }, async id => page(id, 8, 4.25));
  try {
    assert.equal(view.container.querySelector('select'), null);
    assert.deepEqual(view.calls, [{ id: 443, skip: 0, take: 5 }]);
    assert.match(reviews(view).textContent, /4,25 trên 5 sao\(8\) đánh giá công khai/);
    const stars = reviews(view).querySelector('span[aria-hidden="true"]');
    assert.equal(stars.children.length, 5);
    assert.deepEqual([...stars.querySelectorAll('[style]')].map(star => star.style.clipPath),
      [...Array(4).fill('inset(0px 0% 0px 0px)'), 'inset(0px 75% 0px 0px)']);
    assert.match(reviews(view).textContent, /Review court 443/);
    const bookingLink = view.container.querySelector('a[href="/court-booking/443"]');
    const heading = view.container.querySelector('#venue-reviews-title');
    assert.equal(heading.textContent, 'Đánh giá theo sân');
    assert.ok(bookingLink.compareDocumentPosition(heading) & view.window.Node.DOCUMENT_POSITION_FOLLOWING);
  } finally { await view.cleanup(); }
});

test('venue detail shows its own aggregate under the name and keeps the separate court reviews', async () => {
  const view = await venuePage({ 7: [court(33, 'Sân A'), court(88, 'Sân B')] }, id => Promise.resolve(page(id, 1, 5)), {
    readVenue: async id => ({ id: Number(id), name: 'Cơ sở demo', averageRating: 3.5, publicReviewCount: 1727 }),
  });
  try {
    const rating = view.container.querySelector('[aria-label="Đánh giá công khai của cơ sở"]');
    assert.match(rating.textContent, /3,5 trên 5 sao\(1\.727\) đánh giá công khai/); assert.equal(rating.previousElementSibling.tagName, 'H1');
    assert.equal(rating.querySelector('span[aria-hidden=true]').children.length, 5);
    assert.ok(view.container.querySelector('#court-reviews')); assert.equal(view.calls.length, 1);
  } finally { await view.cleanup(); }
});

test('court selection clears old content immediately and refreshes list, count and average', async () => {
  const second = deferred();
  const view = await venuePage({ 7: [court(33, 'Sân A'), court(88, 'Sân B')] }, id => id === 88 ? second.promise : Promise.resolve(page(id, 6, 4.5)));
  try {
    assert.deepEqual([...view.container.querySelectorAll('option')].map(option => [option.value, option.textContent]), [['33', 'Sân A'], ['88', 'Sân B']]);
    await choose(view, 88);
    assert.doesNotMatch(reviews(view).textContent, /Review court 33|4,5 trên 5 sao|\(6\) đánh giá công khai/);
    assert.match(reviews(view).textContent, /Đang tải/);
    await act(async () => second.resolve(page(88, 2, 1.5)));
    assert.match(reviews(view).textContent, /1,5 trên 5 sao\(2\) đánh giá công khai/);
    assert.match(reviews(view).textContent, /Review court 88/);
    assert.deepEqual(view.calls.at(-1), { id: 88, skip: 0, take: 5 });
  } finally { await view.cleanup(); }
});

test('switching court resets pagination and discards a late response from the previous court', async () => {
  const oldPage = deferred();
  const view = await venuePage({ 7: [court(33, 'Sân A'), court(88, 'Sân B')] }, (id, skip) => skip ? oldPage.promise : Promise.resolve(page(id, 6, id === 33 ? 4 : 2)));
  try {
    await view.event(next(view), 'click');
    assert.deepEqual(view.calls.at(-1), { id: 33, skip: 5, take: 5 });
    await choose(view, 88);
    assert.deepEqual(view.calls.at(-1), { id: 88, skip: 0, take: 5 });
    await act(async () => oldPage.resolve(page(33, 20, 5, 'Late old court')));
    assert.match(reviews(view).textContent, /Review court 88/);
    assert.doesNotMatch(reviews(view).textContent, /Late old court|\(20\) đánh giá/);
  } finally { await view.cleanup(); }
});

test('changing venue resets the selected court and ignores an outstanding old-venue response', async () => {
  const oldCourt = deferred();
  const view = await venuePage({ 7: [court(33, 'Sân A'), court(88, 'Sân B')], 8: [court(105, 'Sân cơ sở mới')] }, id => id === 88 ? oldCourt.promise : Promise.resolve(page(id)));
  try {
    await choose(view, 88); await view.route(8);
    assert.equal(view.container.querySelector('select'), null);
    assert.match(reviews(view).textContent, /Review court 105/);
    assert.deepEqual(view.calls.at(-1), { id: 105, skip: 0, take: 5 });
    await act(async () => oldCourt.resolve(page(88, 99, 5, 'Old venue result')));
    assert.doesNotMatch(view.container.textContent, /Old venue result|\(99\) đánh giá/);
  } finally { await view.cleanup(); }
});

test('empty venues do not request reviews; empty review lists do not display a made-up rating', async () => {
  const view = await venuePage({ 7: [], 8: [court(105, 'Sân mới')] }, async id => page(id, 0, 0));
  try {
    assert.equal(reviews(view), null); assert.deepEqual(view.calls, []);
    assert.match(view.container.textContent, /Chưa có sân để hiển thị đánh giá/);
    await view.route(8);
    assert.match(reviews(view).textContent, /Chưa có điểm\(0\) đánh giá công khai/);
    assert.doesNotMatch(reviews(view).textContent, /0\/5/);
  } finally { await view.cleanup(); }
});

test('review errors are cleared when selecting another court', async () => {
  const view = await venuePage({ 7: [court(33, 'Sân A'), court(88, 'Sân B')] }, id => id === 33 ? Promise.reject(new Error('Review unavailable')) : Promise.resolve(page(id)));
  try {
    assert.match(reviews(view).querySelector('[role="alert"]').textContent, /Review unavailable/);
    await choose(view, 88);
    assert.equal(reviews(view).querySelector('[role="alert"]'), null);
    assert.match(reviews(view).textContent, /Review court 88/);
  } finally { await view.cleanup(); }
});

test('failed venue navigation shows an error rather than stale reviews or a permanent loading state', async () => {
  const view = await venuePage({ 7: [court(33, 'Sân A')], 8: [] }, async id => page(id), {
    readVenue: async id => { if (String(id) === '8') throw new Error('Venue unavailable'); return { id: 7, name: 'Venue 7' }; },
  });
  try {
    await view.route(8);
    assert.equal(reviews(view), null);
    assert.match(view.container.textContent, /Venue unavailable/);
    assert.doesNotMatch(view.container.textContent, /Review court 33/);
  } finally { await view.cleanup(); }
});
