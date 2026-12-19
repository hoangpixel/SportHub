import assert from 'node:assert/strict';
import test from 'node:test';
import { useState } from 'react';
import { element, loadComponent, render } from './helpers/render-component.mjs';

const { PublicListPagination, usePublicListPage } = loadComponent(
  'components/shared/public-list-pagination.jsx',
  {
    '@/components/ui/button': {
      Button: ({ children, ...props }) => element('button', props, children),
    },
  },
);

function Fixture({ count }) {
  const [size, setSize] = useState(count);
  const { items, ...pagination } = usePublicListPage(Array.from({ length: size }, (_, index) => index + 1));

  return element(
    'section',
    null,
    element('button', { onClick: () => setSize(1) }, 'Thu gọn'),
    element('button', { onClick: () => setSize(count) }, 'Khôi phục'),
    element('ol', null, items.map((id) => element('li', { key: id }, id))),
    element(PublicListPagination, { label: 'Phân trang kiểm thử', ...pagination }),
  );
}

function controls(ui) {
  const count = () => ui.container.querySelector('nav span').textContent.trim();
  const items = () => [...ui.container.querySelectorAll('li')].map((item) => Number(item.textContent));
  const [shrink, restore, previous, next] = ui.container.querySelectorAll('button');
  return { count, items, shrink, restore, previous, next };
}

test('pagination keeps order and covers empty, exact-size and partial final pages', async () => {
  for (const size of [0, 1, 12, 13, 61]) {
    const ui = await render(Fixture, { count: size });
    try {
      const { count, items, previous, next } = controls(ui);
      const totalPages = Math.max(1, Math.ceil(size / 12));
      const visible = [];
      assert.equal(previous.disabled, true);
      for (let page = 1; page <= totalPages; page++) {
        assert.equal(count(), `Trang ${page} / ${totalPages}`);
        assert.equal(items().length, Math.min(12, Math.max(0, size - (page - 1) * 12)));
        visible.push(...items());
        assert.equal(next.disabled, page === totalPages);
        if (!next.disabled) await ui.event(next, 'click');
      }
      assert.deepEqual(visible, Array.from({ length: size }, (_, index) => index + 1));
      if (totalPages > 1) {
        await ui.event(previous, 'click');
        assert.equal(count(), `Trang ${totalPages - 1} / ${totalPages}`);
      }
    } finally {
      await ui.cleanup();
    }
  }
});

test('shrinking the list clamps the stored page before the result count grows again', async () => {
  const ui = await render(Fixture, { count: 61 });
  try {
    const { count, items, shrink, restore, next } = controls(ui);
    await ui.event(next, 'click');
    await ui.event(next, 'click');
    await ui.event(shrink, 'click');
    assert.equal(count(), 'Trang 1 / 1');
    assert.deepEqual(items(), [1]);
    await ui.event(restore, 'click');
    assert.equal(count(), 'Trang 1 / 6');
  } finally {
    await ui.cleanup();
  }
});
