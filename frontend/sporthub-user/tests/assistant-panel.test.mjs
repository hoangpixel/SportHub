import assert from 'node:assert/strict';
import test from 'node:test';
import { act } from 'react';
import { element, icons, loadComponent, render } from './helpers/render-component.mjs';

const deferred = () => {
  let resolve;
  let reject;
  const promise = new Promise((success, failure) => { resolve = success; reject = failure; });
  return { resolve, reject, promise };
};

function panelModule(overrides = {}) {
  return loadComponent('user/components/assistant-panel.jsx', {
    'react-router-dom': {
      Link: ({ to, state, ...props }) => element('a', {
        ...props,
        href: typeof to === 'string' ? to : to.pathname + (to.search ?? '') + (to.hash ?? ''),
        'data-prefill': state?.assistantQuestion,
      }),
    },
    'lucide-react': icons,
    '@/components/ui/button': { Button: ({ variant, size, ...props }) => element('button', props) },
    '@/components/ui/input': { Input: ({ onChange, ...props }) => element('input', { ...props, onInput: onChange }) },
    '@/services/venueService': { formatVND: String },
    '@/services/assistantService': {
      assistantStatus: async () => true,
      askAssistantFaq: async () => { throw new Error('Unexpected FAQ'); },
      searchWithAssistant: async () => { throw new Error('Unexpected search'); },
      assistantError: (error) => error.response.data.message,
      ...overrides,
    },
    './assistant-panel.css': {},
  });
}

const panel = (overrides) => panelModule(overrides).AssistantPanel;

async function setInput(view, input, value) {
  const nativeSetter = Object.getOwnPropertyDescriptor(view.window.HTMLInputElement.prototype, 'value').set;
  nativeSetter.call(input, value);
  await view.event(input, 'input');
}

function assertSingleSearch(view) {
  assert.equal(view.container.querySelectorAll('form').length, 1);
  assert.equal(view.container.querySelectorAll('input, select').length, 1);
  assert.doesNotMatch(view.container.textContent, /Bộ lọc trợ lý hiểu được|Áp dụng bộ lọc/);
}

test('FAQ renders pending state, approved source and the existing support action', async () => {
  const requests = [];
  const first = deferred();
  let opened = 0;
  let source;
  const view = await render(panel({ askAssistantFaq: (value) => {
    requests.push(value);
    return requests.length === 1 ? first.promise : Promise.resolve({ answer: 'Kiểm tra đơn', action: 'support' });
  } }), {
    scope: 'faq',
    initialQuestion: 'Trời mưa thì sao?',
    onSource: (id) => { source = id; },
    onSupport: () => { opened++; },
  });
  try {
    const form = view.container.querySelector('form');
    await view.event(form, 'submit');
    assert.match(view.container.querySelector('[role=status]').textContent, /đang trả lời/);
    await act(async () => first.resolve({
      answer: 'Hãy liên hệ cơ sở.',
      sources: [{ id: 'troi-mua', path: '/#faq-troi-mua', title: 'Trời mưa' }],
    }));
    assert.ok(view.container.querySelector('[data-assistant-caret]'));
    const reveal = [...view.container.querySelectorAll('button')].find((button) => button.textContent === 'Hiện ngay');
    await view.event(reveal, 'click');
    assert.equal(view.container.querySelector('[data-assistant-caret]'), null);
    assert.equal(view.container.querySelector('[role=status]').textContent, 'Hãy liên hệ cơ sở.');
    const link = view.container.querySelector('a');
    assert.equal(link.getAttribute('href'), '/#faq-troi-mua');
    link.addEventListener('click', (event) => event.preventDefault());
    await view.event(link, 'click');
    assert.equal(source, 'troi-mua');

    await setInput(view, form.querySelector('input'), 'Kiểm tra đơn của mình');
    await view.event(form, 'submit');
    await view.event([...view.container.querySelectorAll('button')].find((button) => button.textContent === 'Liên hệ hỗ trợ'), 'click');
    assert.equal(opened, 1);
    assert.deepEqual(requests, ['Trời mưa thì sao?', 'Kiểm tra đơn của mình']);
  } finally {
    await view.cleanup();
  }
});

test('FAQ sends the question to Open Play as navigation state', async () => {
  const question = 'Nhóm mình thiếu người thì chơi ở đâu?';
  const view = await render(panel({ askAssistantFaq: async () => ({ answer: 'Tìm kèo.', action: 'openPlay' }) }),
    { scope: 'faq', initialQuestion: question });
  try {
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(view.container.querySelector('a').getAttribute('href'), '/open-play#tim-bang-ai');
    assert.equal(view.container.querySelector('a').dataset.prefill, question);
  } finally {
    await view.cleanup();
  }
});

test('FAQ links tournament instructions to the tournament page', async () => {
  let accordionOpened = false;
  const view = await render(panel({ askAssistantFaq: async () => ({
    answer: 'Chọn Đăng ký đội rồi bấm Gửi đăng ký.',
    sources: [{ id: 'giai-tham-gia', path: '/tournaments', title: 'Giải đấu' }],
  }) }), {
    scope: 'faq',
    initialQuestion: 'tôi muốn tham gia giải đấu',
    onSource: () => { accordionOpened = true; },
  });
  try {
    await view.event(view.container.querySelector('form'), 'submit');
    const link = view.container.querySelector('a');
    assert.equal(link.textContent, 'Giải đấu');
    assert.equal(link.getAttribute('href'), '/tournaments');
    link.addEventListener('click', (event) => event.preventDefault());
    await view.event(link, 'click');
    assert.equal(accordionOpened, false);
  } finally {
    await view.cleanup();
  }
});

test('venue queries ignore a late clarification and link directly to the verified date', async () => {
  const calls = [];
  const first = deferred();
  const second = deferred();
  const result = {
    status: 'results',
    venues: [{
      id: 7, name: 'Sân Tân Bình', address: 'Tân Bình', sport: 'Badminton', courtId: 14,
      courtName: 'Sân A', date: '2026-12-14', startTime: '18:00', endTime: '19:00', priceVnd: 110000,
    }],
  };
  const view = await render(panel({ searchWithAssistant: (scope, question, context, signal) => {
    calls.push({ scope, question, context, signal });
    if (calls.length === 1) return first.promise;
    if (calls.length === 2) return second.promise;
    return Promise.resolve({ status: 'empty', venues: [] });
  } }), { scope: 'venue', initialQuestion: 'Câu hỏi cũ' });
  try {
    const form = view.container.querySelector('form');
    await view.event(form, 'submit');
    assert.match(view.container.querySelector('[role=status]').textContent, /đang tìm/);
    assertSingleSearch(view);
    await setInput(view, form.querySelector('input'), 'Câu hỏi mới');
    await view.event(form, 'submit');
    assert.equal(calls[0].signal.aborted, true);
    await act(async () => second.resolve(result));
    await act(async () => first.resolve({ status: 'clarify', clarificationId: 'stale', message: 'Câu hỏi cũ?' }));
    assert.deepEqual(calls.slice(0, 2).map(({ question }) => question), ['Câu hỏi cũ', 'Câu hỏi mới']);
    assert.doesNotMatch(view.container.textContent, /Câu hỏi cũ/);
    assert.equal(view.container.querySelector('a[href="/venues/7"]').textContent, 'Xem sân');
    assert.equal(view.container.querySelector('a[href="/court-booking/14?date=2026-12-14"]').textContent, 'Chọn giờ');
    assertSingleSearch(view);
    await setInput(view, form.querySelector('input'), 'Tìm sân ở Quận 3');
    await view.event(form, 'submit');
    assert.equal(calls[2].question, 'Tìm sân ở Quận 3');
    assert.equal(calls[2].context, null);
    assertSingleSearch(view);
    await view.event([...view.container.querySelectorAll('button')].find((button) => button.textContent === 'Hiện ngay'), 'click');
    assert.match(view.container.textContent, /Chưa có kết quả phù hợp/);
    assert.equal(view.container.querySelector('a[href="/venues/7"]'), null);
  } finally {
    await view.cleanup();
  }
});

test('venue budget clarification and the follow-up use the same input', async () => {
  const upper = 'TÌM SÂN CẦU LÔNG Ở GÒ VẤP VÀO NGÀY MAI VỚI GIÁ NHỎ HƠN 200';
  const calls = [];
  const view = await render(panel({ searchWithAssistant: async (scope, question, context) => {
    calls.push({ scope, question, context });
    if (calls.length === 1) return {
      status: 'clarify', clarificationId: 'budget-context', message: 'Bạn muốn dưới 200.000 ₫ mỗi giờ hay cho cả buổi?',
    };
    return { status: 'empty', venues: [] };
  } }), { scope: 'venue', initialQuestion: upper });
  try {
    const form = view.container.querySelector('form');
    const input = form.querySelector('input');
    await view.event(form, 'submit');
    assert.ok(view.container.querySelector('[data-assistant-caret]'));
    assert.equal(view.container.querySelector('[role=status]').textContent, '');
    await view.event([...view.container.querySelectorAll('button')].find((button) => button.textContent === 'Hiện ngay'), 'click');
    assert.match(view.container.querySelector('[role=status]').textContent, /dưới 200.000 ₫ mỗi giờ/);
    assert.equal(input.value, '');
    assertSingleSearch(view);

    await setInput(view, input, '200 nghìn một giờ');
    await view.event(form, 'submit');
    assert.deepEqual(calls, [
      { scope: 'venue', question: upper, context: null },
      { scope: 'venue', question: '200 nghìn một giờ', context: 'budget-context' },
    ]);
    await view.event([...view.container.querySelectorAll('button')].find((button) => button.textContent === 'Hiện ngay'), 'click');
    assert.match(view.container.textContent, /Chưa có kết quả phù hợp/);
    assertSingleSearch(view);
  } finally {
    await view.cleanup();
  }
});

test('venue without checked availability offers only the booking link and omits slot and price', async () => {
  const view = await render(panel({ searchWithAssistant: async () => ({
    status: 'results', venues: [{ id: 7, name: 'Sân Gò Vấp', courtId: 14, sport: 'Cầu lông' }],
  }) }), { scope: 'venue', initialQuestion: 'Tìm sân cầu lông ở Gò Vấp' });
  try {
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(view.container.querySelectorAll('a').length, 1);
    assert.equal(view.container.querySelector('a[href="/court-booking/14"]').textContent, 'Chọn giờ');
    assert.doesNotMatch(view.container.textContent, /\/ khung/);
    assertSingleSearch(view);
  } finally {
    await view.cleanup();
  }
});

test('Open Play recovers from Gemini rate limits and timeouts and cancels requests on navigation', async () => {
  const calls = [];
  const abandoned = deferred();
  const view = await render(panel({ searchWithAssistant: (scope, question, context, signal) => {
    calls.push({ scope, question, context, signal });
    if (calls.length === 1) return Promise.reject({ response: { status: 429, data: { message: 'Gemini đang giới hạn lượt sử dụng.' } } });
    if (calls.length === 2) return Promise.reject({ response: { status: 504, data: { message: 'Gemini phản hồi quá lâu.' } } });
    if (calls.length === 4) return abandoned.promise;
    return Promise.resolve({ status: 'results', openPlay: [{
      id: 18, title: 'Kèo cầu lông', venue: 'Sân A', address: 'Gò Vấp', sport: 'Badminton',
      startsAt: '2026-12-13T18:00:00', endsAt: '2026-12-13T19:00:00', availableSlots: 4,
    }] });
  } }), { scope: 'openPlay', initialQuestion: 'Tối mai tìm kèo cầu lông ở Gò Vấp còn chỗ cho hai người' });
  const form = view.container.querySelector('form');
  await view.event(form, 'submit');
  assert.match(view.container.querySelector('[role=alert]').textContent, /Gemini đang giới hạn.*bộ lọc/);
  assert.equal(view.container.querySelector('[role=status]').textContent, '');
  assertSingleSearch(view);
  await view.event(form, 'submit');
  assert.match(view.container.querySelector('[role=alert]').textContent, /Gemini phản hồi quá lâu.*bộ lọc/);
  assert.equal(view.container.querySelector('[role=status]').textContent, '');
  assertSingleSearch(view);
  await view.event(form, 'submit');
  assert.equal(view.container.querySelector('[role=alert]'), null);
  assert.equal(view.container.querySelector('a[href="/open-play/18"]').textContent, 'Xem kèo');
  assert.match(view.container.textContent, /Còn 4 chỗ/);
  assertSingleSearch(view);
  await view.event(form, 'submit');
  await view.cleanup();
  assert.equal(calls[3].signal.aborted, true);
});

test('disabled AI provides a fallback without submitting', async () => {
  const view = await render(panel({ assistantStatus: async () => false }), { scope: 'venue' });
  try {
    assert.match(view.container.textContent, /AI đang tắt.*bộ lọc/);
    assert.equal(view.container.querySelector('form'), null);
  } finally {
    await view.cleanup();
  }
});

test('typing uses complete Vietnamese graphemes and clears the old animation on a new query', async () => {
  const calls = [];
  const oldText = 'A\u0301\u0323 ở Gò Vấp. Bạn xem lịch trống và giá trong chi tiết sân nhé.';
  const next = deferred();
  const loaded = panelModule({ searchWithAssistant: (scope, question, id) => {
    calls.push(id);
    return calls.length === 1 ? Promise.resolve({ status: 'empty', message: oldText, venues: [], conversationId: 'turn-one' }) : next.promise;
  } });
  assert.equal(loaded.splitGraphemes(oldText)[0], 'A\u0301\u0323');
  assert.equal(loaded.splitGraphemes('👩‍👩‍👧‍👦').length, 1);
  const view = await render(loaded.AssistantPanel, { scope: 'venue', initialQuestion: 'Cầu lông ở Gò Vấp' });
  try {
    const form = view.container.querySelector('form');
    await view.event(form, 'submit');
    const visible = view.container.querySelector('[data-assistant-reply]');
    assert.equal(visible.getAttribute('aria-hidden'), 'true');
    assert.equal(view.container.querySelector('[role=status]').textContent, '');
    assert.ok(view.container.querySelector('[data-assistant-caret]'));
    await act(async () => { await new Promise((resolve) => setTimeout(resolve, 130)); });
    assert.ok(visible.textContent.startsWith('A\u0301\u0323'));
    assert.ok(visible.textContent.length < oldText.length);
    assert.equal(view.container.querySelector('[role=status]').textContent, '');
    await setInput(view, form.querySelector('input'), 'đổi sang Phú Nhuận, còn lại giữ nguyên');
    await view.event(form, 'submit');
    assert.equal(view.container.querySelector('[data-assistant-caret]'), null);
    assert.equal(view.container.querySelector('[data-assistant-reply]'), null);
    assert.deepEqual(calls, [null, 'turn-one']);
    const stop = [...view.container.querySelectorAll('button')].find((button) => button.textContent === 'Dừng');
    await view.event(stop, 'click');
    await act(async () => next.resolve({ status: 'empty', message: 'Phản hồi sau khi bấm dừng', venues: [] }));
    assert.equal(view.container.querySelector('[role=status]').textContent, '');
    assert.doesNotMatch(view.container.textContent, /Phản hồi sau khi bấm dừng/);
    assertSingleSearch(view);
  } finally {
    await view.cleanup();
  }
});

test('reduced motion shows the complete reply immediately and announces it once', async () => {
  const calls = [];
  const view = await render(panel({ askAssistantFaq: async (question, context) => {
    calls.push(context);
    return { answer: 'Bạn mở mục Lịch đặt của tôi để tìm mã QR.', conversationId: 'faq-topic' };
  } }), { scope: 'faq', initialQuestion: 'Nhận sân như thế nào?' });
  try {
    view.window.matchMedia = () => ({ matches: true });
    const form = view.container.querySelector('form');
    await view.event(form, 'submit');
    const full = 'Bạn mở mục Lịch đặt của tôi để tìm mã QR.';
    assert.equal(view.container.querySelector('[data-assistant-caret]'), null);
    assert.equal(view.container.querySelector('[data-assistant-reply]').textContent, full);
    assert.deepEqual([...view.container.querySelectorAll('[role=status]')].map((node) => node.textContent), [full]);
    await setInput(view, form.querySelector('input'), 'Vậy mã đó lấy ở đâu?');
    await view.event(form, 'submit');
    assert.deepEqual(calls, [null, 'faq-topic']);
  } finally {
    await view.cleanup();
  }
});

test('two completed requests with identical replies each get their own animation', async () => {
  const view = await render(panel({ askAssistantFaq: async () => ({ answer: 'Bạn có thể xem hướng dẫn tại sân.' }) }),
    { scope: 'faq', initialQuestion: 'Tôi cần làm gì?' });
  try {
    const form = view.container.querySelector('form');
    await view.event(form, 'submit');
    const skip = [...view.container.querySelectorAll('button')].find((button) => button.textContent === 'Hiện ngay');
    await view.event(skip, 'click');
    assert.equal(view.container.querySelector('[data-assistant-caret]'), null);
    await view.event(form, 'submit');
    assert.ok(view.container.querySelector('[data-assistant-caret]'));
    assert.equal(view.container.querySelector('[role=status]').textContent, '');
  } finally {
    await view.cleanup();
  }
});
