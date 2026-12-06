import test from 'node:test';
import assert from 'node:assert/strict';
import { loadComponent, render, element, icons } from './helpers/render-component.mjs';

const row = (id, extra = {}) => ({ id, author: `Người chơi ${id}`, createdAt: '2026-12-07T02:30:00Z', bookingId: id + 100, courtId: id, venueId: id === 3 ? 2 : 1, courtName: `Sân ${id}`, venueName: `Cơ sở ${id}`, rating: 4, comment: `[DEMO] Bình luận ${id}`, isHidden: false, moderationReason: null, ...extra });
const tag = type => ({ children, ...props }) => element(type, props, children);
const button = (root, name) => [...root.querySelectorAll('button')].find(node => node.textContent.trim() === name);
const dialog = view => view.container.querySelector('[role="dialog"]');
const deferred = () => { let resolve; const promise = new Promise(done => { resolve = done; }); return { promise, resolve }; };
async function setup({ rows = [row(1, { rating: 5 }), row(2), row(3, { rating: 3 })], read, write, readPublic } = {}) {
  const calls = [], writes = [], publicCalls = [];
  const { default: Page } = loadComponent('admin/pages/reviews.jsx', {
    'lucide-react': icons,
    '@/components/ui/button': { Button: ({ children, variant, size, ...props }) => element('button', props, children) },
    '@/components/ui/card': { Card: tag('section'), CardHeader: tag('header'), CardTitle: tag('h3'), CardContent: tag('div') },
    '@/components/ui/table': Object.fromEntries([['Table','table'],['TableHeader','thead'],['TableBody','tbody'],['TableRow','tr'],['TableHead','th'],['TableCell','td']].map(([name,type]) => [name,tag(type)])),
    '@/components/ui/dialog': { Dialog: ({ open, children }) => open ? element('section', { role: 'dialog' }, children) : null, DialogContent: ({ children }) => element('div', null, children), DialogHeader: tag('header'), DialogTitle: tag('h2'), DialogDescription: tag('p'), DialogFooter: tag('footer') },
    '@/components/ui/label': { Label: tag('label') },
    '@/components/ui/input': { Input: ({ onChange, ...props }) => element('input', { ...props, onInput: onChange }) },
    '@/components/ui/textarea': { Textarea: ({ onChange, ...props }) => element('textarea', { ...props, onInput: onChange }) },
    '@/components/ui/select': {
      Select: ({ value, onValueChange, disabled, children }) => element('select', { id: children[0].props.id, value, disabled, onChange: event => onValueChange(event.target.value) }, children[1].props.children),
      SelectTrigger: tag('span'), SelectValue: tag('span'), SelectContent: tag('span'), SelectItem: tag('option'),
    },
    '@/components/shared': { PageHeader: ({ title, description }) => element('header', null, element('h1', null, title), element('p', null, description)), Stars: ({ value }) => element('span', { 'aria-label': `${value} trên 5 sao` }), StatusBadge: ({ tone, children }) => element('span', { 'data-tone': tone }, children) },
    '@/services/reviewService': {
      getCourtReviews: async (courtId, skip, take) => {
        publicCalls.push({ courtId, skip, take });
        if (readPublic) return readPublic(courtId, skip, take);
        const visible = rows.filter(r => r.courtId === courtId && !r.isHidden);
        return { courtId, total: visible.length, averageRating: visible.length ? visible.reduce((sum, r) => sum + r.rating, 0) / visible.length : 0, items: visible.slice(skip, skip + take) };
      },
      getManagedReviewFilters: async () => ({ venues: [{ id: 1, name: 'Cơ sở A' }, { id: 2, name: 'Cơ sở B' }], courts: [{ id: 1, venueId: 1, name: 'Sân bóng đá' }, { id: 2, venueId: 1, name: 'Sân Cầu Lông VIP A' }, { id: 3, venueId: 2, name: 'Sân Chảo Lửa' }] }),
      getManagedReviews: async (skip, take, filters = {}) => {
        calls.push({ skip, take, ...filters });
        if (read) return read(skip, take, filters);
        const filtered = rows.filter(r => (filters.venueId == null || r.venueId === filters.venueId) && (filters.courtId == null || r.courtId === filters.courtId) && (filters.rating == null || r.rating === filters.rating) && (filters.isHidden == null || r.isHidden === filters.isHidden) && (!filters.search || [r.author, r.comment, r.bookingCode, '#' + r.bookingId].some(value => value?.toLowerCase().includes(filters.search.toLowerCase()))));
        return { items: filtered.slice(skip, skip + take), total: filtered.length };
      },
      setReviewVisibility: async (id, isHidden, reason) => { writes.push({ id, isHidden, reason }); if (write) await write(id, isHidden, reason); rows = rows.map(r => r.id === id ? { ...r, isHidden, moderationReason: reason } : r); }, reviewError: error => error.message,
    },
  });
  const view = await render(Page); await view.flush(); return { ...view, calls, writes, publicCalls };
}
async function inputReason(view, reason) { const field = dialog(view).querySelector('textarea'); field.value = reason; await view.event(field, 'input'); }
async function openFirst(view, name = 'Ẩn đánh giá') { await view.event(button(view.container.querySelector('tbody'), name), 'click'); }
async function submit(view) { await view.event(dialog(view).querySelector('form'), 'submit'); await view.flush(); }

test('reviewer names and local submission times appear in a compact five-column table', async () => {
  const v = await setup(); try {
    assert.deepEqual([...v.container.querySelectorAll('th')].map(n => n.textContent), ['Người đánh giá','Cơ sở / Sân','Đánh giá','Trạng thái','Thao tác']);
    assert.match(v.container.querySelector('tbody').textContent, /Người chơi 1/);
    assert.match(v.container.querySelector('time').textContent, /09:30/);
    assert.equal(v.container.querySelectorAll('tbody tr').length, 3); assert.equal(v.container.querySelectorAll('[data-tone="success"]').length, 3);
    assert.ok(v.container.querySelector('[aria-label="5 trên 5 sao"]')); assert.match(v.container.textContent, /3 đánh giá/); assert.doesNotMatch(v.container.querySelector('tbody').textContent, /Đặt sân #101/);
    assert.doesNotMatch(v.container.textContent, /MODERATE_REVIEWS/); assert.equal(v.container.querySelector('textarea'), null); assert.deepEqual(v.calls, [{ skip: 0, take: 20 }]);
    assert.equal(button(v.container, 'Trước').disabled, true); assert.equal(button(v.container, 'Sau').disabled, true);
  } finally { await v.cleanup(); }
});

test('search submits trimmed terms with visibility and clearing restores all reviews', async () => {
  const v = await setup({ rows: [row(1), row(2, { isHidden: true }), row(3, { isHidden: true })] }); try {
    await chooseFilter(v, 'visibility', 'hidden');
    assert.equal(v.container.querySelectorAll('tbody tr').length, 2);
    const field = v.container.querySelector('#review-search'); field.value = '  Người chơi 2  ';
    await v.event(field, 'input');
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, isHidden: true });
    await v.event(v.container.querySelector('form[role="search"]'), 'submit'); await v.flush();
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, isHidden: true, search: 'Người chơi 2' });
    assert.equal(v.container.querySelectorAll('tbody tr').length, 1);
    await v.event(button(v.container, 'Xóa bộ lọc'), 'click'); await v.flush();
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20 }); assert.equal(field.value, '');
    assert.equal(v.container.querySelector('#review-visibility-filter').value, 'all');
    assert.equal(v.container.querySelectorAll('tbody tr').length, 3);
    await chooseFilter(v, 'visibility', 'public');
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, isHidden: false });
    assert.equal(v.container.querySelectorAll('tbody tr').length, 1);
  } finally { await v.cleanup(); }
});

test('moderating the final filtered row returns to the previous page and retains visibility', async () => {
  const v = await setup({ rows: Array.from({ length: 21 }, (_, i) => row(i + 1)) }); try {
    await chooseFilter(v, 'visibility', 'public');
    await v.event(button(v.container, 'Sau'), 'click'); await v.flush();
    await openFirst(v); assert.match(dialog(v).textContent, /Người chơi 21/); assert.match(dialog(v).textContent, /Bình luận 21/);
    await inputReason(v, 'Nội dung cần kiểm tra'); await submit(v);
    assert.equal(v.calls.at(-1).skip, 0); assert.equal(v.calls.at(-1).isHidden, false);
    assert.match(v.container.textContent, /Trang 1/); assert.equal(v.container.querySelectorAll('tbody tr').length, 20);
    assert.doesNotMatch(v.container.querySelector('tbody').textContent, /Người chơi 21/);
  } finally { await v.cleanup(); }
});

test('refresh reloads current filters and selected court statistics', async () => {
  const v = await setup(); try {
    await chooseFilter(v, 'court', '1'); await chooseFilter(v, 'visibility', 'public');
    const previousCalls = v.calls.length, previousPublicCalls = v.publicCalls.length;
    await v.event(button(v.container, 'Làm mới'), 'click'); await v.flush();
    assert.equal(v.calls.length, previousCalls + 1); assert.equal(v.publicCalls.length, previousPublicCalls + 1);
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, courtId: 1, isHidden: false });
  } finally { await v.cleanup(); }
});
test('long comments expand and collapse independently', async () => {
  const v = await setup({ rows: [row(1, { comment: 'Nội dung dài '.repeat(40) }), row(2, { comment: 'Một\nHai\nBa\nBốn' })] }); try {
    await v.event(button(v.container, 'Xem thêm'), 'click'); assert.equal(button(v.container, 'Thu gọn').getAttribute('aria-expanded'), 'true');
    assert.equal(v.container.querySelector('#review-comment-1').classList.contains('line-clamp-3'), false); assert.equal(v.container.querySelector('#review-comment-2').classList.contains('line-clamp-3'), true);
    await v.event(button(v.container, 'Thu gọn'), 'click'); assert.equal(v.container.querySelector('#review-comment-1').classList.contains('line-clamp-3'), true);
  } finally { await v.cleanup(); }
});
test('old reason is reference only, new reason starts empty and is required for restoring', async () => {
  const v = await setup({ rows: [row(1, { isHidden: true, moderationReason: 'Lý do cũ' })] }); try {
    await openFirst(v, 'Hiện lại'); assert.match(dialog(v).textContent, /Lý do trước đó.*Lý do cũ/); assert.equal(dialog(v).querySelector('textarea').value, '');
    assert.equal(button(dialog(v), 'Hiện lại').disabled, true); await inputReason(v, '   '); await submit(v); assert.equal(v.writes.length, 0);
    await inputReason(v, '  Đã kiểm tra nội dung  '); await submit(v); assert.deepEqual(v.writes, [{ id: 1, isHidden: false, reason: 'Đã kiểm tra nội dung' }]);
    assert.equal(dialog(v), null); assert.match(v.container.textContent, /Công khai/); assert.equal(v.calls.length, 2);
  } finally { await v.cleanup(); }
});
test('cancel never writes and reopening clears unsaved reason', async () => {
  const v = await setup(); try { await openFirst(v); await inputReason(v, 'Nháp'); await v.event(button(dialog(v), 'Hủy'), 'click'); assert.equal(v.writes.length, 0); await openFirst(v); assert.equal(dialog(v).querySelector('textarea').value, ''); } finally { await v.cleanup(); }
});
test('saving reloads the current server page without resetting pagination', async () => {
  const v = await setup({ rows: Array.from({ length: 21 }, (_, i) => row(i + 1)) }); try {
    await v.event(button(v.container, 'Sau'), 'click'); await v.flush(); assert.deepEqual(v.calls.at(-1), { skip: 20, take: 20 });
    await openFirst(v); await inputReason(v, 'Nội dung cần kiểm tra'); await submit(v); assert.deepEqual(v.writes, [{ id: 21, isHidden: true, reason: 'Nội dung cần kiểm tra' }]);
    assert.deepEqual(v.calls.at(-1), { skip: 20, take: 20 }); assert.match(v.container.textContent, /Trang 2/); assert.match(v.container.querySelector('tbody').textContent, /Đã ẩn/);
  } finally { await v.cleanup(); }
});
test('duplicate submits make one mutation and lock controls while saving', async () => {
  const wait = deferred(); const v = await setup({ write: () => wait.promise }); try {
    await openFirst(v); await inputReason(v, 'Kiểm tra'); await submit(v); await submit(v); assert.equal(v.writes.length, 1); assert.equal(button(dialog(v), 'Hủy').disabled, true);
    wait.resolve(); await v.flush(); assert.equal(dialog(v), null);
  } finally { wait.resolve(); await v.cleanup(); }
});
test('mutation failure keeps dialog and reason, with no fake success', async () => {
  const v = await setup({ write: async () => { throw new Error('Không đủ quyền'); } }); try {
    await openFirst(v); await inputReason(v, 'Lý do mới'); await submit(v); assert.match(dialog(v).querySelector('[role="alert"]').textContent, /Không đủ quyền/);
    assert.equal(dialog(v).querySelector('textarea').value, 'Lý do mới'); assert.equal(v.calls.length, 1); assert.match(v.container.querySelector('tbody').textContent, /Công khai/);
  } finally { await v.cleanup(); }
});
test('successful save with failed reload reports the separate reload failure', async () => {
  let reads = 0; const v = await setup({ read: async () => { if (++reads > 1) throw new Error('Mất kết nối'); return { items: [row(1)], total: 1 }; } }); try {
    await openFirst(v); await inputReason(v, 'Kiểm tra'); await submit(v); assert.equal(dialog(v), null); assert.match(v.container.querySelector('[role="alert"]').textContent, /Đã lưu thay đổi nhưng chưa tải lại/); assert.equal(v.writes.length, 1);
  } finally { await v.cleanup(); }
});
test('empty and forbidden results have no moderation actions', async () => {
  const empty = await setup({ rows: [] }); try { assert.match(empty.container.textContent, /Không có đánh giá phù hợp/); assert.equal(button(empty.container, 'Ẩn đánh giá'), undefined); } finally { await empty.cleanup(); }
  const v = await setup({ read: async () => { throw new Error('Không có quyền truy cập'); } }); try { assert.match(v.container.querySelector('[role="alert"]').textContent, /Không có quyền/); assert.equal(button(v.container, 'Ẩn đánh giá'), undefined); } finally { await v.cleanup(); }
});

async function chooseFilter(view, id, value) { const select = view.container.querySelector('#review-' + id + '-filter'); select.value = value; await view.event(select, 'change'); await view.flush(); }
test('facility dropdown limits courts and clears the previous court on venue change', async () => {
  const v = await setup(); try {
    assert.deepEqual(['venue','court','rating'].map(id => v.container.querySelector('#review-' + id + '-filter').value), ['all','all','all']);
    await chooseFilter(v, 'venue', '1');
    assert.deepEqual([...v.container.querySelector('#review-court-filter').options].map(o => o.value), ['all','1','2']);
    await chooseFilter(v, 'court', '2'); assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, venueId: 1, courtId: 2 });
    await chooseFilter(v, 'venue', '2');
    assert.equal(v.container.querySelector('#review-court-filter').value, 'all');
    assert.deepEqual([...v.container.querySelector('#review-court-filter').options].map(o => o.value), ['all','3']);
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, venueId: 2 });
  } finally { await v.cleanup(); }
});
test('VIP A plus 4 stars has one result, plus 5 stars has the requested empty state', async () => {
  const v = await setup(); try {
    await chooseFilter(v, 'venue', '1'); await chooseFilter(v, 'court', '2'); await chooseFilter(v, 'rating', '4');
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, venueId: 1, courtId: 2, rating: 4 });
    assert.equal(v.container.querySelectorAll('tbody tr').length, 1); assert.ok(v.container.querySelector('#review-comment-2'));
    await chooseFilter(v, 'rating', '5'); assert.match(v.container.querySelector('tbody').textContent, /Không có đánh giá phù hợp/);
    assert.match(v.container.textContent, /0 đánh giá/); assert.equal(button(v.container, 'Sau').disabled, true);
  } finally { await v.cleanup(); }
});
test('each filter resets server pagination directly to page one and retains the other filters', async () => {
  const v = await setup({ rows: Array.from({ length: 41 }, (_, i) => row(i + 1, { venueId: 1, courtId: 2, rating: i % 2 ? 3 : 4 })) }); try {
    for (const [field,value] of [['venue','1'],['court','2'],['rating','3']]) {
      await v.event(button(v.container, 'Sau'), 'click'); await v.flush(); assert.match(v.container.textContent, /Trang 2/);
      const before = v.calls.length; await chooseFilter(v, field, value);
      assert.equal(v.calls.length, before + 1); assert.equal(v.calls.at(-1).skip, 0); assert.match(v.container.textContent, /Trang 1/);
    }
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, venueId: 1, courtId: 2, rating: 3 });
    assert.match(v.container.textContent, /20 đánh giá/);
  } finally { await v.cleanup(); }
});
test('3 stars includes public and hidden reviews; saving keeps all active filters', async () => {
  const v = await setup({ rows: [row(1, { rating: 3 }), row(2, { rating: 3, isHidden: true })] }); try {
    await chooseFilter(v, 'rating', '3'); assert.equal(v.container.querySelectorAll('tbody tr').length, 2);
    assert.match(v.container.querySelector('tbody').textContent, /Đã ẩn/); assert.match(v.container.querySelector('tbody').textContent, /Công khai/);
    await chooseFilter(v, 'venue', '1'); await chooseFilter(v, 'court', '1');
    await openFirst(v); await inputReason(v, 'Kiểm tra bộ lọc'); await submit(v);
    assert.deepEqual(v.calls.at(-1), { skip: 0, take: 20, venueId: 1, courtId: 1, rating: 3 });
    assert.match(v.container.querySelector('tbody').textContent, /Đã ẩn/);
  } finally { await v.cleanup(); }
});

const publicSummary = view => view.container.querySelector('[aria-label="Thống kê đánh giá công khai của sân"]');
test('public totals and average are read from the public endpoint, independently of rating and pagination', async () => {
  const v = await setup({ rows: Array.from({ length: 21 }, (_, i) => row(i + 1, { courtId: 2, rating: 4 })),
    readPublic: async courtId => ({ courtId, total: 127, averageRating: 4.25, items: [{ rating: 1 }] }) }); try {
    assert.equal(publicSummary(v), null); assert.equal(v.publicCalls.length, 0);
    await chooseFilter(v, 'court', '2'); assert.match(publicSummary(v).textContent, /4,25\/5/); assert.match(publicSummary(v).textContent, /127 đánh giá công khai/);
    assert.deepEqual(v.publicCalls, [{ courtId: 2, skip: 0, take: 1 }]);
    await v.event(button(v.container, 'Sau'), 'click'); await v.flush(); assert.match(v.container.textContent, /Trang 2/);
    assert.match(publicSummary(v).textContent, /127 đánh giá/); assert.equal(v.publicCalls.length, 1);
    await chooseFilter(v, 'rating', '5'); assert.match(v.container.querySelector('tbody').textContent, /Không có đánh giá phù hợp/);
    assert.match(publicSummary(v).textContent, /4,25\/5/); assert.equal(v.publicCalls.length, 1);
    await chooseFilter(v, 'court', 'all'); assert.equal(publicSummary(v), null);
  } finally { await v.cleanup(); }
});
test('restoring and hiding reload public statistics and show no score when all reviews are hidden', async () => {
  const v = await setup({ rows: [row(3, { rating: 3, isHidden: true })] }); try {
    await chooseFilter(v, 'court', '3'); assert.match(publicSummary(v).textContent, /Chưa có điểm đánh giá/);
    await openFirst(v, 'Hiện lại'); await inputReason(v, 'Đã kiểm tra'); await submit(v);
    assert.match(publicSummary(v).textContent, /3\/5/); assert.match(publicSummary(v).textContent, /1 đánh giá công khai/);
    assert.equal(v.publicCalls.length, 2);
    await openFirst(v); await inputReason(v, 'Cần kiểm tra lại'); await submit(v);
    assert.match(publicSummary(v).textContent, /Chưa có điểm đánh giá/); assert.doesNotMatch(publicSummary(v).textContent, /0\/5/); assert.equal(v.publicCalls.length, 3);
  } finally { await v.cleanup(); }
});
test('switching courts discards a late public response; changing venue removes the previous summary', async () => {
  const wait = deferred(); const v = await setup({ readPublic: async courtId => courtId === 1 ? wait.promise : { courtId, total: 2, averageRating: 4.5, items: [] } }); try {
    await chooseFilter(v, 'court', '1'); assert.match(publicSummary(v).textContent, /Đang tải điểm đánh giá/);
    await chooseFilter(v, 'court', '2'); assert.match(publicSummary(v).textContent, /4,5\/5/);
    wait.resolve({ courtId: 1, total: 99, averageRating: 1, items: [] }); await v.flush();
    assert.match(publicSummary(v).textContent, /4,5\/5/); assert.doesNotMatch(publicSummary(v).textContent, /99 đánh giá/);
    await chooseFilter(v, 'venue', '2'); assert.equal(publicSummary(v), null);
  } finally { wait.resolve({ total: 0 }); await v.cleanup(); }
});
test('failed public statistics show an error, never a false no-score message', async () => {
  const v = await setup({ readPublic: async () => { throw new Error('Mất kết nối'); } }); try {
    await chooseFilter(v, 'court', '1'); assert.match(publicSummary(v).querySelector('[role="alert"]').textContent, /Chưa tải được thống kê công khai/);
    assert.doesNotMatch(publicSummary(v).textContent, /Chưa có điểm đánh giá/);
  } finally { await v.cleanup(); }
});
test('public statistics still refresh after saved moderation even when reloading the managed list fails', async () => {
  let reads = 0; const v = await setup({ rows: [row(1)], read: async () => { if (++reads > 2) throw new Error('Không tải được danh sách'); return { items: [row(1)], total: 1 }; } }); try {
    await chooseFilter(v, 'court', '1'); assert.match(publicSummary(v).textContent, /1 đánh giá/);
    await openFirst(v); await inputReason(v, 'Kiểm tra'); await submit(v);
    assert.equal(v.publicCalls.length, 2); assert.match(publicSummary(v).textContent, /Chưa có điểm đánh giá/);
    assert.match(v.container.querySelector('[role="alert"]').textContent, /Đã lưu thay đổi nhưng chưa tải lại/);
  } finally { await v.cleanup(); }
});

test('header separates filtered result count from the full public score for the selected court', async () => {
  const rows = [row(1, { courtId: 2, rating: 4 }), row(2, { courtId: 2, rating: 5 }), row(3, { courtId: 2, rating: 5 }), row(4, { courtId: 2, rating: 3 }), row(5, { courtId: 2, rating: 2 })];
  const v = await setup({ rows }); try {
    assert.equal(publicSummary(v), null);
    await chooseFilter(v, 'court', '2');
    const header = publicSummary(v).closest('header');
    assert.match(header.textContent, /Danh sách đánh giá5 kết quả/);
    assert.match(publicSummary(v).textContent, /★3,8\/5· 5 đánh giá công khai/);
    assert.equal(publicSummary(v).querySelector('strong').textContent, '3,8/5');
    await chooseFilter(v, 'rating', '4');
    assert.match(header.textContent, /1 kết quả/); assert.match(publicSummary(v).textContent, /3,8\/5· 5 đánh giá công khai/);
    assert.equal(v.container.querySelectorAll('tbody tr').length, 1);
    assert.equal(v.publicCalls.length, 1);
    assert.equal(v.container.querySelector('[aria-label="Bộ lọc đánh giá"]').nextElementSibling.tagName, 'TABLE');
  } finally { await v.cleanup(); }
});
