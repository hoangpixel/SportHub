import test from 'node:test';
import assert from 'node:assert/strict';
import { normalizePhone, phoneError } from '../src/services/phone.mjs';
import { venueReferencePrices } from '../src/services/venue-reference-price.mjs';

test('contact phone accepts Vietnamese mobile/landline and normalizes separators and +84', () => {
  for (const phone of ['0901234567', '+84 901 234 567', '(090) 123-4567']) assert.equal(normalizePhone(phone), '0901234567');
  assert.equal(normalizePhone('02812345678'), '02812345678');
  assert.equal(phoneError(''), 'Vui lòng nhập số điện thoại');
  for (const phone of ['123', '09012345678', '09012abc67', '+1 901234567', '0901234567 ext 2']) assert.equal(phoneError(phone), 'Số điện thoại không hợp lệ');
});
test('reference prices display actual units separately, single prices and absent data honestly', () => {
  assert.deepEqual(venueReferencePrices([{ unitMinutes: 30, minPrice: 120000, maxPrice: 150000 }, { unitMinutes: 60, minPrice: 200000, maxPrice: 200000 }]),
    ['Khoảng 120.000–150.000đ / 30 phút', 'Khoảng 200.000đ / 60 phút']);
  assert.deepEqual(venueReferencePrices([]), ['Xem bảng giá theo khung giờ']);
  assert.deepEqual(venueReferencePrices([{ minPrice: 120000, maxPrice: 150000 }]), ['Xem bảng giá theo khung giờ']);
});
