import test from 'node:test';
import assert from 'node:assert/strict';
import { act, useState } from 'react';
import { courtStatusOptions } from '../src/services/court-contract.mjs';
import { loadComponent, render, element, wrapper } from './helpers/render-component.mjs';

const fields = [{ name: 'province', type: 'province', label: 'Tỉnh', required: true },
  { name: 'district', type: 'district', label: 'Quận', required: true },
  { name: 'ward', type: 'text', label: 'Phường', required: true },
  { name: 'address', type: 'text', label: 'Đường', required: true }];
const values = { id: 1, province: 'Hà Nội', district: 'Ba Đình', ward: 'Kim Mã', address: '12 Phố' };
const catalogue = [{ name: 'Hà Nội', districts: [{ name: 'Ba Đình' }, { name: 'Đống Đa' }] },
  { name: 'Hồ Chí Minh', districts: [{ name: 'Thủ Đức' }] }];

async function addressForm(load, initialValues = values, formFields = fields, failSubmission = false) {
  const submissions = [];
  const { FormModal } = loadComponent('components/shared/FormModal.jsx', {
    '@/components/shared/venue-location-panel': { VenueLocationPanel: () => null },
    '@/components/shared/AddressFilters': { useAddressData: () => ({ data: [], loading: false, error: false, retry() {} }) },
    '@/services/toast': { showToast: () => {} },
    '@/components/ui/dialog': { Dialog: wrapper, DialogContent: wrapper, DialogHeader: wrapper,
      DialogTitle: wrapper, DialogFooter: wrapper },
    '@/components/ui/button': { Button: ({ children, ...props }) => element('button', props, children) },
    '@/components/ui/input': { Input: props => element('input', props) },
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
    assert.deepEqual([...view.container.querySelectorAll('select')].map(input => input.value), ['Hà Nội', 'Ba Đình']);
    assert.equal(view.container.querySelector('#ward').value, 'Kim Mã');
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

test('actual FormModal resets ward on district change and district/ward on city change', async () => {
  const view = await addressForm(async () => catalogue);
  try {
    const [province, district] = view.container.querySelectorAll('select');
    district.value = 'Đống Đa';
    await view.event(district, 'change');
    assert.equal(view.container.querySelector('#ward').value, '');
    await view.event(view.container.querySelector('form'), 'submit');
    assert.equal(view.submissions.length, 0);
    province.value = 'Hồ Chí Minh';
    await view.event(province, 'change');
    assert.equal(district.value, '');
    assert.equal(view.container.querySelector('#ward').value, '');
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
