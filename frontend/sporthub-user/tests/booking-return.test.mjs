import test from 'node:test';
import assert from 'node:assert/strict';
import { bookingReturnTarget } from '../src/services/booking-return.mjs';

test('court/date come from booking details after refresh and selected slots are discarded', () => {
  const target = bookingReturnTarget({ slots: [{ courtId: 2, date: '2026-12-01T00:00:00', startTime: '18:00:00' }] }, Date.parse('2026-11-29T12:00:00Z'));
  assert.equal(target.to, '/court-booking/2?date=2026-12-01');
  assert.deepEqual(target.state, { date: '2026-12-01', resetSelection: true });
});
test('past/out-of-window dates select today at the venue, never the venue listing', () => {
  for (const date of ['2026-11-28', '2026-12-08', undefined]) {
    const target = bookingReturnTarget({ slots: [{ courtId: 2, date }] }, Date.parse('2026-11-29T18:00:00Z'));
    assert.equal(target.to, '/court-booking/2?date=2026-11-30');
  }
  assert.equal(bookingReturnTarget(null), null);
  assert.equal(bookingReturnTarget({ slots: [{ courtName: 'Cannot infer an ID' }] }), null);
});
