import assert from 'node:assert/strict';
import path from 'node:path';

// Only fake data on the loopback fixture origin. Never calls the application API.
export async function monitoringFlows(
  {
    browser,
    origin,
    folder,
    AxeBuilder
  }
) {
  const results = [];
  const api = origin + '/__fixture/api';

  async function flow(
    name,
    test,
    {
      width = 390,
      height = 844,
      theme = 'light'
    } = {}
  ) {
    const context = await browser.newContext({
      viewport: {
        width,
        height
      },

      locale: 'vi-VN',
      timezoneId: 'Asia/Bangkok',
      colorScheme: theme
    });

    await context.addInitScript(theme => localStorage.setItem('theme', theme), theme);
    await context.route('**/*', r => new URL(r.request().url()).origin === origin ? r.continue() : r.abort());
    const page = await context.newPage();
    page.setDefaultTimeout(10000);
    const errors = [], requests = [];
    page.on('pageerror', e => errors.push(e.message));

    page.on('request', r => {
      if (r.url().startsWith(api)) requests.push({
        method: r.method(),
        path: new URL(r.url()).pathname,
        query: new URL(r.url()).search
      });
    });

    const shot = async suffix => page.screenshot({
      path: path.join(folder, `${name}-${suffix}.png`),
      fullPage: true
    });

    const goto = async (route, waitUntil = 'networkidle') => {
      await page.goto(origin + route, {
        waitUntil
      });

      assert.equal(new URL(page.url()).origin, origin);
    };

    try {
      await test({
        page,
        context,
        requests,
        shot,
        goto
      });

      assert.deepEqual(errors, []);
      assert.ok(!requests.some(r => r.method !== 'GET'), 'Monitoring must never mutate');
      assert.equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false);

      const axe = await new AxeBuilder({
        page
      }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();

      assert.deepEqual(axe.violations, []);
      await shot('final');

      results.push({
        name,
        passed: true,
        requests
      });

      console.log('PASS ' + name);
    } catch (e) {
      await shot('failed');

      results.push({
        name,
        passed: false,
        error: e.message,
        requests
      });

      throw Object.assign(e, {
        monitoringResults: results
      });
    } finally {
      await context.close();
    }
  }

  const json = (route, data, status = 200) => route.fulfill({
    status,
    contentType: 'application/json',
    body: JSON.stringify(data)
  });

  const ready = (page = 1) => ({
    capturedAtUtc: '2026-11-17T03:00:00Z',
    dataReadiness: 'BLOCKED_OR_UNPROVEN',
    total: 11,
    page,
    size: 10,

    items: [{
      id: page === 1 ? 3 : 4,
      seasonCount: 2,
      matchCount: 8,
      installationProfile: 'LEGACY_OR_UNVERIFIABLE',
      dataReadiness: page === 1 ? 'BLOCKED_PENDING_MATCH' : 'NEW_READINESS_CODE',
      findingCount: 1,

      findings: [{
        code: page === 1 ? 'MISSING_ENROLLMENT' : 'NEW_FINDING_CODE',
        detail: 'Raw English technical detail',
        blocksEvidence: true
      }]
    }]
  });

  const scheduler = {
    enabled: true,
    pollIntervalSeconds: 75,
    batchSize: 17,
    instanceId: 'fixture-server-'.repeat(20),
    lastTick: null,
    productionFinalizeEnabled: false
  };

  await flow('readiness-loading-error-retry-page-refresh', async (
    {
      page,
      requests,
      shot,
      goto
    }
  ) => {
    let release;
    const gate = new Promise(resolve => release = resolve);
    let mode = 'loading';

    await page.route(api + '/rank-seasons/readiness*', async route => {
      if (mode === 'loading') {
        await gate;
        return json(route, {}, 500);
      }

      return json(route, ready(Number(new URL(route.request().url()).searchParams.get('page') || 1)));
    });

    await goto('/admin/rank-seasons/readiness', 'domcontentloaded');

    await page.getByRole('status').filter({
      hasText: 'Đang tải dữ liệu mùa'
    }).waitFor();

    await shot('loading');
    release();
    await page.getByRole('alert').waitFor();
    await shot('error');
    mode = 'ok';

    await page.getByRole('button', {
      name: 'Thử lại',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Cầu lông',
      exact: true
    }).waitFor();

    assert.ok((await page.locator('main').innerText()).includes('Chỉ tính các môn trên trang này'));

    const disclosure = page.locator('summary').filter({
      hasText: 'Xem chi tiết kiểm tra môn'
    });

    await disclosure.focus();
    await page.keyboard.press('Enter');

    await page.getByText('Thiếu dữ liệu xếp hạng đầu mùa', {
      exact: true
    }).waitFor();

    assert.ok(!(await page.locator('main').innerText()).includes('Raw English'));

    const technical = page.locator('summary').filter({
      hasText: 'Thông tin kỹ thuật'
    }).first();

    await technical.focus();
    await page.keyboard.press('Enter');
    await page.getByText(/Raw English technical detail/).waitFor();
    await shot('expanded');

    await page.getByRole('button', {
      name: 'Sau',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Bóng đá',
      exact: true
    }).waitFor();

    assert.ok((await page.locator('main').innerText()).includes('Chưa đủ thông tin để xác minh'));
    const count = requests.filter(r => r.path.endsWith('/readiness')).length;

    await page.getByRole('button', {
      name: 'Kiểm tra lại',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Bóng đá',
      exact: true
    }).waitFor();

    assert.equal(requests.filter(r => r.path.endsWith('/readiness')).length, count + 1);
    assert.ok(requests.at(-1).query.includes('page=2'));

    await page.getByRole('button', {
      name: 'Trước',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Cầu lông',
      exact: true
    }).waitFor();

    assert.equal(await page.getByRole('button', {
      name: /chốt|reset|bật|hủy mùa/i
    }).count(), 0);
  }, {
    width: 320,
    height: 700,
    theme: 'dark'
  });

  await flow('readiness-empty-sport-error-verified', async (
    {
      page,
      shot,
      goto
    }
  ) => {
    let data = {
          capturedAtUtc: '2026-11-17T03:00:00Z',
          dataReadiness: 'NOT_ESTABLISHED_NO_DATA',
          total: 0,
          page: 1,
          size: 10,
          items: []
        },
        sportFail = true;

    await page.route(api + '/rank-seasons/readiness*', r => json(r, data));

    await page.route(api + '/sports*', r => json(r, sportFail ? {} : [{
      id: 3,
      name: 'Cầu lông'
    }], sportFail ? 500 : 200));

    await goto('/admin/rank-seasons/readiness');

    await page.getByRole('heading', {
      name: 'Chưa có dữ liệu mùa giải để kiểm tra.'
    }).waitFor();

    await shot('no-sports');
    sportFail = false;

    await page.getByRole('button', {
      name: 'Tải lại tên môn'
    }).click();

    await page.getByRole('button', {
      name: 'Tải lại tên môn'
    }).waitFor({
      state: 'hidden'
    });

    data = {
      ...data,
      total: 1,

      items: [{
        id: 3,
        seasonCount: 0,
        matchCount: 0,
        findingCount: 0,
        dataReadiness: 'NOT_ESTABLISHED_NO_DATA',
        findings: []
      }]
    };

    await page.getByRole('button', {
      name: 'Kiểm tra lại',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Cầu lông',
      exact: true
    }).waitFor();

    await shot('no-seasons');

    data = {
      ...data,
      dataReadiness: 'EVIDENCE_CONSISTENT',

      items: [{
        ...data.items[0],
        seasonCount: 1,
        dataReadiness: 'EVIDENCE_CONSISTENT'
      }]
    };

    await page.getByRole('button', {
      name: 'Kiểm tra lại',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Dữ liệu xác minh nhất quán',
      exact: true
    }).waitFor();

    assert.ok((await page.locator('main').innerText()).includes('chưa được kích hoạt'));
  });

  await flow('scheduler-enabled-no-tick-outcomes-error', async (
    {
      page,
      shot,
      goto
    }
  ) => {
    let data = scheduler, status = 200;
    await page.route(api + '/rank-seasons/scheduler', r => json(r, data, status));
    await goto('/admin/rank-seasons/scheduler');

    await page.getByRole('heading', {
      name: 'Lịch tự động đang hoạt động',
      exact: true
    }).waitFor();

    assert.ok((await page.locator('main').innerText()).includes('Chưa ghi nhận lần kiểm tra tự động nào.'));
    await shot('no-tick');

    data = {
      ...scheduler,

      lastTick: {
        startedAtUtc: '2026-11-17T02:00:00Z',
        completedAtUtc: '2026-11-17T02:01:00Z',
        cancelled: true,

        items: [
          'Transitioned',
          'AlreadyActive',
          'AlreadyClosing',
          'OVERDUE_REQUIRES_REVIEW',
          'BLOCKED_PRECONDITION',
          'BLOCKED_NOT_FOUND',
          'BLOCKED_ERROR',
          'NEW_OUTCOME'
        ].map((outcome, i) => ({
          seasonId: i + 1,
          sportId: 3,
          action: i === 0 ? 'CLOSE' : 'ACTIVATE',
          outcome,
          changed: i === 0
        }))
      }
    };

    await page.getByRole('button', {
      name: 'Kiểm tra lại',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Mùa đang đối soát',
      exact: true
    }).waitFor();

    assert.ok(!(await page.locator('main').innerText()).includes('NEW_OUTCOME'));
    await shot('outcomes');
    await page.locator('summary').last().click();
    await page.getByText(/fixture-server-fixture-server/).waitFor();
    await shot('long-instance-expanded');
    status = 500;

    await page.getByRole('button', {
      name: 'Kiểm tra lại',
      exact: true
    }).click();

    await page.getByRole('alert').waitFor();
    status = 200;

    data = {
      ...scheduler,
      enabled: false
    };

    await page.getByRole('button', {
      name: 'Thử lại',
      exact: true
    }).click();

    await page.getByRole('heading', {
      name: 'Lịch tự động đang tắt',
      exact: true
    }).waitFor();

    assert.equal(await page.locator('main button').count(), 1);
    assert.equal(await page.getByRole('switch').count(), 0);
  }, {
    width: 320,
    height: 700,
    theme: 'dark'
  });

  for (const route of ['readiness', 'scheduler']) {
    await flow(route + '-keyboard-drawer', async (
      {
        page,
        goto
      }
    ) => {
      await goto('/admin/rank-seasons/' + route);

      const refresh = page.getByRole('button', {
        name: 'Kiểm tra lại',
        exact: true
      });

      await refresh.focus();
      await page.keyboard.press('Shift+Tab');
      await page.keyboard.press('Tab');
      assert.equal(await refresh.evaluate(e => e === document.activeElement), true);

      const focus = await refresh.evaluate(e => ({
        outline: getComputedStyle(e).outlineStyle,
        shadow: getComputedStyle(e).boxShadow
      }));

      assert.ok(focus.outline !== 'none' || focus.shadow !== 'none');

      await page.getByRole('button', {
        name: 'Mở menu',
        exact: true
      }).click();

      const dialog = page.getByRole('dialog', {
        name: 'Menu quản trị'
      });

      await dialog.waitFor();

      for (const key of ['Tab', 'Shift+Tab']) for (let n = 0; n < 14; n++) {
        await page.keyboard.press(key);
        assert.ok(await dialog.evaluate(e => e.contains(document.activeElement)));
      }

      await page.keyboard.press('Escape');

      await dialog.waitFor({
        state: 'hidden'
      });

      assert.equal(await page.getByRole('button', {
        name: 'Mở menu',
        exact: true
      }).evaluate(e => e === document.activeElement), true);
    });

    for (const auth of ['anonymous', 'expired', 'user', 'admin-denied']) await flow(route + '-permission-' + auth, async (
      {
        page,
        requests,
        goto
      }
    ) => {
      await goto(`/admin/rank-seasons/${route}?fixtureAuth=${auth}`);
      assert.ok(!requests.some(r => r.path.includes('/rank-seasons/')));

      assert.equal(await page.getByRole('button', {
        name: 'Kiểm tra lại',
        exact: true
      }).count(), 0);
    });
  }

  return results;
}
