import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

test('venue maps use the native Mapbox SDK with attribution and no legacy renderer', () => {
  const source = file => readFileSync(new URL(`../src/${file}`, import.meta.url), 'utf8');
  const map = source('components/shared/mapbox-map.jsx');
  assert.match(map, /new mapboxgl.Map/);
  assert.match(map, /attributionControl: true/);
  assert.doesNotMatch(map, /VenueMapLabels|venue-map-labels/);
  for (const file of ['components/shared/venue-map.jsx', 'user/components/venue-explorer-map.jsx']) {
    assert.match(source(file), /<MapboxMap/);
    assert.doesNotMatch(source(file), /react-leaflet|from 'leaflet'/);
  }
});
