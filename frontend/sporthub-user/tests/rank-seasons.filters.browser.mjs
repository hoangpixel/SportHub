// Mock-only Edge QA. Start rank-seasons.visual.mjs on port 5182 first.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { mkdir, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
const repo = fileURLToPath(new URL('../../..', import.meta.url));
const require = createRequire(path.join(repo, '.local-database/rank-seasons-phase10/tools/package.json'));
const { chromium } = require('playwright');
const { default: AxeBuilder } = require('@axe-core/playwright');
const origin = 'http://localhost:5182';
const folder = path.join(repo, '.local-database/rank-seasons-filter-polish');
await mkdir(folder, { recursive: true });
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const evidence = { origin, version: browser.version(), captures: [], flows: [], failures: [] };
const sportTrigger = page => page.getByRole('combobox', { name: /^Môn thể thao/ });
async function context(viewport = { width: 390, height: 844 }, theme = 'light') {
  const ctx = await browser.newContext({ viewport, colorScheme: theme, locale: 'vi-VN' });
  await ctx.addInitScript(theme => localStorage.setItem('theme', theme), theme);
  await ctx.route('**/*', r => new URL(r.request().url()).origin === origin ? r.continue() : r.abort());
  return ctx;
}
async function shot(page, name, scan = true) {
  const violations = scan ? (await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()).violations : [];
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth > innerWidth);
  await page.screenshot({ path: path.join(folder, name + '.png'), fullPage: true });
  evidence.captures.push({ name, violations, overflow });
  assert.deepEqual(violations, []); assert.equal(overflow, false);
}
async function flow(name, fn) {
  const ctx = await context(), page = await ctx.newPage(); page.setDefaultTimeout(12000);
  const requests = [], errors = [];
  page.on('request', r => { if (r.url().includes('/__fixture/api/')) requests.push({ method: r.method(), url: r.url() }); });
  page.on('pageerror', e => errors.push(e.message));
  try { await fn(page); assert.deepEqual(errors, []); assert.ok(requests.every(r => r.method === 'GET')); evidence.flows.push({ name, passed: true }); }
  catch (e) { evidence.failures.push({ name, error: e.message }); await shot(page, name + '-failed', false); }
  finally { await ctx.close(); }
}
try {
  for (const width of [1440, 768, 390, 320]) for (const theme of ['light', 'dark']) {
    const ctx = await context({ width, height: { 1440: 900, 768: 1024, 390: 844, 320: 700 }[width] }, theme);
    const page = await ctx.newPage();
    await page.goto(origin + '/leaderboard', { waitUntil: 'networkidle' });
    const group = page.getByRole('group', { name: 'Bộ lọc bảng xếp hạng' });
    const season = group.getByRole('combobox', { name: /Chọn mùa giải/ }), sport = sportTrigger(page);
    const a = await season.boundingBox(), b = await sport.boundingBox();
    assert.equal(a.height, 48); assert.equal(b.height, 48);
    if (width >= 768) { assert.equal(a.y, b.y); assert.ok(a.x < b.x); assert.ok(Math.abs(a.width - b.width) < 1); }
    else { assert.ok(a.y < b.y); assert.equal(a.x, b.x); }
    assert.equal(await page.locator('select').count(), 0);
    await shot(page, `filters-${width}-${theme}`);
    await sport.click(); await page.getByRole('combobox', { name: 'Tìm môn thể thao', exact: true }).fill('bong');
    assert.equal(await page.getByRole('option').count(), 2);
    await shot(page, `sports-open-${width}-${theme}`);
    evidence.captures.at(-1).controls = { season: a, sport: b };
    await ctx.close();
  }
  await flow('sport-search-keyboard-focus', async page => {
    await page.goto(origin + '/leaderboard', { waitUntil: 'networkidle' });
    await sportTrigger(page).click(); const input = page.getByRole('combobox', { name: 'Tìm môn thể thao', exact: true });
    await input.fill('BÓNG ĐÁ'); assert.equal(await page.getByRole('option').count(), 1);
    await input.fill('bong da'); assert.equal(await page.getByRole('option', { name: 'Bóng đá', exact: true }).count(), 1);
    await input.press('ArrowDown'); await input.press('Enter');
    await page.getByText('Chưa có mùa hiện tại', { exact: true }).waitFor();
    assert.ok(await sportTrigger(page).evaluate(e => e === document.activeElement));
    await sportTrigger(page).click(); await input.fill('không có môn này');
    await page.getByText('Không tìm thấy môn thể thao phù hợp.', { exact: true }).waitFor();
    await shot(page, 'sports-empty-search'); await input.press('Escape');
    assert.ok(await sportTrigger(page).evaluate(e => e === document.activeElement));
  });
  await flow('sport-loading-error-retry-empty', async page => {
    let release; const gate = new Promise(resolve => release = resolve); let mode = 'loading';
    await page.route('**/__fixture/api/sports', async route => {
      if (mode === 'loading') await gate;
      if (mode === 'error') return route.fulfill({ status: 503, contentType: 'application/json', body: '{}' });
      if (mode === 'empty') return route.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
      return route.fallback();
    });
    await page.goto(origin + '/leaderboard', { waitUntil: 'domcontentloaded' }); await sportTrigger(page).click();
    await page.getByRole('status').waitFor(); await shot(page, 'sports-loading');
    mode = 'error'; release(); await page.getByRole('button', { name: /Thử lại/ }).waitFor(); await shot(page, 'sports-error');
    mode = 'empty'; await page.getByRole('button', { name: /Thử lại/ }).click();
    await page.getByText('Không tìm thấy môn thể thao phù hợp.', { exact: true }).waitFor(); await shot(page, 'sports-empty-api');
  });
  await flow('admin-candidate-runtime-and-manual-void', async page => {
    await page.route('**/__fixture/api/rank-seasons/8/readiness*', async route => {
      const response = await route.fetch(), data = await response.json();
      return route.fulfill({ json: { ...data, candidateGateEligible: true, evidenceConsistent: true, dataReadiness: 'CANDIDATE_READY', findings: [] } });
    });
    await page.goto(origin + '/admin/rank-seasons/8', { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'Kiểm tra điều kiện hủy mùa', exact: true }).click();
    await page.getByText('Đã đạt', { exact: true }).waitFor();
    await page.getByText('Chưa kích hoạt', { exact: true }).waitFor();
    await page.getByRole('button', { name: 'Hủy mùa rỗng', exact: true }).waitFor();
    assert.equal(await page.getByRole('button', { name: /^Chốt mùa$/ }).count(), 0);
    await shot(page, 'candidate-ready-runtime-unavailable-manual-void');
    await page.goto(origin + '/admin/rank-seasons/scheduler', { waitUntil: 'networkidle' });
    await page.getByRole('heading', { name: 'Các thao tác ngoài lịch tự động' }).waitFor();
    await page.getByText(/Quản trị viên có quyền vẫn có thể hủy mùa rỗng thủ công/).waitFor();
    await shot(page, 'scheduler-separate-manual-void');
  });
} finally {
  await writeFile(path.join(folder, 'results.json'), JSON.stringify(evidence, null, 2)); await browser.close();
}
assert.deepEqual(evidence.failures, []);
console.log(JSON.stringify({ folder, captures: evidence.captures.length, flows: evidence.flows.length }));
