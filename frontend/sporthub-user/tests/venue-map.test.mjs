import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { venuePosition, venueCoordinatePayload, venueMapMarkers, VIETNAM_CENTER } from '../src/services/venue-map.mjs';

test('map coordinate order is latitude/longitude and accepts zero, bounds and decimal API values', () => {
  for (const position of [[0, 0], [-90, -180], [90, 180], [10.762622, 106.660172]]) {
    assert.deepEqual(venuePosition({ latitude: position[0], longitude: position[1] }), position);
    assert.deepEqual(venuePosition({ latitude: String(position[0]), longitude: String(position[1]) }), position);
  }
  assert.deepEqual(VIETNAM_CENTER, [16.0583, 108.2772]);
});

test('missing and invalid coordinates never turn into a marker at zero', () => {
  for (const venue of [{}, { latitude: null, longitude: null }, { latitude: '', longitude: ' ' },
    { latitude: 10 }, { latitude: false, longitude: 0 }, { latitude: [], longitude: 0 },
    { latitude: 90.001, longitude: 0 }, { latitude: 0, longitude: -180.001 },
    { latitude: NaN, longitude: 0 }, { latitude: 0, longitude: Infinity }]) {
    assert.equal(venuePosition(venue), null);
  }
});

test('map selection payload uses numeric coordinates; no selection remains null', () => {
  assert.deepEqual(venueCoordinatePayload({}), { latitude: null, longitude: null });
  assert.deepEqual(venueCoordinatePayload({ latitude: '10.762622', longitude: '106.660172' }), {
    latitude: 10.762622, longitude: 106.660172 });
  for (const venue of [{ latitude: 10 }, { latitude: -91, longitude: 106 }, { latitude: 0, longitude: 181 }]) {
    assert.throws(() => venueCoordinatePayload(venue));
  }
});

test('dashboard markers include active real venues with valid coordinates only', () => {
  const venue = { id: 42, name: 'Real venue', address: 'Address', city: 'City', totalCourts: 3,
    isActive: true, latitude: 10.762622, longitude: 106.660172 };
  assert.deepEqual(venueMapMarkers([venue, { ...venue, id: 43, isActive: false },
    { ...venue, id: 44, latitude: null }, { ...venue, id: 45, longitude: 200 }]), [{
    id: 42, name: 'Real venue', address: 'Address', city: 'City', totalCourts: 3, position: [10.762622, 106.660172]
  }]);
  assert.deepEqual(venueMapMarkers([]), []);
  assert.throws(() => venueMapMarkers(null));
});

test('dashboard venue map uses API data, and both routed venue forms send selected coordinates', () => {
  const source = file => readFileSync(new URL(`../src/${file}`, import.meta.url), 'utf8');
  const dashboard = source('admin/pages/dashboard.jsx');
  assert.match(dashboard, /await getOwnerVenues\(\)/);
  assert.match(dashboard, /await getAssignedVenues\(\)/);
  assert.doesNotMatch(dashboard, /\bgetVenues\(/);
  assert.match(dashboard, /VenueLocationsMap\s+venues=\{activeVenues\}/);
  assert.doesNotMatch(dashboard, /import[^\n]*\bvenues\b[^\n]*mock-data/);
  for (const file of ['admin/pages/venues.jsx', 'admin/pages/venue-detail.jsx']) {
    assert.match(source(file), /type: 'venue-location'/);
    assert.match(source(file), /\.\.\.venueCoordinatePayload\(formData\)/);
  }
});
