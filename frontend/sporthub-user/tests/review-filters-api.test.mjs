import test from 'node:test';
import assert from 'node:assert/strict';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';

test('review API serializes combined filters, keeps unfiltered requests compatible and reads options from the moderation endpoint', async () => {
  const server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom' });
  try {
    const service = await server.ssrLoadModule('/src/services/reviewService.js');
    const { default: client } = await server.ssrLoadModule('/src/config/axiosClient.js');
    const calls = []; globalThis.localStorage = { getItem: () => null };
    client.defaults.adapter = async config => { calls.push(config); return { config, status: 200, statusText: 'OK', headers: {}, data: { items: [], total: 0 } }; };
    await service.getManagedReviews(20, 20, { venueId: 1, courtId: 2, rating: 4 });
    assert.equal(calls[0].url, '/admin/reviews'); assert.deepEqual(calls[0].params, { skip: 20, take: 20, venueId: 1, courtId: 2, rating: 4 });
    await service.getManagedReviews(); assert.deepEqual(calls[1].params, { skip: 0, take: 20 });
    await service.getManagedReviewFilters(); assert.equal(calls[2].url, '/admin/reviews/filters');
    await service.getManagedReviews(0, 20, { search: '  Minh An  ', isHidden: false, rating: 4 });
    assert.deepEqual(calls[3].params, { skip: 0, take: 20, rating: 4, search: 'Minh An', isHidden: false });
    await service.getManagedReviews(0, 20, { search: '  ', isHidden: true });
    assert.deepEqual(calls[4].params, { skip: 0, take: 20, isHidden: true });
  } finally { await server.close(); delete globalThis.localStorage; }
});
