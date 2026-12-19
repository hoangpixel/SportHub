import test from 'node:test';
import assert from 'node:assert/strict';
import { act, useState } from 'react';
import { venuePinAddressChanged } from '../src/services/venue-location-search.mjs';
import { courtStatusOptions } from '../src/services/court-contract.mjs';
import { normalizeLocation, sameLocation } from '../src/services/venue-location.js';
import { loadComponent, render, element, wrapper } from './helpers/render-component.mjs';

const fields = [{ name: 'province', type: 'province', label: 'Tỉnh', required: true },
  { name: 'district', type: 'district', label: 'Quận', required: true },
  { name: 'ward', type: 'ward', label: 'Phường', required: true },
  { name: 'address', type: 'text', label: 'Đường', required: true }];
const values = { id: 1, province: 'Hà Nội', district: 'Ba Đình', ward: 'Kim Mã', address: '12 Phố' };
const catalogue = [
  { name: 'Hà Nội', code: 1, districts: [{ name: 'Quận Ba Đình', code: 1 }] },
  { name: 'Hồ Chí Minh', code: 79, districts: [{ name: 'Quận 5', code: 774 }] },
];
const wards = { 1: [{ name: 'Phường Kim Mã' }], 774: [{ name: 'Phường 3' }] };

async function addressForm(load, initialValues = values, formFields = fields, failSubmission = false) {
  const submissions = [];
  const { WardSearch } = loadComponent('components/shared/ward-search.jsx', {
    '@/components/ui/input': { Input: props => element('input', props) },
    '@/services/venue-location': { normalizeLocation },
  });
  const { FormModal } = loadComponent('components/shared/FormModal.jsx', {
    '@/components/shared/ward-search': { WardSearch },
    '@/services/venue-location-search.mjs': { venuePinAddressChanged },
    '@/components/shared/venue-location-panel': { VenueLocationPanel: () => null },
    '@/components/shared/AddressFilters': { useAddressData: (_load, code) => ({ data: wards[code] || [], loading: false, error: false, retry() {} }) },
    '@/services/toast': { showToast: () => {} },
    '@/components/ui/dialog': { Dialog: wrapper, DialogContent: wrapper, DialogHeader: wrapper,
      DialogTitle: wrapper, DialogFooter: wrapper },
    '@/components/ui/button': { Button: ({ children, ...props }) => element('button', props, children) },
    '@/components/ui/input': { Input: ({ onChange, ...props }) => element('input', { ...props, onInput: onChange }) },
    '@/components/ui/textarea': { Textarea: props => element('textarea', props) },
    '@/components/ui/label': { Label: props => element('label', props) },
    '@/components/ui/select': {
      Select: ({ value, onValueChange, children, disabled }) => element('select', {
        value, disabled, onChange: event => onValueChange(event.target.value),
      }, element('option', { value: '' }, 'Chọn địa chỉ'), children),
      SelectContent: ({ children }) => children,
      SelectTrigger: () => null, SelectValue: () => null,
      SelectItem: ({ value, children }) => element('option', { value }, children),
    },
    '@/services/vietnam-address': { getVietnamProvinces: load },
    '@/services/venue-location': { sameLocation },
    '@/services/venueService': { apiError: error => error.message, getDefaultSportImage: () => '',
      uploadImage: async () => { throw new Error('Unexpected upload during address loading'); } },
  });
  function FormFixture() {
    const [error, setError] = useState('');
    return element(FormModal, { isOpen: true, initialValues, fields: formFields, submitError: error,
      onClose: () => {}, onSubmit: data => {
        submissions.push(data);
        if (failSubmission) setError('Sân còn lịch đặt chưa kết thúc.');
      } });
  }
  const view = await render(FormFixture);
  return { ...view, submissions };
}

test('venue image label targets the URL input and venue fields retain autocomplete metadata', async () => {
  const view = await addressForm(async () => [], null, [
    { name: 'image', label: 'Hình ảnh cơ sở', type: 'image', defaultImage: '/venue.png' },
    { name: 'phone', label: 'Số điện thoại', type: 'tel', autoComplete: 'tel' },
    { name: 'address', label: 'Số nhà, Tên đường', autoComplete: 'street-address' },
  ]);
  try {
    const label = view.container.querySelector('label[for="image"]');
    assert.equal(label.control, view.container.querySelector('#image'));
    assert.equal(label.control.getAttribute('autocomplete'), 'off');
    assert.equal(view.container.querySelector('#phone').getAttribute('autocomplete'), 'tel');
    assert.equal(view.container.querySelector('#address').getAttribute('autocomplete'), 'street-address');
  } finally { await view.cleanup(); }
});

test('court status selection and edited information remain in the open form after a rejected save', async () => {
  const view = await addressForm(async () => catalogue, { id: 1, name: 'Sân 1', status: 'AVAILABLE' }, [
    { name: 'name', label: 'Tên sân', required: true },
    { name: 'status', label: 'Trạng thái', type: 'select', required: true, options: courtStatusOptions },
  ], true);
  try {
    const select = view.container.querySelector('select');
    assert.equal(select.disabled, false);
    assert.equal(select.value, 'AVAILABLE');
    select.value = 'MAINTENANCE';
    await view.event(select, 'change');
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(view.submissions[0].status, 'MAINTENANCE');
    assert.equal(view.container.querySelector('select').value, 'MAINTENANCE');
    assert.equal(view.container.querySelector('#name').value, 'Sân 1');
    assert.match(view.container.querySelector('[role="alert"]').textContent, /Sân còn lịch đặt/);
    assert.ok(view.container.querySelector('form'));
  } finally { await view.cleanup(); }
});

test('actual FormModal shows pending address request and preserves saved edit fields', async () => {
  let resolve;
  const view = await addressForm(() => new Promise(done => { resolve = done; }));
  try {
    assert.match(view.container.textContent, /Đang tải danh mục địa chỉ/);
    assert.deepEqual([...view.container.querySelectorAll('select')].map(input => input.value), ['Hà Nội', 'Ba Đình', 'Kim Mã']);
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(view.submissions.length, 0);
    await act(async () => resolve(catalogue));
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(view.submissions, [values]);
  } finally { await view.cleanup(); }
});

test('actual FormModal exposes retry/manual-entry after failure and never silently submits', async () => {
  let requests = 0;
  const view = await addressForm(async () => { requests++; throw new Error('Address offline'); });
  try {
    assert.match(view.container.querySelector('[role="alert"]').textContent, /Address offline/);
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(view.submissions.length, 0);
    const button = text => [...view.container.querySelectorAll('button')].find(item => item.textContent.includes(text));
    await view.event(button('Thử tải lại'), 'click');
    assert.equal(requests, 2);
    await view.event(button('Nhập địa chỉ thủ công'), 'click');
    assert.equal(view.container.querySelectorAll('select').length, 0);
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(view.submissions, [values]);
  } finally { await view.cleanup(); }
});

test('actual FormModal loads wards by district and clears dependent fields on province changes', async () => {
  const view = await addressForm(async () => catalogue);
  try {
    const [province, district, ward] = view.container.querySelectorAll('select');
    assert.match(ward.textContent, /Phường Kim Mã/);
    province.value = 'Hồ Chí Minh';
    await view.event(province, 'change');
    assert.equal(ward.value, '');
    assert.equal(district.value, '');
    assert.equal(ward.disabled, true);
    assert.doesNotMatch(ward.textContent, /Phường Kim Mã/);
    district.value = 'Quận 5';
    await view.event(district, 'change');
    assert.equal(ward.disabled, false);
    const search = view.container.querySelector('input[type="search"]');
    const setInput = Object.getOwnPropertyDescriptor(view.window.HTMLInputElement.prototype, 'value').set;
    setInput.call(search, 'phuong 3');
    await view.event(search, 'input');
    const result = view.container.querySelector('ul button');
    assert.equal(result?.textContent, 'Phường 3');
    await view.event(result, 'click');
    assert.equal(search.value, '');
    assert.equal(ward.value, 'Phường 3');
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(view.submissions, [{ ...values, province: 'Hồ Chí Minh', ward: 'Phường 3', district: 'Quận 5', latitude: null, longitude: null }]);
  } finally { await view.cleanup(); }
});

test('actual FormModal rejects whitespace in required manual address fields', async () => {
  const view = await addressForm(async () => catalogue, { ...values, address: '   ' });
  try {
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(view.submissions.length, 0);
    assert.match(view.container.textContent, /Đường không được để trống/);
  } finally { await view.cleanup(); }
});

test('editing a saved venue without a district preserves its address', async () => {
  const saved = { ...values, district: null, ward: 'Phường Ba Đình' };
  const view = await addressForm(async () => catalogue, saved);
  try {
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(view.submissions, [saved]);
  } finally { await view.cleanup(); }
});

test('editing the alley number removes the old confirmed pin before saving', async () => {
  const saved = { ...values, address: '206/12/5 Đường số 20', latitude: 10.7601978, longitude: 106.6817587 };
  const view = await addressForm(async () => catalogue, saved);
  try {
    const input = view.container.querySelector('#address');
    const setInput = Object.getOwnPropertyDescriptor(view.window.HTMLInputElement.prototype, 'value').set;
    setInput.call(input, '206/12/6 Đường số 20');
    await view.event(input, 'input');
    await view.event(view.container.querySelector('form'), 'submit');
    assert.deepEqual(view.submissions, [{ ...saved, address: '206/12/6 Đường số 20', latitude: null, longitude: null }]);
  } finally { await view.cleanup(); }
});
