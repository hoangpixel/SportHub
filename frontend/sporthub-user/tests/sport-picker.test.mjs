import test from 'node:test';
import assert from 'node:assert/strict';
import { createServer } from 'vite';

test('sport search handles Vietnamese accents, đ, casing and all public API results', async () => {
  const server = await createServer({ server: { middlewareMode: true, hmr: false }, appType: 'custom' });
  try {
    const { sportSearchText } = await server.ssrLoadModule('/src/components/shared/sport-picker.jsx');
    assert.equal(sportSearchText('  BÓNG ĐÁ  '), 'bong da');
    assert.equal(sportSearchText('Cầu lông'), 'cau long');
    const allSports = Array.from({ length: 60 }, (_, id) => ({ id, name: id === 59 ? 'Bóng đá' : `Môn ${id}` }));
    assert.deepEqual(allSports.filter(s => sportSearchText(s.name).includes(sportSearchText('bong da'))).map(s => s.id), [59]);
    assert.equal(sportSearchText(null), '');
  } finally { await server.close(); }
});
