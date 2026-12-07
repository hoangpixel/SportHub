import test from 'node:test';
import assert from 'node:assert/strict';
import { act, useState } from 'react';
import { element, loadComponent, render } from './helpers/render-component.mjs';

const { Select2 } = loadComponent('components/ui/select2.jsx', {
  'jquery': (await import('jquery')).default,
  'select2': (await import('select2')).default,
  'select2/dist/css/select2.css': {},
  './select2.css': {},
});

async function open(ui) {
  await ui.event(ui.container.querySelector('[role="combobox"]'), 'mousedown', { button: 0, which: 1 });
  return document.querySelector('.sporthub-select2-dropdown');
}

test('a wrapped Select2 blocks the native picker and still submits the real form value', async () => {
  function Fixture() {
    const [value, setValue] = useState('');
    return element('div', { role: 'dialog' }, element('form', null, element('label', null, 'Cơ sở',
      element(Select2, { name: 'venueId', 'aria-label': 'Cơ sở', required: true, value,
        onChange: event => setValue(event.target.value) },
      element('option', { value: '' }, 'Chọn cơ sở'),
      element('option', { value: '1' }, 'Sân Đồng Đô'),
      element('option', { value: '2' }, 'Sân Sài Gòn')))));
  }
  const ui = await render(Fixture);
  try {
    const dropdown = await open(ui);
    assert.ok(dropdown.closest('[role="dialog"]'));
    const trigger = ui.container.querySelector('[role="combobox"]');
    const select = ui.container.querySelector('select');
    const click = () => new ui.window.MouseEvent('click', { bubbles: true, cancelable: true });
    assert.equal(select.hidden, true);
    assert.equal(trigger.dispatchEvent(click()), false);
    assert.equal(select.dispatchEvent(click()), false);
    assert.equal(trigger.getAttribute('aria-expanded'), 'true');
    await act(async () => assert.equal(select.checkValidity(), false));
    assert.equal(trigger.getAttribute('aria-invalid'), 'true');
    assert.ok(ui.container.querySelector('[role="alert"]').textContent);
    const search = dropdown.querySelector('.select2-search__field');
    search.value = 'dong do';
    await ui.event(search, 'input');
    const options = [...dropdown.querySelectorAll('.select2-results__option--selectable')];
    assert.deepEqual(options.map(option => option.textContent), ['Sân Đồng Đô']);
    await ui.event(options[0], 'mouseup');
    assert.equal(new ui.window.FormData(ui.container.querySelector('form')).get('venueId'), '1');
    assert.equal(ui.container.querySelector('.select2-selection__rendered').textContent, 'Sân Đồng Đô');
    assert.equal(ui.container.querySelector('[role="alert"]'), null);
    assert.equal(ui.container.querySelector('label').dispatchEvent(click()), false);
    assert.equal(trigger.getAttribute('aria-expanded'), 'true');
    let dialogReceivedEscape = false;
    ui.container.querySelector('[role="dialog"]').addEventListener('keydown', () => { dialogReceivedEscape = true; });
    document.querySelector('.select2-search__field').dispatchEvent(new ui.window.KeyboardEvent('keydown', {
      key: 'Escape', bubbles: true, cancelable: true,
    }));
    assert.equal(trigger.getAttribute('aria-expanded'), 'false');
    assert.equal(dialogReceivedEscape, false);
  } finally {
    await ui.cleanup();
  }
});

test('Select2 searches remotely and keeps the controlled selection when reopened', async () => {
  const queries = [];
  function Fixture() {
    const [value, setValue] = useState(null);
    return element(Select2, {
      value: value?.id ?? '', placeholder: 'Tìm tài khoản', debounceMs: 0, minChars: 2,
      loadOptions: async request => {
        queries.push(request.search);
        return { results: [{ id: '42', text: 'Minh Huy' }] };
      },
      onSelect: setValue,
      onClear: () => setValue(null),
    }, element('option', { value: '', 'data-select2-option': true }),
    value && element('option', { value: value.id, 'data-select2-option': true }, value.text));
  }
  const ui = await render(Fixture);
  try {
    const dropdown = await open(ui);
    assert.deepEqual(queries, []);
    const search = dropdown.querySelector('.select2-search__field');
    search.value = 'minh';
    await ui.event(search, 'input');
    await ui.flush();
    assert.deepEqual(queries, ['minh']);
    const result = dropdown.querySelector('.select2-results__option--selectable');
    assert.ok(result);
    await ui.event(result, 'mouseup');
    assert.equal(ui.container.querySelector('select').value, '42');
    assert.equal(ui.container.querySelectorAll('option[value="42"]').length, 1);
    assert.ok(await open(ui));
    assert.equal(ui.container.querySelector('select').value, '42');
  } finally {
    await ui.cleanup();
  }
});
