import test from 'node:test';
import assert from 'node:assert/strict';
import { groupPaymentSlots } from '../src/services/payment-slots.mjs';

test('adjacent slots merge only within the same court, venue and day without mutating details', () => {
  const slot = { courtId: 1, venueId: 1, date: '2026-11-29', courtName: 'Sân A' };
  const details = [
    { ...slot, detailId: 2, startTime: '18:00:00', endTime: '19:00:00' },
    { ...slot, detailId: 1, startTime: '17:00:00', endTime: '18:00:00' },
    { ...slot, detailId: 3, startTime: '20:00:00', endTime: '21:00:00' },
    { ...slot, courtId: 2, detailId: 4, startTime: '19:00:00', endTime: '20:00:00' },
    { ...slot, date: '2026-11-30', detailId: 5, startTime: '19:00:00', endTime: '20:00:00' },
  ];
  const original = structuredClone(details);
  const groups = groupPaymentSlots(details);
  assert.equal(groups.length, 4);
  assert.equal(groups[0].startTime, '17:00:00');
  assert.equal(groups[0].endTime, '19:00:00');
  assert.deepEqual(groups[0].detailIds, [1, 2]);
  assert.deepEqual(details, original);
  assert.deepEqual(groupPaymentSlots(), []);
});
