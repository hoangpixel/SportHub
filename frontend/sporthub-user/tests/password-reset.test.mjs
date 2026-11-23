import test from 'node:test';
import assert from 'node:assert/strict';
import { act } from 'react';
import * as runtime from 'react/jsx-runtime';
import { loadComponent, render, icons } from './helpers/render-component.mjs';

function component(service) {
  // react-dom was imported before JSDOM and selects its legacy input-event adapter.
  const wrap = fn => (type, props, key) => fn(type, type === 'input' ? { ...props, onInput: props.onChange,
    ref: node => {
      if (node) { node.attachEvent = () => {}; node.detachEvent = () => {}; }
      if (typeof props.ref === 'function') props.ref(node);
      else if (props.ref) props.ref.current = node;
    },
  } : props, key);
  return loadComponent('components/auth/ForgotPassword.jsx', {
    'lucide-react': icons, '@/services/authService': { authService: service },
    'react/jsx-runtime': { ...runtime, jsx: wrap(runtime.jsx), jsxs: wrap(runtime.jsxs) },
  }).default;
}
function fixture(overrides = {}) {
  const calls = [];
  return { calls, service: {
    requestPasswordOtp: async (...args) => { calls.push(['request', ...args]); return { challengeId: 'fixture-nonce', expiresInSeconds: 300, resendAfterSeconds: 60 }; },
    verifyPasswordOtp: async (...args) => { calls.push(['verify', ...args]); return { resetToken: 'fixture-grant-secret', expiresInSeconds: 300 }; },
    resetPassword: async (...args) => { calls.push(['reset', ...args]); }, ...overrides,
  } };
}
async function input(view, index, value) {
  const el = view.container.querySelectorAll('input')[index];
  Object.getOwnPropertyDescriptor(view.window.HTMLInputElement.prototype, 'value').set.call(el, value);
  await view.event(el, 'input');
}
async function submit(view) { await view.event(view.container.querySelector('form'), 'submit'); }
async function verify(view) { await submit(view); await input(view, 0, '123456'); await submit(view); }

test('email → OTP → password → complete retains only in-memory secrets and original contract', async () => {
  const f = fixture(); let back = 0;
  const view = await render(component(f.service), { initialEmail: 'person@example.invalid', onBack: () => back++ });
  try {
    await verify(view);
    await input(view, 0, 'NewPassword123!'); await input(view, 1, 'NewPassword123!'); await submit(view);
    assert.match(view.container.textContent, /Mật khẩu đã được cập nhật/);
    assert.deepEqual(f.calls, [['request', 'person@example.invalid'], ['verify', 'person@example.invalid', '123456', 'fixture-nonce'],
      ['reset', 'person@example.invalid', 'fixture-grant-secret', 'NewPassword123!', 'NewPassword123!']]);
    assert.equal(view.window.localStorage.length, 0); assert.equal(view.window.sessionStorage.length, 0);
    assert.doesNotMatch(view.container.textContent, /fixture-grant-secret/);
    assert.equal(view.window.document.activeElement, view.container.querySelector('h1'));
    await view.event([...view.container.querySelectorAll('button')].find(b => b.textContent === 'Về trang đăng nhập'), 'click');
    assert.equal(back, 1);
  } finally { await view.cleanup(); }
});
test('cooldown blocks resend and expiry blocks verification even between timer ticks', async () => {
  const f = fixture(); const view = await render(component(f.service), { initialEmail: 'person@example.invalid' });
  const original = Date.now;
  try {
    await submit(view); const resend = [...view.container.querySelectorAll('button')].find(b => b.textContent.includes('Gửi lại'));
    assert.equal(resend.disabled, true); await input(view, 0, '123456');
    const later = original() + 300001; Date.now = () => later;
    await submit(view); assert.equal(f.calls.length, 1); assert.match(view.container.textContent, /hết hạn/);
    assert.equal(view.container.querySelector('input').value, '');
    await view.event(resend, 'click'); assert.equal(f.calls.length, 2);
  } finally { Date.now = original; await view.cleanup(); }
});
test('expired grant clears secrets and cannot reset; mismatched and whitespace passwords are rejected', async () => {
  const f = fixture(); const view = await render(component(f.service), { initialEmail: 'person@example.invalid' });
  const original = Date.now;
  try {
    await verify(view); await input(view, 0, '        '); await input(view, 1, '        '); await submit(view);
    assert.match(view.container.textContent, /khoảng trắng/);
    await input(view, 0, 'NewPassword123!'); await input(view, 1, 'Different123!'); await submit(view);
    assert.match(view.container.textContent, /không khớp/);
    await input(view, 1, 'NewPassword123!'); const later = original() + 300001; Date.now = () => later;
    await submit(view); assert.equal(f.calls.filter(c => c[0] === 'reset').length, 0);
    assert.equal(view.container.querySelector('input').value, '');
  } finally { Date.now = original; await view.cleanup(); }
});
for (const status of [400, 429, 503, null]) test(`safe ${status} error never renders backend content and permits retry`, async () => {
  const f = fixture({ requestPasswordOtp: async () => { throw status ? { response: { status, data: { message: 'PRIVATE_SECRET' } } } : new Error('PRIVATE_SECRET'); } });
  const view = await render(component(f.service), { initialEmail: 'person@example.invalid' });
  try {
    await submit(view); assert.ok(view.container.querySelector('[role="alert"]'));
    assert.doesNotMatch(view.container.textContent, /PRIVATE_SECRET/);
    assert.equal(view.container.querySelector('button[type="submit"], form button').disabled, false);
  } finally { await view.cleanup(); }
});
test('duplicate submit before rerender sends once and unmount ignores late result', async () => {
  let resolve; let calls = 0;
  const f = fixture({ requestPasswordOtp: () => { calls++; return new Promise(r => resolve = r); } });
  const view = await render(component(f.service), { initialEmail: 'person@example.invalid' });
  await act(async () => {
    const form = view.container.querySelector('form');
    form.dispatchEvent(new view.window.Event('submit', { bubbles: true, cancelable: true }));
    form.dispatchEvent(new view.window.Event('submit', { bubbles: true, cancelable: true }));
  });
  assert.equal(calls, 1); await view.cleanup();
  await act(async () => resolve({ challengeId: 'late', expiresInSeconds: 300, resendAfterSeconds: 60 }));
});
