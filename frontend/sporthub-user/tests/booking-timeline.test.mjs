import test, { before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { createServer } from 'vite';
import { expandBookingCellGroups, getSelectedBookingSlots } from '../src/services/bookingSelection.js';

const court = { id: 8, name: 'Cầu lông 01', sportName: 'Badminton' };
const availability = [
  { timeSlotId: 43, startTime: '08:00:00', endTime: '09:00:00', price: 140000, isAvailable: true },
  { timeSlotId: 57, startTime: '09:00:00', endTime: '10:00:00', price: 250000, isAvailable: true },
  { timeSlotId: 70, startTime: '10:00:00', endTime: '11:00:00', price: 250000, isAvailable: false },
];
let server, Picker, fixture;
function nodes(node, predicate) {
  if (!node || typeof node !== 'object') return [];
  if (Array.isArray(node)) return node.flatMap(child => nodes(child, predicate));
  return [...(predicate(node) ? [node] : []), ...nodes(node.props?.children, predicate)];
}
function text(node) {
  if (node == null || typeof node === 'boolean') return '';
  if (typeof node !== 'object') return String(node);
  return Array.isArray(node) ? node.map(text).join('') : text(node.props?.children);
}
function render() {
  fixture.index = 0; fixture.effectIndex = 0;
  const tree = Picker();
  for (const callback of fixture.pending.splice(0)) callback();
  return tree;
}
const cell = (tree, index) => nodes(tree, node => node.props?.['data-timeline-cell'] && node.props['data-slot-index'] === index)[0];
const total = tree => nodes(tree, node => node.props?.onClick && text(node).includes('Tiếp tục đặt sân'))[0];
function click(tree, index, renderWhileHeld = true) {
  cell(tree, index).props.onMouseDown({ button: 0 });
  if (renderWhileHeld) render();
  fixture.listeners.get('mouseup')();
  return render();
}
before(async () => {
  server = await createServer({ root: fileURLToPath(new URL('..', import.meta.url)), server: { middlewareMode: true, hmr: false }, appType: 'custom', plugins: [{
    name: 'timeline-event-test', enforce: 'pre',
    async transform(code, id) {
      if (!id.replaceAll('\\', '/').endsWith('/user/pages/court-booking.jsx')) return;
      if (process.env.SPORTHUB_TIMELINE_BASELINE) code = await readFile(process.env.SPORTHUB_TIMELINE_BASELINE, 'utf8');
      return code.replace("from 'react'", "from 'timeline-test-hooks'")
        .replace("import { showToast } from '@/services/toast';", 'const showToast = () => {};');
    },
    resolveId(id) { if (id === 'timeline-test-hooks') return '\0timeline-test-hooks'; },
    load(id) {
      if (id === '\0timeline-test-hooks') return 'export const useState=value=>globalThis.__timelineTest.useState(value); export const useRef=value=>globalThis.__timelineTest.useRef(value); export const useMemo=callback=>callback(); export const useEffect=(callback,deps)=>globalThis.__timelineTest.useEffect(callback,deps);';
    },
  }, {
    name: 'timeline-router-test', enforce: 'pre',
    transform(code, id) {
      if (!id.replaceAll('\\', '/').endsWith('/user/pages/court-booking.jsx')) return;
      return code.replace("from 'react-router-dom'", "from 'timeline-test-router'");
    },
    resolveId(id) { if (id === 'timeline-test-router') return '\0timeline-test-router'; },
    load(id) {
      if (id === '\0timeline-test-router') return 'export const useParams=()=>({courtId:8}); export const useLocation=()=>({state:null}); export const useNavigate=()=>(...args)=>globalThis.__timelineTest.navigations.push(args); export const Link=()=>null;';
    },
  }] });
  ({ default: Picker } = await server.ssrLoadModule('/src/user/pages/court-booking.jsx'));
});
after(async () => { await server?.close(); delete globalThis.__timelineTest; delete globalThis.window; });
beforeEach(() => {
  fixture = { index: 0, effectIndex: 0, slots: [], effects: [], pending: [], listeners: new Map(), navigations: [] };
  fixture.useState = initial => {
    const index = fixture.index++;
    if (!(index in fixture.slots)) fixture.slots[index] = typeof initial === 'function' ? initial() : initial;
    return [fixture.slots[index], value => { fixture.slots[index] = typeof value === 'function' ? value(fixture.slots[index]) : value; }];
  };
  fixture.useRef = value => fixture.slots[fixture.index++] ??= { current: value };
  fixture.useEffect = (callback, dependencies) => {
    const index = fixture.effectIndex++;
    if (!/addEventListener\(["']mouseup/.test(callback.toString())) return;
    const previous = fixture.effects[index];
    if (previous && dependencies.every((value, offset) => Object.is(value, previous.dependencies[offset]))) return;
    fixture.pending.push(() => { previous?.cleanup?.(); fixture.effects[index] = { dependencies, cleanup: callback() }; });
  };
  Object.assign(fixture.slots, { 1: 1, 2: court, 3: { name: 'Venue', openTime: '05:00', closeTime: '23:00' }, 4: [court],
    5: { 8: availability }, 6: false, 7: false, 9: court, 10: [] });
  globalThis.__timelineTest = fixture;
  globalThis.window = { addEventListener: (name, callback) => fixture.listeners.set(name, callback), removeEventListener: name => fixture.listeners.delete(name) };
});

test('same stationary cell selects and deselects both halves with an immediate single-slot price', () => {
  let tree = render();
  assert.equal(cell(tree, 6).props['data-state'], 'available');
  tree = click(tree, 6);
  assert.deepEqual(fixture.slots[10], [6, 7]);
  assert.equal(cell(tree, 6).props['aria-pressed'], true);
  assert.equal(cell(tree, 7).props['aria-pressed'], true);
  assert.match(text(tree), /140\.000/);
  assert.equal(total(tree).props.disabled, false);
  tree = click(tree, 6);
  assert.deepEqual(fixture.slots[10], []);
  assert.equal(cell(tree, 6).props['data-state'], 'available');
  assert.equal(cell(tree, 7).props['aria-pressed'], false);
  assert.equal(text(cell(tree, 6)).trim(), '+');
  assert.equal(total(tree).props.disabled, true);
  assert.doesNotMatch(text(tree), /140\.000/);
});

test('same-cell rapid presses cannot lose mouseup or use stale selection before React renders', () => {
  const tree = render();
  const target = cell(tree, 6);
  for (let index = 0; index < 21; index++) {
    target.props.onMouseDown({ button: 0 });
    fixture.listeners.get('mouseup')();
    assert.deepEqual(fixture.slots[10], index % 2 === 0 ? [6, 7] : []);
  }
  assert.equal(cell(render(), 7).props['aria-pressed'], true);
});

test('clicking the other half removes the whole TimeSlotId, not just its 30-minute cell', () => {
  let tree = click(render(), 6);
  tree = click(tree, 7);
  assert.deepEqual(fixture.slots[10], []);
  assert.equal(cell(tree, 6).props['aria-pressed'], false);
  assert.equal(total(tree).props.disabled, true);
});

test('drag expands full groups, deduplicates price, and a repeated mouseup does not toggle again', () => {
  const tree = render();
  cell(tree, 6).props.onMouseDown({ button: 0 });
  cell(tree, 8).props.onMouseEnter();
  fixture.listeners.get('mouseup')();
  fixture.listeners.get('mouseup')();
  assert.deepEqual(fixture.slots[10], [6, 7, 8, 9]);
  const selected = getSelectedBookingSlots(availability, Array.from({ length: 36 }, (_, index) => ({
    start: String(5 + Math.floor(index / 2)).padStart(2, '0') + (index % 2 ? ':30' : ':00'),
    end: String(5 + Math.floor((index + 1) / 2)).padStart(2, '0') + (index % 2 ? ':00' : ':30'),
  })), fixture.slots[10]);
  assert.equal(selected.reduce((sum, slot) => sum + slot.price, 0), 390000);
});

test('keyboard and touch use the same grouped toggle without a synthetic click toggling twice', () => {
  let tree = render();
  cell(tree, 6).props.onClick({ detail: 0 });
  tree = render();
  assert.deepEqual(fixture.slots[10], [6, 7]);
  cell(tree, 6).props.onTouchStart();
  nodes(tree, node => typeof node.props?.onTouchEnd === 'function')[0].props.onTouchEnd();
  cell(tree, 6).props.onClick({ detail: 1 });
  assert.deepEqual(fixture.slots[10], []);
});

test('unavailable cells never expose a plus or selection handlers and loading blocks selection', () => {
  const tree = render();
  assert.equal(cell(tree, 10), undefined);
  const unavailable = nodes(tree, node => node.props?.['data-state'] === 'unavailable');
  assert.ok(unavailable.length > 0);
  assert.ok(unavailable.every(node => !text(node).includes('+') && !node.props.onMouseDown));
  fixture.slots[7] = true;
  const loading = render();
  assert.equal(cell(loading, 6), undefined);
  fixture.listeners.get('mouseup')();
  assert.deepEqual(fixture.slots[10], []);
});

test('group expansion fails closed for unavailable or missing slots', () => {
  const timeline = [{ start: '08:00', end: '08:30' }, { start: '08:30', end: '09:00' }];
  assert.deepEqual(expandBookingCellGroups(availability, timeline, [1]), [0, 1]);
  assert.deepEqual(expandBookingCellGroups([], timeline, [0]), []);
  assert.deepEqual(expandBookingCellGroups(availability, timeline, [2]), []);
});

test('light and dark CSS keep the plus visible and hover only changes available cells', async () => {
  const css = await readFile(new URL('../src/user/pages/court-booking.css', import.meta.url), 'utf8');
  assert.match(css, /--cell-free-bg: #ecfdf5/);
  assert.match(css, /--cell-free-text: #065f46/);
  assert.match(css, /:where\(\.dark, \[data-theme='dark'\]\)/);
  assert.match(css, /--cell-free-bg: #052e24/);
  assert.match(css, /--cell-free-text: #a7f3d0/);
  assert.match(css, /\[data-state='available'\]:hover/);
  assert.doesNotMatch(css, /\[data-state='selected'\]:hover|opacity:|transition:/);
  assert.match(css, /background: #047857;\s+color: #fff;/);
  assert.match(css, /:focus-visible/);
});
