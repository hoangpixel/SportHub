import test from 'node:test';
import assert from 'node:assert/strict';
import { formatVoucherDate, voucherStatus, formatVoucherNumber, parseVoucherNumber, validVoucherNumber, voucherPageNumbers } from '../src/services/voucher-admin.mjs';

test('voucher status uses real activation, Vietnam expiry and quota including zero', () => {
  const now = Date.parse('2026-11-22T05:00:00Z');
  const voucher = { isActive: true, expiryDate: '2026-12-31T13:37:00', used: 0, usageLimit: 10 };
  assert.equal(voucherStatus(voucher, now), 'active');
  assert.equal(voucherStatus({ ...voucher, usageLimit: 0 }, now), 'exhausted');
  assert.equal(voucherStatus({ ...voucher, used: 10 }, now), 'exhausted');
  assert.equal(voucherStatus({ ...voucher, used: 11 }, now), 'exhausted');
  assert.equal(voucherStatus({ ...voucher, expiryDate: '2026-11-22T12:00:00', usageLimit: 0 }, now), 'expired');
  assert.equal(voucherStatus({ ...voucher, isActive: false }, now), 'stopped');
  assert.equal(voucherStatus({ ...voucher, startDate: '2026-11-22T12:01:00' }, now), 'scheduled');
  assert.equal(voucherStatus({ ...voucher, startDate: '2026-11-22T12:00:00' }, now), 'active');
  assert.equal(formatVoucherDate('2026-12-31T13:37:00'), '31/12/2026, 13:37');
  assert.equal(formatVoucherDate('2026-12-31T06:37:00Z'), '31/12/2026, 13:37');
});

test('Vietnamese numeric editing preserves blank, explicit zero, grouping and decimal API values', () => {
  assert.equal(parseVoucherNumber(''), '');
  assert.equal(parseVoucherNumber('0'), '0');
  assert.equal(parseVoucherNumber('01'), '1');
  for (const text of ['100000', '100.000']) assert.equal(parseVoucherNumber(text), '100000');
  assert.equal(formatVoucherNumber('1000000'), '1.000.000');
  assert.equal(formatVoucherNumber('100000.25'), '100.000,25');
  assert.equal(parseVoucherNumber('100.000,25'), '100000.25');
  assert.equal(parseVoucherNumber('30,25', false), '30.25');
  assert.equal(parseVoucherNumber('30.25', false), '30.25');
  assert.equal(parseVoucherNumber('30,255', false), null);
  assert.equal(validVoucherNumber('', 0, 100), false);
  assert.equal(validVoucherNumber('0', 0, 100), true);
  assert.equal(validVoucherNumber('0', 0.01, 100), false);
  assert.equal(validVoucherNumber('100.01', 0.01, 100), false);
  assert.equal(validVoucherNumber('10000', 0, 2147483647, true), true);
  assert.equal(validVoucherNumber('10.5', 0, 2147483647, true), false);
});

test('page numbers show short lists fully and keep first, last and current neighbors for long lists', () => {
  assert.deepEqual(voucherPageNumbers(1,1),[1]);
  assert.deepEqual(voucherPageNumbers(2,2),[1,2]);
  assert.deepEqual(voucherPageNumbers(1,10),[1,2,3,4,5,'…',10]);
  assert.deepEqual(voucherPageNumbers(5,10),[1,'…',4,5,6,'…',10]);
  assert.deepEqual(voucherPageNumbers(10,10),[1,'…',6,7,8,9,10]);
});
