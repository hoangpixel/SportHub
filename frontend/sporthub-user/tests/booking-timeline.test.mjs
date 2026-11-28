import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { act } from 'react';
import { expandBookingCellGroups, getSelectedBookingSlots } from '../src/services/bookingSelection.js';
import { bookingPage, slot } from './helpers/booking-page.mjs';

const availability = [
  slot(43, '13:00:00', '14:00:00', { price: 140000 }),
  slot(57, '14:00:00', '15:00:00', { price: 250000 }),
  slot(70, '15:00:00', '16:00:00', { isOccupied: true, isAvailable: false }),
];
const cell = (view, id = 43) => view.container.querySelector('td[data-time-slot-id="' + id + '"] button');
const next = view => [...view.container.querySelectorAll('button')].find(button => button.textContent.includes('Tiếp tục đặt sân'));
async function click(view, id = 43) {
  await view.event(cell(view, id), 'mousedown', { button: 0 });
  await view.event(view.window, 'mouseup', { button: 0 });
}

test('same stationary cell selects and deselects with an immediate single-slot price', async () => {
  const view = await bookingPage(availability);
  try {
    const target = cell(view);
    assert.equal(target.dataset.state, 'available');
    await click(view);
    assert.equal(target.dataset.state, 'selected');
    assert.equal(target.getAttribute('aria-pressed'), 'true');
    assert.equal(target.textContent.trim(), '✓');
    assert.match(view.container.textContent, /140\.000/);
    assert.equal(next(view).disabled, false);
    await click(view);
    assert.equal(target.dataset.state, 'available');
    assert.equal(target.textContent.trim(), '+');
    assert.equal(next(view).disabled, true);
    assert.doesNotMatch(view.container.textContent, /140\.000/);
  } finally { await view.cleanup(); }
});

test('same-cell rapid presses cannot lose mouseup or use stale selection before React renders', async () => {
  const view = await bookingPage(availability);
  try {
    const target = cell(view);
    await act(async () => {
      for (let index = 0; index < 21; index++) {
        target.dispatchEvent(new view.window.MouseEvent('mousedown', { bubbles: true, button: 0 }));
        view.window.dispatchEvent(new view.window.MouseEvent('mouseup', { bubbles: true, button: 0 }));
      }
    });
    assert.equal(target.dataset.state, 'selected');
    assert.match(view.container.textContent, /140\.000/);
    await click(view);
    assert.equal(target.dataset.state, 'available');
    assert.equal(next(view).disabled, true);
  } finally { await view.cleanup(); }
});

test('UC07 legacy half cells select/remove the entire TimeSlotId and charge once', () => {
  const legacy = [slot(43, '08:00:00', '09:00:00', { price: 140000 })];
  const timeline = [{ start: '08:00', end: '08:30' }, { start: '08:30', end: '09:00' }];
  const grouped = expandBookingCellGroups(legacy, timeline, [0]);
  assert.deepEqual(grouped, [0, 1]);
  const toggled = grouped.filter(index => !expandBookingCellGroups(legacy, timeline, [1]).includes(index));
  assert.deepEqual(toggled, []);
  assert.equal(getSelectedBookingSlots(legacy, timeline, grouped).reduce((sum, item) => sum + item.price, 0), 140000);
});

test('drag deduplicates price and a repeated mouseup does not toggle again', async () => {
  const view = await bookingPage(availability);
  try {
    await view.event(cell(view), 'mousedown', { button: 0 });
    await view.event(cell(view), 'mouseout', { relatedTarget: cell(view, 57) });
    await view.event(view.window, 'mouseup', { button: 0 });
    await view.event(view.window, 'mouseup', { button: 0 });
    assert.equal(view.container.querySelectorAll('button[data-state="selected"]').length, 2);
    assert.match(view.container.textContent, /390\.000/);
    await view.event(next(view), 'click');
    assert.deepEqual(view.navigations[0][1].state.selectedSlots.map(item => item.id), [43, 57]);
    assert.equal(view.navigations[0][1].state.totalPrice, 390000);
  } finally { await view.cleanup(); }
});

test('keyboard and touch share the toggle without a synthetic click toggling twice', async () => {
  const view = await bookingPage(availability);
  try {
    await act(async () => { cell(view).dispatchEvent(new view.window.MouseEvent('click', { bubbles: true, detail: 0 })); });
    assert.equal(cell(view).dataset.state, 'selected');
    await view.event(cell(view), 'touchstart');
    await view.event(cell(view), 'touchend');
    await act(async () => { cell(view).dispatchEvent(new view.window.MouseEvent('click', { bubbles: true, detail: 1 })); });
    assert.equal(cell(view).dataset.state, 'available');
    assert.equal(next(view).disabled, true);
  } finally { await view.cleanup(); }
});

test('unavailable and loading cells cannot be selected or expose a plus', async () => {
  let resolveAvailability;
  const view = await bookingPage(availability, { availability: () => new Promise(resolve => { resolveAvailability = resolve; }) });
  try {
    assert.equal(view.container.querySelectorAll('button[data-timeline-cell]').length, 0);
    await view.event(view.window, 'mouseup');
    await act(async () => { resolveAvailability(availability); });
    const unavailable = view.container.querySelector('td[data-time-slot-id="70"]');
    assert.equal(unavailable.querySelector('button'), null);
    assert.ok(!unavailable.textContent.includes('+'));
    assert.equal(next(view).disabled, true);
  } finally { await view.cleanup(); }
});

test('group expansion fails closed for unavailable or missing slots', () => {
  const timeline = [{ start: '08:00', end: '08:30' }, { start: '08:30', end: '09:00' }];
  assert.deepEqual(expandBookingCellGroups([slot(43, '08:00:00', '09:00:00')], timeline, [1]), [0, 1]);
  assert.deepEqual(expandBookingCellGroups([], timeline, [0]), []);
  assert.deepEqual(expandBookingCellGroups(availability, timeline, [2]), []);
});

test('light and dark CSS keep the plus visible and hover only changes available cells', async () => {
  const css = await readFile(new URL('../src/user/pages/court-booking.css', import.meta.url), 'utf8');
  assert.match(css, /--cell-free-bg: var\(--card\)/);
  assert.match(css, /--cell-free-text: var\(--muted-foreground\)/);
  assert.match(css, /:where\(\.dark, \[data-theme='dark'\]\)/);
  assert.match(css, /--cell-free-hover: color-mix\(in srgb, #022c22 30%, transparent\)/);
  assert.match(css, /booking-timeline-cell__plus\s*\{\s*color: inherit;/);
  assert.match(css, /\[data-state='available'\]:hover/);
  assert.doesNotMatch(css, /\[data-state='selected'\]:hover|opacity:|transition:/);
  assert.match(css, /background: #059669;\s+color: #fff;/);
  assert.match(css, /\[data-state='preview'\]\s*\{\s*background: #2563eb;\s+color: #fff;/);
  assert.match(css, /:focus-visible/);
});
