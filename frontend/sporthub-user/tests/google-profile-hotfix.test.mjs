import test from 'node:test';
import assert from 'node:assert/strict';
import { act } from 'react';
import { loadComponent, render, wrapper, icons, element } from './helpers/render-component.mjs';

const { default: UserAvatar } = loadComponent('components/ui/user-avatar.jsx', {});
test('avatar uses no-referrer and replaces a failed image with name initials', async () => {
  const view = await render(UserAvatar, { src: 'https://lh3.googleusercontent.com/fixture', name: 'Nguyễn Hoàng' });
  try {
    assert.equal(view.container.querySelector('img').getAttribute('referrerpolicy'), 'no-referrer');
    await view.event(view.container.querySelector('img'), 'error');
    assert.equal(view.container.querySelector('img'), null);
    assert.equal(view.container.textContent, 'NH');
    assert.equal(view.container.querySelector('[role="img"]').getAttribute('aria-label'), 'Nguyễn Hoàng');
  } finally { await view.cleanup(); }
});
test('missing avatar renders initials without an image request', async () => {
  const view = await render(UserAvatar, { name: 'Hoàng' });
  try { assert.equal(view.container.textContent, 'H'); assert.equal(view.container.querySelector('img'), null); }
  finally { await view.cleanup(); }
});

function page(getProfile, requests) {
  return loadComponent('user/pages/change-password.jsx', {
    'lucide-react': icons,
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper },
    '@/components/ui/button': { Button: props => element('button', props) },
    '@/components/ui/input': { Input: props => element('input', { ...props, onInput: props.onChange }) },
    '@/components/ui/label': { Label: wrapper },
    '@/user/components/account-layout': wrapper,
    '@/services/userService': { userService: { getProfile, changePassword: async data => requests.push(data) } },
    '@/services/authService': { authService: { logout: async () => {} } },
    '@/services/toast': { showToast() {}, showSuccessAlert() {}, showErrorAlert() {} },
    '@/services/utils': { cn: (...items) => items.filter(Boolean).join(' ') },
  }).default;
}
for (const value of [undefined, 'true']) {
  test(`profile hasPassword=${value} cannot expose or submit password form`, async () => {
    const requests = [];
    const view = await render(page(async () => ({ hasPassword: value }), requests));
    try {
      await view.flush();
      assert.equal(view.container.querySelector('form'), null);
      assert.equal(view.container.querySelector('input'), null);
      assert.match(view.container.textContent, /Không thể xác minh/);
      assert.deepEqual(requests, []);
    } finally { await view.cleanup(); }
  });
}
test('profile loading and failed fetch keep password form closed', async () => {
  let reject;
  const view = await render(page(() => new Promise((_, fail) => { reject = fail; }), []));
  try {
    assert.equal(view.container.querySelector('form'), null);
    await act(async () => reject(new Error('fixture')));
    assert.equal(view.container.querySelector('form'), null);
    assert.match(view.container.textContent, /Không thể xác minh/);
  } finally { await view.cleanup(); }
});
test('password account retains three inputs and blocks empty current password even on direct submit', async () => {
  const requests = [];
  const view = await render(page(async () => ({ hasPassword: true }), requests));
  try {
    await view.flush();
    assert.equal(view.container.querySelectorAll('input[type="password"]').length, 3);
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(requests, []);
    assert.match(view.container.textContent, /nhập mật khẩu hiện tại/);
  } finally { await view.cleanup(); }
});
test('password account still submits the existing three-field contract', async () => {
  const requests = [];
  const view = await render(page(async () => ({ hasPassword: true }), requests));
  try {
    await view.flush();
    const values = ['OldPassword123!', 'NewPassword123!', 'NewPassword123!'];
    const inputs = view.container.querySelectorAll('input');
    for (let i = 0; i < inputs.length; i++) {
      const setter = Object.getOwnPropertyDescriptor(view.window.HTMLInputElement.prototype, 'value').set;
      setter.call(inputs[i], values[i]);
      await view.event(inputs[i], 'input');
    }
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(requests, [{ oldPassword: values[0], newPassword: values[1], confirmPassword: values[2] }]);
  } finally { await view.cleanup(); }
});
test('Google-only account gets two fields and sets first password without oldPassword', async () => {
  const requests = [];
  const view = await render(page(async () => ({ hasPassword: false }), requests));
  try {
    await view.flush();
    const inputs = view.container.querySelectorAll('input');
    assert.equal(inputs.length, 2);
    assert.match(view.container.textContent, /Đặt mật khẩu/);
    for (const input of inputs) {
      Object.getOwnPropertyDescriptor(view.window.HTMLInputElement.prototype, 'value').set.call(input, 'FirstPassword123!');
      await view.event(input, 'input');
    }
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(requests, [{ newPassword: 'FirstPassword123!', confirmPassword: 'FirstPassword123!' }]);
  } finally { await view.cleanup(); }
});
