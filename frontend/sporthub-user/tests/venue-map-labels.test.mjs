import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { loadComponent, render } from './helpers/render-component.mjs';

test('Vietnamese geographic labels are shared annotations, not venues, and never modify map data', async () => {
  let zoom = 6;
  const layers = new Set();
  const events = new Map();
  const created = [];
  const map = {
    getZoom: () => zoom, hasLayer: layer => layers.has(layer), removeLayer: layer => layers.delete(layer),
    on: (name, callback) => events.set(name, callback), off: name => events.delete(name),
  };
  const { VenueMapLabels } = loadComponent('components/shared/venue-map-labels.jsx', {
    './venue-map-labels.css': {},
    'react-leaflet': { useMap: () => map },
    leaflet: {
      tooltip: options => {
        const layer = { options,
          setLatLng(position) { this.position = position; return this; },
          setContent(content) { this.content = content; return this; },
          addTo() { layers.add(this); return this; },
        };
        created.push(layer);
        return layer;
      },
      DomUtil: { create: (tag, className = '', parent) => {
        const node = document.createElement(tag);
        node.className = className;
        parent?.appendChild(node);
        return node;
      } },
    },
  });
  const view = await render(VenueMapLabels);
  try {
    assert.equal(layers.size, 2);
    assert.match(created[0].content.textContent, /Quần đảo Hoàng Sa/);
    assert.match(created[1].content.textContent, /Quần đảo Trường Sa/);
    for (const layer of created) {
      assert.equal(layer.content.querySelector('small').textContent, 'Việt Nam');
      assert.equal(layer.options.interactive, false);
      assert.equal(layer.options.permanent, true);
    }
    zoom = 15;
    events.get('zoomend')();
    assert.equal(layers.size, 0);
    zoom = 6;
    events.get('zoomend')();
    assert.equal(layers.size, 2);
    zoom = 3;
    events.get('zoomend')();
    assert.equal(layers.size, 0);
  } finally { await view.cleanup(); }
  assert.equal(layers.size, 0);
  assert.equal(events.size, 0);
});

test('all venue maps retain shared OSM tiles and original attribution', () => {
  const source = file => readFileSync(new URL(`../src/${file}`, import.meta.url), 'utf8');
  const shared = source('components/shared/venue-map.jsx');
  assert.match(shared, /<VenueMapLabels \/>/);
  assert.match(shared, /tile\.openstreetmap\.org/);
  assert.match(shared, /OpenStreetMap<\/a> contributors/);
  assert.match(source('user/components/venue-explorer-map.jsx'), /<MapTiles compact \/>/);
  assert.match(shared, /<MapTiles \/>/);
  assert.match(source('components/shared/venue-map-labels.css'), /pointer-events: none/);
});
