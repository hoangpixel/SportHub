import test from 'node:test';
import assert from 'node:assert/strict';
import { act } from 'react';
import { loadComponent, render, element } from './helpers/render-component.mjs';

test('native map mounts, fits longitude/latitude, reports drag coordinates and disposes resources', async () => {
  const maps = [], markers = [];
  let disconnected = false;
  const previousObserver = globalThis.ResizeObserver;
  globalThis.ResizeObserver = class { observe() {} disconnect() { disconnected = true; } };
  class MapMock {
    constructor(options) { this.options = options; this.events = new Map(); maps.push(this); }
    addControl() {}
    on(name, fn) { this.events.set(name, fn); }
    jumpTo(options) { this.view = options; }
    resize() {}
    remove() { this.removed = true; }
  }
  class Popup {
    setDOMContent() { return this; }
    remove() {}
  }
  class Marker {
    constructor(options) { this.options = options; markers.push(this); }
    setLngLat(position) { this.position = position; return this; }
    addTo() { return this; }
    on(name, fn) { this.drag = fn; }
    getLngLat() { return { wrap: () => ({ lat: 11, lng: 107 }) }; }
    remove() { this.removed = true; }
  }
  const { MapboxMap, MapboxMarker, fitMap } = loadComponent('components/shared/mapbox-map.jsx', {
    './mapbox-map.css': {},
    'mapbox-gl': { Map: MapMock, Marker, Popup, NavigationControl: class {} },
    'mapbox-gl/dist/mapbox-gl.css': {}, '@/services/mapbox.mjs': { MAPBOX_TOKEN: 'test', MAPBOX_STYLE: 'mapbox/streets-v12' },
    '@/services/venue-map.mjs': { VIETNAM_CENTER: [16, 108] },
  });
  let moved;
  const App = () => element(MapboxMap, null, element(MapboxMarker, {
    position: [10, 106], label: 'Venue', draggable: true, onMove: value => { moved = value; },
  }));
  const view = await render(App);
  try {
    assert.deepEqual(maps[0].options.center, [108, 16]);
    await act(async () => maps[0].events.get('load')());
    assert.deepEqual(markers[0].position, [106, 10]);
    markers[0].drag();
    assert.deepEqual(moved, { latitude: 11, longitude: 107 });
    fitMap(maps[0], [{ position: [12, 109] }]);
    assert.deepEqual(maps[0].view, { center: [109, 12], zoom: 15 });
  } finally {
    await view.cleanup();
    globalThis.ResizeObserver = previousObserver;
  }
  assert.equal(maps[0].removed, true);
  assert.equal(markers[0].removed, true);
  assert.equal(disconnected, true);
});
