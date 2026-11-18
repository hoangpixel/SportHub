import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { mkdir, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
import { monitoringFlows } from './rank-seasons.monitoring-flows.mjs';
const repo = fileURLToPath(new URL('../../..', import.meta.url));
const require = createRequire(path.join(repo, '.local-database/rank-seasons-phase10/tools/package.json'));

const {
  chromium
} = require('playwright');

const {
  default: AxeBuilder
} = require('@axe-core/playwright');

const before = process.argv.includes('--before');
const origin = process.env.SPORTHUB_MONITORING_ORIGIN || 'http://localhost:5179';
assert.ok(['http://localhost:5179', 'http://localhost:5181'].includes(origin), 'Fixture loopback origins only');
const releaseRun=process.env.SPORTHUB_RELEASE_QA_RUN;
assert.ok(!releaseRun || /^[a-zA-Z0-9_-]+$/.test(releaseRun),'QA run must be a single directory name');
const folder = releaseRun ? path.join(repo,'.local-database/rank-seasons-phase14',releaseRun,'monitoring') : path.join(repo, '.local-database/rank-seasons-phase10-1', before ? 'before' : 'after');

await mkdir(folder, {
  recursive: true
});

const browser = await chromium.launch({
  channel: 'msedge',
  headless: true
});

const results = [];
let flows = [];

try {
  for (const theme of process.env.SPORTHUB_MONITORING_FLOWS_ONLY ? [] : before ? ['light'] : ['light', 'dark']) for (const viewport of before ? [{
    width: 1440,
    height: 900
  }, {
    width: 390,
    height: 844
  }] : [{
    width: 1440,
    height: 900
  }, {
    width: 768,
    height: 1024
  }, {
    width: 390,
    height: 844
  }, {
    width: 320,
    height: 700
  }]) for (const route of ['readiness', 'scheduler']) {
    const context = await browser.newContext({
      viewport,
      locale: 'vi-VN',
      timezoneId: 'Asia/Bangkok',
      colorScheme: theme
    });

    await context.addInitScript(theme => localStorage.setItem('theme', theme), theme);
    await context.route('**/*', r => new URL(r.request().url()).origin === origin ? r.continue() : r.abort());
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));

    await page.goto(`${origin}/admin/rank-seasons/${route}`, {
      waitUntil: 'networkidle'
    });

    assert.equal(new URL(page.url()).origin, origin);
    const name = `${route}-${theme}-${viewport.width}`;

    await page.screenshot({
      path: path.join(folder, name + '.png'),
      fullPage: true
    });

    const overflow = await page.evaluate(() => document.documentElement.scrollWidth > innerWidth);

    const axe = before ? null : await new AxeBuilder({
      page
    }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();

    results.push({
      name,
      overflow,
      errors,

      violations: axe?.violations.map(v => ({
        id: v.id,
        nodes: v.nodes.map(n => n.target)
      }))
    });

    if (!before) {
      assert.equal(overflow, false, name);
      assert.deepEqual(errors, [], name);
      assert.deepEqual(axe.violations, [], name);
    }

    await context.close();
  }

  if (!before) flows = await monitoringFlows({
    browser,
    origin,
    folder,
    AxeBuilder
  });
} catch (e) {
  flows = e.monitoringResults || flows;
  throw e;
} finally {
  await writeFile(
    path.join(folder, process.env.SPORTHUB_MONITORING_FLOWS_ONLY ? 'flows.json' : 'results.json'),
    JSON.stringify({
      version: browser.version(),
      origin,
      results,
      flows
    }, null, 2)
  );

  await browser.close();
}

console.log(JSON.stringify({
  folder,
  captures: results.length
}));
