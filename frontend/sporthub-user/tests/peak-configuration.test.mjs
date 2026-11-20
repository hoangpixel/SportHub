import test from 'node:test';
import assert from 'node:assert/strict';
import * as contract from '../src/services/court-contract.mjs';
import { loadComponent, render, element, wrapper, icons } from './helpers/render-component.mjs';

const persisted = [
  { timeSlotId: 1, startTime: '20:00:00', endTime: '21:00:00', price: 100,
    isPeak: false, peakStartTime: '21:00:00', peakEndTime: '1.00:00:00', isActive: true },
  { timeSlotId: 2, startTime: '21:00:00', endTime: '22:00:00', price: 100,
    isPeak: true, peakStartTime: '21:00:00', peakEndTime: '1.00:00:00', isActive: true },
];

async function editor(rows = persisted, failure) {
  const writes = [];
  const toasts = [];
  let reloads = 0;
  let saved = 0;
  const service = {
    apiError: error => error.message,
    apiTime: value => value === '24:00' ? '1.00:00:00' : `${value}:00`,
    timeText: value => contract.slotTime(value).slice(0, 5),
    getCourtSchedule: async () => [],
    getCourtPrices: async () => { reloads++; return rows; },
    getManagedCourt: async () => ({ sportName: 'Tennis' }),
    setCourtPrices: async (id, data) => { writes.push({ kind: 'save', id, data }); if (failure) throw failure; },
    autoGenerateCourtPrices: async (id, data) => { writes.push({ kind: 'apply', id, data }); if (failure) throw failure; },
  };
  const button = { Button: ({ children, variant, size, ...props }) => element('button', props, children) };
  const input = { Input: props => element('input', props) };
  const remote = loadComponent('components/shared/venue-api.jsx', {
    '@/components/ui/input': input, '@/components/ui/button': button, '@/services/venueService': service,
  });
  const { CourtConfiguration } = loadComponent('admin/components/schedule/court-configuration.jsx', {
    '@/services/timeSlotService': { getActiveManagedTimeSlots: async () => rows.map(row => ({
      id: row.timeSlotId, startTime: row.startTime, endTime: row.endTime,
    })) },
    '@/services/court-contract.mjs': contract,
    '@/components/ui/button': button,
    '@/components/ui/input': input,
    '@/components/ui/label': { Label: props => element('label', props) },
    '@/components/ui/card': { Card: wrapper, CardContent: wrapper, CardHeader: wrapper, CardTitle: wrapper, CardDescription: wrapper },
    '@/components/ui/dialog': { Dialog: ({ open, children }) => open ? element('div', { role: 'dialog' }, children) : null,
      DialogContent: wrapper, DialogDescription: wrapper, DialogHeader: wrapper, DialogTitle: wrapper },
    '@/admin/components/schedule/time-slot-manager': { TimeSlotManager: () => null },
    '@/components/shared/venue-api': remote,
    '@/services/venueService': service,
    '@/services/toast': { showToast: (message, type) => toasts.push({ message, type }) },
    'lucide-react': icons,
    '@/services/utils': { cn: (...values) => values.filter(Boolean).join(' ') },
  });
  const view = await render(CourtConfiguration, { courtId: 7, onSaved: () => { saved++; } });
  return { ...view, writes, toasts, reloads: () => reloads, saved: () => saved,
    button: text => [...view.container.querySelectorAll('button')].find(node => node.textContent.includes(text)) };
}

test('actual price editor reloads persisted ranges including midnight, saves/applies equal-price flags and stays mounted', async () => {
  const view = await editor();
  try {
    assert.equal(view.container.querySelector('#peak-start-7').value, '21:00');
    assert.equal(view.container.querySelector('#peak-start-7').type, 'time');
    assert.equal(view.container.querySelector('#peak-end-7').type, 'time');
    assert.equal(view.container.querySelector('#peak-end-7').value, '00:00');
    assert.match(view.container.textContent, /00:00 ngày hôm sau \(24:00\)/);
    assert.deepEqual(view.writes, []);
    await view.event(view.button('Lưu bảng giá').closest('form'), 'submit');
    assert.deepEqual(view.writes[0].data.map(row => row.isPeak), [false, true]);
    assert.ok(view.writes[0].data.every(row => row.peakEndTime === '1.00:00:00'));
    assert.equal(view.saved(), 1);
    assert.ok(view.container.querySelector('#peak-start-7'));
    await view.event(view.button('Áp dụng bảng giá'), 'click');
    assert.deepEqual(view.writes[1], { kind: 'apply', id: 7, data: {
      durationMinutes: 60, basePrice: 100, peakPrice: 100,
      peakStartTime: '21:00:00', peakEndTime: '1.00:00:00', dayOfWeek: null,
    } });
    assert.equal(view.reloads(), 3);
    assert.equal(view.saved(), 2);
    assert.equal(view.toasts.filter(toast => toast.type === 'success').length, 2);
    assert.equal(view.container.querySelector('#peak-end-7').value, '00:00');
  } finally { await view.cleanup(); }
});

test('end time picker loads and submits a normal saved time without changing its value', async () => {
  const view = await editor(persisted.map(row => ({ ...row, peakEndTime: '22:30:00' })));
  try {
    assert.equal(view.container.querySelector('#peak-end-7').type, 'time');
    assert.equal(view.container.querySelector('#peak-end-7').value, '22:30');
    await view.event(view.button('Áp dụng bảng giá'), 'click');
    assert.equal(view.writes[0].data.peakEndTime, '22:30:00');
  } finally { await view.cleanup(); }
});

test('actual editor keeps failed save/apply open with error and no false success', async () => {
  const view = await editor(persisted, new Error('Forbidden'));
  try {
    await view.event(view.button('Lưu bảng giá').closest('form'), 'submit');
    await view.event(view.button('Áp dụng bảng giá'), 'click');
    assert.match(view.container.querySelector('[role="alert"]').textContent, /Forbidden/);
    assert.equal(view.container.querySelector('#peak-end-7').value, '00:00');
    assert.equal(view.saved(), 0);
    assert.equal(view.reloads(), 1);
    assert.ok(view.toasts.every(toast => toast.type === 'error'));
  } finally { await view.cleanup(); }
});

test('actual editor labels expensive legacy rows unknown and allows explicit peak selection', async () => {
  const view = await editor(persisted.map(({ isPeak, peakStartTime, peakEndTime, ...row }) => ({ ...row, price: 999 })));
  try {
    assert.equal(view.container.querySelector('#peak-start-7').value, '');
    assert.match(view.container.textContent, /Chưa xác định \(dữ liệu cũ\)/);
    const select = view.container.querySelector('select[aria-label="Cao điểm dòng 2"]');
    select.value = 'true';
    await view.event(select, 'change');
    await view.event(view.button('Lưu bảng giá').closest('form'), 'submit');
    assert.deepEqual(view.writes[0].data.map(row => row.isPeak), [null, true]);
    assert.ok(view.writes[0].data.every(row => row.peakStartTime === null && row.peakEndTime === null));
  } finally { await view.cleanup(); }
});

test('actual editor loads saved weekday configuration rather than assuming every day', async () => {
  const view = await editor(persisted.map(row => ({ ...row, dayOfWeek: 2 })));
  try {
    assert.equal(view.container.querySelector('#peak-start-7').value, '21:00');
    await view.event(view.button('Áp dụng bảng giá'), 'click');
    assert.equal(view.writes[0].data.dayOfWeek, 2);
    const daySelect = [...view.container.querySelectorAll('select')].find(node => node.value === '2' && !node.closest('form'));
    assert.ok(daySelect);
    daySelect.value = '3';
    await view.event(daySelect, 'change');
    assert.equal(view.container.querySelector('#peak-start-7').value, '');
  } finally { await view.cleanup(); }
});

test('actual editor retains custom saved duration without coercing or splitting real slot IDs', async () => {
  const view = await editor(persisted.map(row => ({ ...row, endTime: row.startTime.replace(':00:00', ':15:00') })));
  try {
    assert.match(view.container.textContent, /15 phút \/ ca \(Đã lưu\)/);
    await view.event(view.button('Áp dụng bảng giá'), 'click');
    assert.equal(view.writes[0].data.durationMinutes, 15);
    await view.event(view.button('Lưu bảng giá').closest('form'), 'submit');
    assert.deepEqual(view.writes[1].data.map(row => row.timeSlotId), [1, 2]);
  } finally { await view.cleanup(); }
});
