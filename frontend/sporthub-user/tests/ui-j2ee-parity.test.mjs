import test, { before, after } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { createServer } from 'vite';
import { loadComponent, render as renderDom } from './helpers/render-component.mjs';

const require = createRequire(import.meta.url), React = require('react');
const { renderToStaticMarkup } = require('react-dom/server');
const { MemoryRouter } = require('react-router-dom');
let server, avatar, player, select, logo, rank, standings, board, sidebar, layout, passwordPage;
before(async () => {
  server = await createServer({ server: { middlewareMode: true, hmr: false }, appType: 'custom' });
  ({default:avatar} = await server.ssrLoadModule('/src/components/shared/avatar-preview.jsx'));
  ({default:player} = await server.ssrLoadModule('/src/components/shared/player-preview.jsx'));
  ({default:select} = await server.ssrLoadModule('/src/components/shared/searchable-select.jsx'));
  ({default:logo} = await server.ssrLoadModule('/src/components/teams/TeamLogo.jsx'));
  ({RankEmblem:rank} = await server.ssrLoadModule('/src/components/shared/rank-emblem.jsx'));
  ({Standings:standings} = await server.ssrLoadModule('/src/components/shared/season-ui.jsx'));
  ({PersonalRankCard:board} = await server.ssrLoadModule('/src/user/pages/leaderboard.jsx'));
  ({default:sidebar} = await server.ssrLoadModule('/src/user/components/account-sidebar.jsx'));
  ({default:layout} = await server.ssrLoadModule('/src/user/components/account-layout.jsx'));
  ({default:passwordPage} = await server.ssrLoadModule('/src/user/pages/change-password.jsx'));
});
after(async () => { await server?.close(); });
const render = (Component, props, path='/') => renderToStaticMarkup(React.createElement(MemoryRouter,{initialEntries:[path]},React.createElement(Component,props)));

test('avatar, player and rank previews share the 175px image area', () => {
  const avatarPreview=avatar({name:'Test'});
  const playerPreview=player({player:{fullName:'Test'}});
  const rankPreview=rank({tier:'IRON'});
  for(const preview of [avatarPreview,playerPreview,rankPreview]){
    assert.equal(preview.type,avatarPreview.type);
    assert.equal(preview.props.pixels,undefined);
  }
  assert.equal(rankPreview.props.preview.props.pixels,175);
});

test('shared preview preserves portal, collision clamp, hover and focus configuration (structural)', () => {
  // Popup is rendered unconditionally in this adapter. This checks configuration, not browser geometry.
  const box = ({children,style}) => React.createElement('div',{style},children);
  const trigger = ({children,openOnHover,onFocus,...props}) => React.createElement('button',{
    'data-hover':String(openOnHover),'data-focus-handler':String(typeof onFocus==='function'),
    'aria-label':props['aria-label']
  },children);
  const positioner = ({children,positionMethod,collisionPadding,className}) => React.createElement('div',{
    'data-position':positionMethod,'data-collision-padding':collisionPadding,className
  },children);
  const {default:Preview} = loadComponent('components/shared/image-preview.jsx',{
    '@base-ui/react/popover':{Popover:{Root:box,Trigger:trigger,Portal:box,Positioner:positioner,Popup:box,Title:box}},
    '@/services/utils':{cn:(...parts)=>parts.filter(Boolean).join(' ')}
  });
  const html=render(Preview,{title:'Test',preview:React.createElement('span',null,'image')});
  for(const value of ['data-image-preview="175"','175px','100vw','100dvh','data-hover="true"','data-focus-handler="true"','data-position="fixed"','data-collision-padding="12"','z-[100]']) assert.ok(html.includes(value),value);
});

test('public player preview excludes an email field while preserving selected-player badge', () => {
  const html=render(player,{player:{fullName:'Public name',email:'private@example.test'},current:true});
  assert.ok(html.includes('Public name'));assert.ok(html.includes('Bạn'));assert.ok(!html.includes('private@example.test'));
  assert.ok(html.includes('shrink-0'));assert.ok(html.includes('truncate'));
});

test('team logo retains the .NET display URL instead of using private storage metadata', () => {
  const html=render(logo,{team:{name:'Team',logoUrl:'private/blob/key',logoDisplayUrl:'https://example.test/display.png'}});
  assert.ok(html.includes('https://example.test/display.png'));assert.ok(!html.includes('private/blob/key'));
  assert.ok(html.includes('Xem logo Team'));
  const missing=render(logo,{team:{name:'Team',logoUrl:'private/blob/key'}});
  assert.ok(!missing.includes('<img'));assert.ok(missing.includes('Không tải được logo'));
});

test('searchable select keeps compact hidden labels, disabled state and actual string IDs', () => {
  let chosen;
  const node=select({options:[{value:12,label:'Bóng đá'}],value:12,label:'Môn',compact:true,hideLabel:true,disabled:true,onChange:value=>chosen=value});
  assert.equal(node.props.value.id,'12');node.props.onChange({id:'12'});assert.equal(chosen,'12');
  const html=render(select,{options:[{value:12,label:'Bóng đá'}],value:12,label:'Môn',compact:true,hideLabel:true,disabled:true,onChange(){}});
  for(const term of ['class="sporthub-select2','sr-only','h-11','disabled=""','Bóng đá'])assert.ok(html.includes(term),term);
});

test('sport loading and read errors disable selection and expose status or retry', async () => {
  let retries = 0;
  const Picker = loadSportPicker();
  for (const props of [{ loading: true }, { error: new Error('offline'), retry: () => retries++ }]) {
    const page = await renderDom(Picker, { ...props, onChange() {} });
    try {
      const control = page.container.querySelector('select[aria-label="Môn thể thao"]');
      assert.equal(control.disabled, true);
      if (props.loading) {
        assert.equal(control.getAttribute('aria-busy'), 'true');
        assert.match(page.container.querySelector('[role="status"]').textContent, /Đang tải danh sách/);
      } else {
        const alert = page.container.querySelector('[role="alert"]');
        assert.match(alert.textContent, /Không thể tải danh sách/);
        await page.event(alert.querySelector('button'), 'click');
        assert.equal(retries, 1);
      }
    } finally {
      await page.cleanup();
    }
  }
});

test('standings retain J2EE column order, centered layout and server-supplied final position', () => {
  const html=render(standings,{historical:true,currentUserId:9,items:[{userId:9,position:7,playerName:'Actual player',rankTier:'IRON',ratingPoints:47,rankedMatches:3,wins:1,losses:1,draws:1}]});
  let previous=-1;for(const label of ['Hạng','Người chơi','Elo cuối mùa','Bậc','Trận','Thắng','Thua','Hòa']){const next=html.indexOf(`>${label}</th>`);assert.ok(next>previous,label);previous=next;}
  for(const term of ['#7','Actual player','Bạn','>47</span>','table-fixed','text-center','30%'])assert.ok(html.includes(term),term);
});

test('personal rank card has exactly one large emblem and no fabricated missing statistics', () => {
  const html=render(board,{rank:{rankTier:'IRON',ratingPoints:23,wins:2,losses:1}});
  assert.equal((html.match(/<img /g)||[]).length,1);assert.ok(html.includes('width="88"'));assert.ok(html.includes('>23</span>'));
  assert.ok(html.includes('độc lập với mùa đang xem'));assert.ok(html.includes('>—</dd>'));
  assert.ok(!render(board,{}).includes('>0</dd>'));
});

test('shared account shell keeps stable width and exactly one active destination per actual route', () => {
  for(const path of ['/profile','/profile/matches','/profile/seasons','/change-password','/my-bookings','/my-teams']){
    const html=render(sidebar,{},path);assert.equal((html.match(/aria-current="page"/g)||[]).length,1,path);
    assert.ok(html.includes('md:w-64'));assert.ok(html.includes('shrink-0'));
  }
  const html=render(layout,{children:React.createElement('p',null,'Content')},'/profile/seasons');
  assert.ok(html.includes('max-w-7xl'));assert.ok(html.includes('md:grid-cols-[256px_minmax(0,1fr)]'));assert.ok(html.includes('<main'));assert.ok(html.includes('Content'));
});
test('password page reuses the same account grid without changing password submission guards',()=>{
  const html=render(passwordPage,{},'/change-password');
  assert.ok(html.includes('max-w-7xl'));assert.ok(html.includes('md:grid-cols-[256px_minmax(0,1fr)]'));
  assert.equal((html.match(/aria-current="page"/g)||[]).length,1);assert.ok(html.includes('Đang kiểm tra trạng thái tài khoản'));assert.ok(!html.includes('<form'));
});

function loadSportPicker() {
  return loadComponent('components/shared/sport-picker.jsx', {
    '@/components/ui/button': { Button: ({ children, variant, ...props }) => React.createElement('button', props, children) },
    '@/services/utils': { cn: (...parts) => parts.filter(Boolean).join(' ') },
  }).SportPicker;
}

test('Sport Picker selects with the keyboard and rejects unmatched text in the Select2 portal', async () => {
  const selections = [];
  const sports = [{ id: '6', name: 'Bóng đá' }, { id: '8', name: 'Cầu lông' }];
  const Picker = loadSportPicker();
  function Subject() {
    const [value, setValue] = React.useState(null);
    function choose(sport) {
      setValue(sport);
      selections.push(sport);
    }
    return React.createElement(Picker, { sports, value, onChange: choose });
  }
  const page = await renderDom(Subject);
  try {
    const { document } = page.window;
    const trigger = page.container.querySelector('[role="combobox"]');
    const results = () => [...document.querySelectorAll('.select2-results__option--selectable')];

    async function search(term) {
      await page.event(trigger, 'mousedown', { button: 0, which: 1 });
      assert.equal(trigger.getAttribute('aria-expanded'), 'true');
      const input = document.querySelector('input[aria-label="Tìm môn thể thao"]');
      assert.ok(input);
      assert.equal(page.container.contains(input), false);
      await press(input, term[0], term.charCodeAt(0));
      input.value = term;
      await page.event(input, 'input');
      return input;
    }

    async function press(input, key, code) {
      await React.act(async () => {
        const event = new page.window.KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
        Object.defineProperty(event, 'which', { value: code });
        input.dispatchEvent(event);
      });
    }

    const matched = await search('bong da');
    assert.deepEqual(results().map((option) => option.textContent), ['Bóng đá']);
    await press(matched, 'ArrowDown', 40);
    await press(matched, 'Enter', 13);
    assert.deepEqual(selections, [sports[0]]);

    const unmatched = await search('unknown');
    assert.equal(results().length, 0);
    await press(unmatched, 'Enter', 13);
    await press(unmatched, 'Escape', 27);
    assert.equal(trigger.getAttribute('aria-expanded'), 'false');
    assert.deepEqual(selections, [sports[0]]);
  } finally {
    await page.cleanup();
  }
});