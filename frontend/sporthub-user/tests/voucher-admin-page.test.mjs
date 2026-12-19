import test from 'node:test';
import assert from 'node:assert/strict';
import { element, icons, loadComponent, render, wrapper } from './helpers/render-component.mjs';
import * as voucherHelpers from '../src/services/voucher-admin.mjs';

async function voucherPage(service) {
  const { default: Page } = loadComponent('admin/pages/vouchers.jsx', {
    'lucide-react': icons,
    '@/services/voucher-admin.mjs': voucherHelpers,
    '@/services/voucherAdminService': service,
    '@/services/reviewService': { reviewError: failure => failure.message },
    '@/services/authz': { hasPermission: () => true },
    '@/components/shared': { PageHeader: wrapper },
    '@/components/ui/button': { Button: ({children,...props}) => element('button',props,children) },
    '@/components/ui/input': { Input: props => element('input',{...props,onInput:props.onChange}) },
    '@/components/ui/card': { Card: wrapper, CardHeader: wrapper, CardTitle: wrapper, CardContent: wrapper },
    '@/components/ui/dialog': {
      Dialog: ({open,children}) => open ? element('div',{role:'dialog'},children) : null,
      DialogContent: wrapper, DialogHeader: wrapper, DialogTitle: wrapper, DialogDescription: wrapper,
    },
  });
  return render(Page);
}

const voucher = (id, code = 'CODE_' + id) => ({
  id, code, isActive: true, expiryDate: '2099-12-31T13:37:00',
  used: 0, usageLimit: 0, minAmount: 0, discountType: 'PERCENT', discountValue: 30,
});

test('explicit submit validates, sends numeric values once, persists edits and shows save errors on the form', async () => {
  const stored = [];
  const calls = [];
  let fail = null;
  const view = await voucherPage({
    listAdminVouchers: async () => ({ items: [...stored], total: stored.length, skip: 0, take: 12 }),
    saveAdminVoucher: async (id, data) => {
      calls.push({ id, data });
      if (fail) throw fail;
      const saved = { ...data, id: id ?? 1, used: 0 };
      stored.splice(0, stored.length, saved);
      return saved;
    },
  });
  const button = label => [...view.container.querySelectorAll('button')].find(item => item.textContent.trim() === label);
  const input = async (name, value) => {
    const field = view.container.querySelector('#voucher-' + name);
    field.value = value;
    await view.event(field, 'input');
  };
  try {
    // React is preloaded before jsdom; its legacy focus fallback expects these IE hooks.
    const prototype = view.container.ownerDocument.defaultView.HTMLElement.prototype;
    prototype.attachEvent = () => {};
    prototype.detachEvent = () => {};
    await view.flush();
    await view.event(button('Tạo mã giảm giá'), 'click');
    assert.equal(button('Lưu mã giảm giá').type, 'submit');
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(calls.length, 0);
    assert.match(view.container.textContent, /Chọn ngày và giờ hết hiệu lực/);
    await input('code', 'RESTORE30');
    await input('discountValue', '30');
    await input('minAmount', '100.000');
    await input('usageLimit', '100');
    await input('expiryDate', '2099-12-31T13:37');
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.equal(calls.length, 1);
    assert.deepEqual(calls[0].data, { code: 'RESTORE30', discountType: 'PERCENT', discountValue: 30,
      minAmount: 100000, usageLimit: 100, expiryDate: '2099-12-31T13:37', isActive: true });
    assert.match(view.container.textContent, /Đã tạo mã giảm giá/);
    await view.event(button('Sửa'), 'click');
    await input('discountValue', '35');
    fail = { message: 'Máy chủ chưa lưu được mã', response: { status: 503 } };
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.match(view.container.querySelector('form [role="alert"]').textContent, /Máy chủ chưa lưu được mã/);
    assert.equal(view.container.querySelector('#voucher-discountValue').value, '35');
    fail = { response: { status: 409, data: { message: 'Ma voucher da ton tai.' } } };
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.match(view.container.querySelector('#voucher-code-error').textContent, /đã tồn tại/);
    fail = null;
    await view.event(view.container.querySelector('form'), 'submit');
    await view.flush();
    assert.equal(calls.at(-1).id, 1);
    assert.equal(stored[0].discountValue, 35);
    assert.match(view.container.textContent, /Đã lưu thay đổi/);
  } finally { await view.cleanup(); }
});

test('history opens immediately, ignores late responses from another voucher and retries its current page', async () => {
  const vouchers = ['FIRST', 'SECOND'].map((code, index) => voucher(index + 1, code));
  const calls = [];
  const view = await voucherPage({
    listAdminVouchers: async () => ({items:vouchers,total:2,skip:0,take:12}),
    listVoucherUsages: (id, skip) => new Promise((resolve, reject) => calls.push({id,skip,resolve,reject})),
  });
  const button = text => [...view.container.querySelectorAll('button')].find(item => item.textContent === text);
  const dialog = () => view.container.querySelector('[role=dialog]');
  try {
    await view.flush();
    const history = [...view.container.querySelectorAll('button')].filter(item => item.textContent === 'Lịch sử sử dụng');
    await view.event(history[0], 'click');
    assert.match(dialog().textContent, /Lịch sử sử dụng · FIRST/);
    assert.match(dialog().textContent, /Đang tải lịch sử…/);
    await view.event(button('Đóng lịch sử'), 'click');
    await view.event(history[1], 'click');
    calls[1].resolve({items:[],total:0,skip:0,take:20});
    await view.flush();
    calls[0].resolve({items:[{id:99,bookingId:99,userId:99,discount:99,usedAt:'2026-11-22T12:00:00'}],total:1,skip:0,take:20});
    await view.flush();
    assert.match(dialog().textContent, /Lịch sử sử dụng · SECOND/);
    assert.match(dialog().textContent, /Mã này chưa được sử dụng/);
    assert.doesNotMatch(dialog().textContent, /Người dùng #99/);
    await view.event(button('Đóng lịch sử'), 'click');
    await view.event(history[1], 'click');
    calls[2].reject(new Error('Mất kết nối'));
    await view.flush();
    assert.match(dialog().textContent, /Không kết nối được máy chủ/);
    await view.event(button('Thử lại'), 'click');
    assert.equal(calls[3].id, 2);
    calls[3].resolve({items:[
      {id:1,bookingId:12,bookingCode:'SH12',userId:7,displayName:' Nguyễn Khách Hàng ',discount:30000,usedAt:'2026-11-22T13:37:00'},
      {id:2,bookingId:13,bookingCode:'SH13',userId:8,displayName:' ',discount:10000,usedAt:'2026-11-22T13:38:00'},
      {id:3,bookingId:14,bookingCode:'SH14',userId:9,discount:5000,usedAt:'2026-11-22T13:39:00'},
    ],total:21,skip:0,take:20});
    await view.flush();
    assert.match(dialog().textContent, /Đơn SH12/);
    assert.match(dialog().textContent, /Khách hàng: Nguyễn Khách Hàng \(#7\)/);
    assert.match(dialog().textContent, /Người dùng #8/);
    assert.match(dialog().textContent, /Người dùng #9/);
    assert.doesNotMatch(dialog().textContent, /Người dùng #7/);
    assert.match(dialog().textContent, /30.000 ₫/);
    assert.match(dialog().textContent, /22\/11\/2026, 13:37/);
    const next = [...dialog().querySelectorAll('button')].find(item => item.textContent === 'Sau');
    await view.event(next, 'click');
    assert.deepEqual([calls[4].id,calls[4].skip], [2,20]);
    calls[4].resolve({items:[],total:21,skip:20,take:20});
    await view.flush();
  } finally { await view.cleanup(); }
});

test('22 vouchers page by 12, preserve the keyword across pages, reset search and recover after a shrinking total', async () => {
  let vouchers = Array.from({length:22}, (_,index) => voucher(index + 1, 'NETV20_' + (index + 1)));
  const calls = [];
  const view = await voucherPage({
    listAdminVouchers: async (skip, take, search) => {
      calls.push({skip,take,search});
      const matches = vouchers.filter(item => item.code.toLowerCase().includes(search.trim().toLowerCase()));
      return {items:matches.slice(skip,skip+take),total:matches.length,skip,take};
    },
    setVoucherActive: async () => { vouchers = vouchers.slice(0,12); },
  });
  const nav = () => view.container.querySelector('nav[aria-label="Phân trang mã giảm giá"]');
  const button = label => [...nav().querySelectorAll('button')].find(item => item.textContent === label);
  const cards = () => view.container.querySelector('section[aria-label="Danh sách mã giảm giá"]').children;
  const search = async value => {
    const field = view.container.querySelector('#voucher-search');
    field.value = value;
    await view.event(field,'input');
    await view.flush();
  };
  try {
    await view.flush();
    assert.deepEqual(calls.at(-1), {skip:0,take:12,search:''});
    assert.equal(cards().length,12);
    assert.match(nav().textContent,/Hiển thị 1–12 trong 22 mã/);
    assert.equal(button('Trước').disabled,true);
    assert.equal(button('1').getAttribute('aria-current'),'page');
    await view.event(button('2'),'click');
    await view.flush();
    assert.deepEqual(calls.at(-1), {skip:12,take:12,search:''});
    assert.equal(cards().length,10);
    assert.match(nav().textContent,/Hiển thị 13–22 trong 22 mã/);
    assert.equal(button('Sau').disabled,true);
    assert.equal(button('2').getAttribute('aria-current'),'page');
    await view.event(button('Trước'),'click');
    await view.flush();
    assert.equal(cards().length,12);
    await view.event(button('2'),'click');
    await search('NETV20');
    assert.deepEqual(calls.at(-1), {skip:0,take:12,search:'NETV20'});
    await view.event(button('2'),'click');
    await view.flush();
    assert.deepEqual(calls.at(-1), {skip:12,take:12,search:'NETV20'});
    await search('NO_MATCH');
    assert.match(view.container.textContent,/Không tìm thấy mã phù hợp/);
    assert.equal(nav().querySelectorAll('button').length,0);
    const clear = [...view.container.querySelectorAll('button')].find(item => item.textContent === 'Xóa tìm kiếm');
    await view.event(clear,'click');
    await view.flush();
    assert.deepEqual(calls.at(-1), {skip:0,take:12,search:''});
    await view.event(button('2'),'click');
    await view.flush();
    const deactivate = [...cards()[0].querySelectorAll('button')].find(item => item.textContent === 'Ngừng áp dụng');
    await view.event(deactivate,'click');
    await view.flush();
    assert.deepEqual(calls.slice(-2).map(({skip,take}) => [skip,take]), [[12,12],[0,12]]);
    assert.equal(cards().length,12);
    assert.match(nav().textContent,/Hiển thị 1–12 trong 12 mã/);
    assert.equal(nav().querySelectorAll('button').length,0);
  } finally { await view.cleanup(); }
});

test('an out-of-range voucher page moves to the last valid page after a refresh', async () => {
  let total = 49;
  const calls = [];
  const vouchers = Array.from({length:49}, (_,index) => voucher(index + 1));
  const view = await voucherPage({
    listAdminVouchers: async (skip,take) => {
      calls.push({skip,take});
      return {items:vouchers.slice(0,total).slice(skip,skip+take),total,skip,take};
    },
    setVoucherActive: async () => { total = 22; },
  });
  try {
    await view.flush();
    const nav = view.container.querySelector('nav[aria-label="Phân trang mã giảm giá"]');
    await view.event(nav.querySelector('[aria-label="Trang 5"]'),'click');
    await view.flush();
    assert.match(nav.textContent,/Hiển thị 49–49 trong 49 mã/);
    const deactivate = [...view.container.querySelector('section').querySelectorAll('button')].find(item => item.textContent === 'Ngừng áp dụng');
    await view.event(deactivate,'click');
    await view.flush();
    assert.deepEqual(calls.slice(-2),[{skip:48,take:12},{skip:12,take:12}]);
    assert.match(nav.textContent,/Hiển thị 13–22 trong 22 mã/);
    assert.equal(nav.querySelector('[aria-current="page"]').textContent,'2');
  } finally { await view.cleanup(); }
});

test('status and discount filters reset the page, combine with code search and clear together', async () => {
  const calls = [];
  const view = await voucherPage({
    listAdminVouchers: async (skip, take, search, filters) => {
      calls.push({ skip, take, search, ...filters });
      const total = filters.status === 'all' ? 24 : 13;
      return { items: Array.from({ length: total }, (_, index) => voucher(index + 1)).slice(skip, skip + take), total };
    },
  });
  const nav = () => view.container.querySelector('nav[aria-label="Phân trang mã giảm giá"]');
  const select = async (id, value) => {
    const field = view.container.querySelector('#' + id);
    field.value = value;
    await view.event(field, 'change');
    await view.flush();
  };
  try {
    await view.flush();
    await view.event(nav().querySelector('[aria-label="Trang 2"]'), 'click');
    await select('voucher-status-filter', 'scheduled');
    assert.deepEqual(calls.at(-1), { skip: 0, take: 12, search: '', status: 'scheduled', discountType: 'all' });
    await view.event(nav().querySelector('[aria-label="Trang 2"]'), 'click');
    await select('voucher-type-filter', 'PERCENT');
    assert.deepEqual(calls.at(-1), { skip: 0, take: 12, search: '', status: 'scheduled', discountType: 'PERCENT' });
    await view.event(nav().querySelector('[aria-label="Trang 2"]'), 'click');
    await view.flush();
    assert.equal(calls.at(-1).skip, 12);
    const search = view.container.querySelector('#voucher-search');
    search.value = 'GIAM';
    await view.event(search, 'input');
    await view.flush();
    assert.deepEqual(calls.at(-1), { skip: 0, take: 12, search: 'GIAM', status: 'scheduled', discountType: 'PERCENT' });
    const clear = [...view.container.querySelectorAll('button')].find(button => button.textContent === 'Xóa bộ lọc');
    await view.event(clear, 'click');
    await view.flush();
    assert.deepEqual(calls.at(-1), { skip: 0, take: 12, search: '', status: 'all', discountType: 'all' });
    assert.equal(view.container.querySelector('#voucher-status-filter').value, 'all');
    assert.equal(view.container.querySelector('#voucher-type-filter').value, 'all');
  } finally { await view.cleanup(); }
});
