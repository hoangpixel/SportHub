import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { applyVenueAddressResult, composeVenueAddress, createVenueLocationSearch, hasSearchableAddress,
  significantAddressChange, venueAddressParts, LOCATION_LOOKUP_DELAY } from '../src/services/venue-location-search.mjs';
import { venueCoordinatePayload } from '../src/services/venue-map.mjs';

const address = { address: '123 Nguyễn Huệ', ward: 'Phường Bến Nghé', district: 'Quận 1', province: 'Hồ Chí Minh' };
const location = { latitude: 10.7761234, longitude: 106.7012345, displayName: 'Nguyễn Huệ' };

function harness(lookup = async () => location) {
  const timers = new Map();
  const calls = [];
  const results = [];
  const statuses = [];
  let index = 0;
  const search = createVenueLocationSearch({
    lookup: async (...args) => { calls.push(args); return lookup(...args); },
    onResult: result => results.push(result), onStatus: status => statuses.push(status),
    schedule: (callback, delay) => { assert.equal(delay, 650); timers.set(++index, callback); return index; },
    clear: id => timers.delete(id)
  });
  return { search, timers, calls, results, statuses, flush: async () => {
    const tasks = [...timers.values()]; timers.clear();
    await Promise.all(tasks.map(task => task()));
  } };
}

test('compose complete street/ward/district/city without changing address inputs', () => {
  assert.equal(composeVenueAddress(address), '123 Nguyễn Huệ, Phường Bến Nghé, Quận 1, Hồ Chí Minh');
  assert.equal(venueAddressParts({ ...address, city: 'Old city' }).city, 'Hồ Chí Minh');
  assert.equal(hasSearchableAddress(address), true);
  assert.equal(hasSearchableAddress({ city: 'Hồ Chí Minh' }), false);
  assert.equal(hasSearchableAddress({ address: '123 Nguyễn Huệ', city: 'Hồ Chí Minh' }), false);
});

test('650ms debounce runs only the latest complete address; closing cancels it', async () => {
  const env = harness();
  assert.equal(LOCATION_LOOKUP_DELAY, 650);
  env.search.update({});
  assert.equal(env.timers.size, 0);
  env.search.update(address);
  env.search.update({ ...address, address: '125 Nguyễn Huệ' });
  assert.equal(env.calls.length, 0);
  assert.equal(env.timers.size, 1);
  await env.flush();
  assert.equal(env.calls.length, 1);
  assert.equal(env.calls[0][0].street, '125 Nguyễn Huệ');
  assert.deepEqual(env.results, [location]);
  env.search.update(address);
  env.search.update(address, { open: false });
  await env.flush();
  assert.equal(env.calls.length, 1);
});

test('lookup uses its cache and no-result/error/invalid results never replace a marker', async () => {
  const env = harness();
  env.search.update(address); await env.flush();
  env.search.update(address); await env.flush();
  assert.equal(env.calls.length, 1);
  for (const [lookup, expected] of [[async () => null, 'empty'], [async () => { throw new Error('HTTP 503'); }, 'error'],
    [async () => ({ latitude: 91, longitude: 0 }), 'error']]) {
    const failure = harness(lookup);
    failure.search.update(address); await failure.flush();
    assert.equal(failure.statuses.at(-1), expected);
    assert.equal(failure.results.length, 0);
  }
});

test('manual click/drag cancels pending requests and wins even when a stale request resolves', async () => {
  let resolve;
  const env = harness(() => new Promise(done => { resolve = done; }));
  env.search.update(address);
  const pending = env.flush();
  env.search.manual(address);
  assert.equal(env.calls[0][1].signal.aborted, true);
  resolve(location); await pending;
  assert.equal(env.results.length, 0);
  env.search.update({ ...address, address: '123  NGUYỄN HUỆ ' });
  assert.equal(env.timers.size, 0);
  assert.equal(env.statuses.at(-1), 'manual');
  env.search.update({ ...address, address: '999 Nguyễn Huệ' });
  assert.equal(env.timers.size, 1);
});

test('new address cancels stale response; saved position is not automatically overwritten', async () => {
  let resolve;
  const env = harness(() => new Promise(done => { resolve = done; }));
  env.search.update(address);
  const pending = env.flush();
  env.search.update({ ...address, district: 'Quận 3' });
  resolve(location); await pending;
  assert.equal(env.results.length, 0);
  env.search.cancel();
  const saved = harness();
  saved.search.update(address, { preserveSaved: true });
  assert.equal(saved.timers.size, 0);
  saved.search.update(address, { force: true, preserveSaved: true }); await saved.flush();
  assert.equal(saved.results.length, 1);
  const manual = { latitude: 21, longitude: 105 };
  assert.equal(applyVenueAddressResult(manual, location), manual);
  assert.equal(applyVenueAddressResult({}, location), location);
});

test('only meaningful address changes unlock manual precedence', () => {
  assert.equal(significantAddressChange(address, { ...address, address: '123 NGUYEN HUE' }), false);
  assert.equal(significantAddressChange(address, { ...address, address: '123 Nguyễn Huêx' }), false);
  assert.equal(significantAddressChange(address, { ...address, address: '125 Nguyễn Huệ' }), true);
  assert.equal(significantAddressChange(address, { ...address, city: 'Hà Nội', province: 'Hà Nội' }), true);
});

test('confirmed coordinates serialize as numeric JSON with seven-place values, optional stays null', () => {
  assert.equal(JSON.stringify(venueCoordinatePayload(location)), '{"latitude":10.7761234,"longitude":106.7012345}');
  assert.equal(JSON.stringify(venueCoordinatePayload({})), '{"latitude":null,"longitude":null}');
});

test('map panel confirmation only changes venue form state; cancel never resets the draft', () => {
  const source = readFileSync(new URL('../src/components/shared/venue-location-panel.jsx', import.meta.url), 'utf8');
  assert.doesNotMatch(source, /\b(?:createVenue|updateVenue)\b/);
  assert.match(source, /onChange\(venueCoordinatePayload\(draft\)\);\s*touched.current = true;\s*setOpen\(false\)/);
  assert.match(source, /type="button" variant="outline" onClick=\{\(\) => setOpen\(false\)\}>Hủy/);
  assert.match(source, /!touched.current && !open/);
});
