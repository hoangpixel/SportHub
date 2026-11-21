import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import { publicVenueAreas, filterPublicVenueArea, publicVenueMapData, searchPublicVenues, groupVenueMarkers } from '../src/services/public-venue-map.mjs';

const venue = { id: 1, name: 'Cơ sở thật', address: '12 Nguyễn Huệ', city: 'Hồ Chí Minh',
  district: 'Quận 1', isActive: true, totalCourts: 3, latitude: 10.77, longitude: 106.70 };
const venues = [venue, { ...venue, id: 2, latitude: 10.78 },
  { ...venue, id: 3, city: 'Hà Nội', latitude: 21.03, longitude: 105.85 },
  { ...venue, id: 4, isActive: false }, { ...venue, id: 5, latitude: null },
  { ...venue, id: 6, longitude: 181 }];

test('public venue API uses real endpoint and propagates malformed data and API errors', async () => {
  const source = readFileSync(new URL('../src/services/venueService.js', import.meta.url), 'utf8')
    .replace(/^import .*;$/gm, '').replace(/^export /gm, '');
  let response = venues;
  let failure;
  const calls = [];
  const context = vm.createContext({ Intl, axiosClient: { get: async (...args) => {
    calls.push(args);
    if (failure) throw failure;
    return { data: response };
  } } });
  vm.runInContext(source + '\n;globalThis.getPublicVenues = getVenues;', context);
  assert.equal(await context.getPublicVenues(), venues);
  assert.equal(calls[0][0], '/venues');
  response = { items: venues };
  await assert.rejects(context.getPublicVenues(), /Dữ liệu cơ sở không hợp lệ/);
  failure = new Error('API unavailable');
  await assert.rejects(context.getPublicVenues(), error => error === failure);
});

test('area cards retain real counts, excluding inactive venues and separating same districts across cities', () => {
  const areas = publicVenueAreas(venues);
  assert.equal(areas.length, 2);
  assert.equal(areas[0].count, 4);
  assert.equal(areas[1].count, 1);
  assert.notEqual(areas[0].key, areas[1].key);
});

test('area selection filters by city and district without confusing same-name districts', () => {
  assert.deepEqual(filterPublicVenueArea(venues, { city: 'ha noi', district: 'quan 1' }).map(item => item.id), [3]);
  assert.equal(filterPublicVenueArea(venues, { city: 'all', district: 'all' }).length, 5);
  assert.equal(filterPublicVenueArea(venues, { district: 'Quận 9' }).length, 0);
});

test('one marker per active venue uses real coordinates, popup fields and venue-detail navigation', () => {
  const data = publicVenueMapData(venues, { city: 'Hồ Chí Minh', district: 'Quận 1' });
  assert.equal(data.markers.length, 2);
  assert.equal(data.missingCoordinates, 2);
  assert.deepEqual(data.markers[0], { id: 1, name: venue.name, address: venue.address, city: venue.city,
    totalCourts: 3, position: [10.77, 106.70], detailPath: '/venues/1' });
  assert.deepEqual(data.markers[1].position, [10.78, 106.70]);
});

test('no-coordinate, invalid-coordinate and empty areas never fabricate markers', () => {
  for (const items of [[], [{ ...venue, latitude: null }], [{ ...venue, longitude: 181 }], [{ ...venue, isActive: false }]]) {
    const data = publicVenueMapData(items);
    assert.deepEqual(data.markers, []);
  }
});

test('all areas retains every valid active venue beyond list pagination without name/district/mock allowlists', () => {
  const all = Array.from({ length: 125 }, (_, index) => ({ ...venue, id: index + 1,
    name: `API venue ${index + 1}`, city: `City ${index}`, district: '', ward: '' }));
  const data = publicVenueMapData(all, { city: 'all', district: 'all', ward: 'all' });
  assert.equal(data.markers.length, 125);
  assert.equal(data.missingCoordinates, 0);
  assert.deepEqual(data.markers.map(marker => marker.id), all.map(item => item.id));
  const page = readFileSync(new URL('../src/user/pages/venues.jsx', import.meta.url), 'utf8');
  assert.match(page, /<VenueAreaMap venues=\{venuesList\}/);
  assert.doesNotMatch(page, /mapVenues=\{filteredVenues\}/);
  const component = readFileSync(new URL('../src/user/components/venue-area-map.jsx', import.meta.url), 'utf8');
  assert.match(component, /publicVenueMapData\(venues, selected\)/);
  assert.doesNotMatch(component, /\.slice\(|mock-data|mapVenues/);
});

test('public API collection does not truncate at a court/list page boundary', async () => {
  const all = Array.from({ length: 125 }, (_, index) => ({ ...venue, id: index + 1 }));
  const source = readFileSync(new URL('../src/services/venueService.js', import.meta.url), 'utf8')
    .replace(/^import .*;$/gm, '').replace(/^export /gm, '');
  const calls = [];
  const context = vm.createContext({ Intl, axiosClient: { get: async (url, options) => {
    calls.push({ url, options });
    return { data: all };
  } } });
  vm.runInContext(source + '\n;globalThis.getPublicVenues = getVenues;', context);
  const result = await context.getPublicVenues();
  assert.equal(calls.length, 1);
  assert.equal(calls[0].url, '/venues');
  assert.equal(Object.keys(calls[0].options.params).length, 0);
  assert.equal(result.length, 125);
  assert.equal(publicVenueMapData(result).markers.length, 125);
});

test('ward selection is independent and all areas clears city, district and ward restrictions', () => {
  const all = [{ ...venue, ward: 'Phường A' }, { ...venue, id: 2, ward: 'Phường B' }];
  assert.deepEqual(publicVenueMapData(all, { ward: 'phuong a' }).markers.map(marker => marker.id), [1]);
  assert.equal(publicVenueMapData(all, { city: 'all', district: 'all', ward: 'all' }).markers.length, 2);
});

test('only missing/out-of-range coordinates exclude active venues, including zero and numeric API strings', () => {
  const all = [{ ...venue, latitude: 0, longitude: 0 }, { ...venue, id: 2, latitude: '10.8462918', longitude: '106.7506357' },
    { ...venue, id: 3, latitude: null }, { ...venue, id: 4, longitude: null },
    { ...venue, id: 5, latitude: 90.1 }, { ...venue, id: 6, longitude: -180.1 }];
  const data = publicVenueMapData(all);
  assert.equal(data.markers.length, 2);
  assert.equal(data.missingCoordinates, 4);
  assert.equal(data.venues.length, data.markers.length + data.missingCoordinates);
});

test('map-first UI retains search, compact area panel, popups, navigation and accessible controls', () => {
  const source = file => readFileSync(new URL(`../src/${file}`, import.meta.url), 'utf8');
  const component = source('user/components/venue-area-map.jsx');
  assert.match(component, /<VenueExplorerMap/);
  assert.match(component, /role="search"/);
  assert.match(component, /aria-label="Tìm cơ sở theo tên, địa chỉ hoặc quận"/);
  assert.match(component, /aria-expanded=\{panel === 'areas'\}/);
  assert.match(component, /Tất cả khu vực/);
  assert.match(component, /searchPublicVenues\(areaData.venues, query\)/);
  assert.match(component, /setFocused\(\{ id: venue.id/);
  assert.match(component, /role="status"/);
  assert.match(component, /role="alert"/);
  assert.doesNotMatch(component, /mock-data/);
  const explorer = source('user/components/venue-explorer-map.jsx');
  assert.match(explorer, /<MapContainer center=\{VIETNAM_CENTER\} zoom=\{6\} zoomControl=\{false\}/);
  assert.match(explorer, /<VenuePlaceCard key=\{item.id\}/);
  assert.match(explorer, /to=\{`\/venues\/\$\{venue.id\}`\}/);
  assert.match(explorer, /Xem chi tiết/);
  assert.match(explorer, /Đang hoạt động/);
  assert.match(explorer, /venue.totalCourts/);
  assert.match(explorer, /onError=\{\(\) => setImageFailed\(true\)\}/);
  assert.match(explorer, /markers.length === 1\) map.setView/);
  assert.match(explorer, /map.fitBounds\(markers.map/);
  assert.match(explorer, /map.flyTo\(marker.position/);
  assert.match(explorer, /marker.current\?\.openPopup\(\)/);
  assert.match(explorer, /aria-label="Phóng to"/);
  assert.match(explorer, /aria-label="Thu nhỏ"/);
  assert.match(explorer, /prefers-reduced-motion/);
  const map = source('components/shared/venue-map.jsx');
  assert.match(map, /tile.openstreetmap.org/);
  assert.match(map, /OpenStreetMap<\/a> contributors/);
  for (const file of ['user/pages/home.jsx', 'user/pages/venues.jsx', 'user/components/venue-catalog.jsx']) {
    assert.match(source(file), /<VenueAreaMap/);
    assert.match(source(file), /getVenues/);
  }
  const css = source('user/components/venue-explorer-map.css');
  assert.match(css, /height: 400px/);
  assert.match(css, /height: 480px/);
  assert.match(css, /background: #059669/);
});

test('map search matches accent-insensitive venue name, address, district and city without fake results', () => {
  assert.deepEqual(searchPublicVenues(venues, 'co so that'), venues);
  assert.deepEqual(searchPublicVenues(venues, 'nguyen hue'), venues);
  assert.deepEqual(searchPublicVenues(venues, 'quan 1'), venues);
  assert.deepEqual(searchPublicVenues(venues, 'ha noi').map(item => item.id), [3]);
  assert.deepEqual(searchPublicVenues(venues, 'not-a-real-venue'), []);
  const data = publicVenueMapData(searchPublicVenues(venues, 'ha noi'));
  assert.equal(data.markers.length, 1);
  assert.equal(data.markers[0].detailPath, '/venues/3');
});

test('clustering preserves all marker members, separates distant venues and never changes real coordinates', () => {
  const markers = publicVenueMapData(venues).markers;
  const before = structuredClone(markers);
  const groups = groupVenueMarkers(markers, position => ({ x: position[1] * 100, y: position[0] * 100 }), 42);
  assert.equal(groups.length, 2);
  assert.deepEqual(groups.flatMap(group => group.members.map(item => item.id)).sort(), markers.map(item => item.id).sort());
  assert.deepEqual(markers, before);
  const colocated = Array.from({ length: 125 }, (_, index) => ({ ...markers[0], id: index + 1 }));
  const cluster = groupVenueMarkers(colocated, () => ({ x: 10, y: 20 }), 0);
  assert.equal(cluster.length, 1);
  assert.equal(cluster[0].members.length, 125);
  assert.deepEqual(cluster[0].position, markers[0].position);
});

test('cluster keys change when membership changes so Leaflet titles and keyboard labels remain accurate', () => {
  const markers = publicVenueMapData(venues).markers.slice(0, 2);
  const nearby = groupVenueMarkers(markers, () => ({ x: 0, y: 0 }));
  const apart = groupVenueMarkers(markers, position => ({ x: position[0] * 10000, y: 0 }));
  assert.notEqual(nearby[0].key, apart[0].key);
  assert.equal(apart.length, 2);
});
