import test, { before, after } from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { createServer } from 'vite';
import { loadComponent, render as renderDom } from './helpers/render-component.mjs';

const require = createRequire(import.meta.url), React = require('react');
const { renderToStaticMarkup } = require('react-dom/server');
const { MemoryRouter } = require('react-router-dom');
let server, avatar, player, select, logo, rank, standings, board, sidebar, layout, sportPicker, passwordPage;
before(async () => {
  server = await createServer({ server: { middlewareMode: true, hmr: false }, appType: 'custom' });
  ({default:avatar} = await server.ssrLoadModule('/src/components/shared/avatar-preview.jsx'));
  ({default:player} = await server.ssrLoadModule('/src/components/shared/player-preview.jsx'));
  ({default:select} = await server.ssrLoadModule('/src/components/shared/searchable-select.jsx'));
  ({SportPicker:sportPicker} = await server.ssrLoadModule('/src/components/shared/sport-picker.jsx'));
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
  for(const term of ['role="combobox"','sr-only','h-11','disabled=""','Bóng đá'])assert.ok(html.includes(term),term);
});

test('sport loading and read errors keep the popup reachable for status and explicit retry', () => {
  for(const props of [{loading:true},{error:new Error('offline'),retry(){}}]){
    const html=render(sportPicker,{...props,onChange(){}});
    assert.ok(html.includes('role="combobox"'));assert.ok(!html.includes('disabled=""'));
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

test('actual Base UI combobox selects by keyboard and rejects unmatched free text in a portal', async () => {
  let selected=null, ActualPicker;
  const previous=new Map();
  function Subject() {
    // JSDOM covers keyboard/portal behavior, not native browser sizing or touch geometry.
    for(const key of ['Element','Node','getComputedStyle','requestAnimationFrame','cancelAnimationFrame'])if(!previous.has(key)){
      previous.set(key,Object.getOwnPropertyDescriptor(globalThis,key));
      const value=key==='requestAnimationFrame' ? callback=>setTimeout(()=>callback(performance.now()),0) : key==='cancelAnimationFrame' ? id=>clearTimeout(id) : key==='getComputedStyle' ? window.getComputedStyle.bind(window) : window[key];
      Object.defineProperty(globalThis,key,{configurable:true,writable:true,value});
    }
    // ReactDOM was imported before JSDOM by the existing preload, so its input fallback
    // uses propertychange. Adapt only this test DOM; production uses native browser input.
    window.HTMLElement.prototype.attachEvent=function(name,handler){this.addEventListener(name.slice(2),handler);};
    window.HTMLElement.prototype.detachEvent=function(name,handler){this.removeEventListener(name.slice(2),handler);};
    if(!ActualPicker)({SportPicker:ActualPicker}=loadComponent('components/shared/sport-picker.jsx',{
      '@base-ui/react/combobox':require('@base-ui/react/combobox'),
      'lucide-react':{Check:()=>null,ChevronDown:()=>null,Search:()=>null},
      '@/components/ui/button':{Button:({children,...props})=>React.createElement('button',props,children),buttonVariants:()=>''},
      '@/services/utils':{cn:(...parts)=>parts.filter(Boolean).join(' ')}
    }));
    return React.createElement(ActualPicker,{sports:[{id:'6',name:'Bóng đá'},{id:'8',name:'Cầu lông'}],onChange:value=>selected=value});
  }
  const page=await renderDom(Subject);
  try {
    const trigger=page.container.querySelector('[role="combobox"]');
    await React.act(async()=>trigger.click());await page.flush();
    let input=page.window.document.querySelector('input[aria-label="Tìm môn thể thao"]');assert.ok(input);
    assert.ok(!page.container.contains(input),'dropdown is portalled outside the containing layout');
    const valueSetter=Object.getOwnPropertyDescriptor(page.window.HTMLInputElement.prototype,'value').set;
    const type=value=>React.act(async()=>{valueSetter.call(input,value);const event=new page.window.Event('propertychange',{bubbles:true});Object.defineProperty(event,'propertyName',{value:'value'});input.dispatchEvent(event);});
    await type('bong da');
    await page.flush();
    assert.equal(page.window.document.querySelectorAll('[role="option"]').length,1);
    assert.ok(page.window.document.querySelector('[role="option"]').textContent.includes('Bóng đá'));
    await React.act(async()=>{input.dispatchEvent(new page.window.KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true}));});
    await React.act(async()=>{input.dispatchEvent(new page.window.KeyboardEvent('keydown',{key:'Enter',bubbles:true}));});
    await page.flush();assert.equal(selected?.id,'6');
    await React.act(async()=>trigger.click());await page.flush();input=page.window.document.querySelector('input[aria-label="Tìm môn thể thao"]');
    await type('unknown');
    await page.flush();assert.equal(page.window.document.querySelectorAll('[role="option"]').length,0);
    await React.act(async()=>{input.dispatchEvent(new page.window.KeyboardEvent('keydown',{key:'Enter',bubbles:true}));input.dispatchEvent(new page.window.KeyboardEvent('keydown',{key:'Escape',bubbles:true}));});
    assert.equal(selected.id,'6');
  } finally {
    await page.cleanup();for(const[key,descriptor]of previous){if(descriptor)Object.defineProperty(globalThis,key,descriptor);else delete globalThis[key];}
  }
});
