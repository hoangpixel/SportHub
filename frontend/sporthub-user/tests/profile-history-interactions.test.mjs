import test,{before,after,beforeEach} from 'node:test';
import assert from 'node:assert/strict';
import {createServer} from 'vite';
import {createRequire} from 'node:module';
const require=createRequire(import.meta.url),React=require('react');
let server,ui,SeasonPicker,SportPicker,SeasonPager,fixture;
before(async()=>{
  server=await createServer({server:{middlewareMode:true,hmr:false},appType:'custom',plugins:[{
    name:'history-component-state-adapter',enforce:'pre',
    transform(code,id){if(id.replaceAll('\\','/').endsWith('/user/pages/profile-history.jsx'))return code.replace("from 'react'","from 'history-test-state'").replace("from '@/components/shared/season-ui'","from 'history-test-read'");},
    resolveId(id){if(id.startsWith('history-test-'))return '\0'+id;},
    load(id){if(id==='\0history-test-state')return 'export const useState=v=>globalThis.__historyTest.useState(v);';
      if(id==='\0history-test-read')return `export {ReadState,SeasonPager,SeasonStatus} from '/src/components/shared/season-ui.jsx';export const useSeasonRead=(read,deps)=>globalThis.__historyTest.read(read,deps);`;}
  }]});
  ui=await server.ssrLoadModule('/src/user/pages/profile-history.jsx');
  ({SeasonPicker}=await server.ssrLoadModule('/src/components/shared/season-picker.jsx'));
  ({SportPicker}=await server.ssrLoadModule('/src/components/shared/sport-picker.jsx'));
  ({SeasonPager}=await server.ssrLoadModule('/src/components/shared/season-ui.jsx'));
});
after(async()=>{await server?.close();delete globalThis.__historyTest;});
beforeEach(()=>{
  fixture={states:[],cursor:0,reads:[]};
  fixture.useState=initial=>{const i=fixture.cursor++;if(!(i in fixture.states))fixture.states[i]=initial;return [fixture.states[i],v=>fixture.states[i]=typeof v==='function'?v(fixture.states[i]):v];};
  fixture.read=(read,deps)=>{fixture.reads.push({read,deps});return {data:null,loading:false,error:null,retry(){}};};
  globalThis.__historyTest=fixture;
});
function flatten(el,all=[]){if(!React.isValidElement(el))return all;all.push(el);React.Children.forEach(el.props.children,e=>flatten(e,all));return all;}
function tree(mode='seasons',onSportChange=()=>{}){fixture.cursor=0;return flatten(ui.SportAccountHistory({mode,sportId:1,sports:[{id:1,name:'Football'},{id:2,name:'Tennis'}],onSportChange}));}
test('season change resets pagination and expanded detail then queries the selected season scope',()=>{
  let all=tree();fixture.states[1]=3;fixture.states[2]={season:{id:99}};
  const chosen={id:2,sportId:1,name:'Mùa 2',status:'CLOSED'};
  all.find(e=>e.type===SeasonPicker).props.onChange(chosen);
  assert.equal(fixture.states[1],1);assert.equal(fixture.states[2],null);
  fixture.reads=[];all=tree();assert.equal(all.find(e=>e.type===SeasonPicker).props.value,chosen);
  assert.deepEqual(fixture.reads[1].deps,[1,2]);
  all.find(e=>e.type===SeasonPicker).props.onChange(null);
  fixture.reads=[];tree();assert.equal(fixture.reads[2].deps[1],undefined);
});
test('sport selector forwards the actual selected sport identifier',()=>{
  let selected;const all=tree('seasons',id=>{selected=id;});
  all.find(e=>e.type===SportPicker).props.onChange({id:2,name:'Tennis'});
  assert.equal(selected,'2');
  all.find(e=>e.type===SportPicker).props.onChange(null);assert.equal(selected,'');
});
test('changing sport remounts the season selection scope instead of retaining another sport season',()=>{
  fixture.read=()=>({data:[{id:1,name:'Football'},{id:2,name:'Tennis'}],loading:false,error:null,retry(){}});
  fixture.cursor=0;let all=flatten(ui.default({mode:'seasons'}));
  const initial=all.find(e=>e.type===ui.SportAccountHistory);assert.equal(initial.props.sportId,'');
  initial.props.onSportChange('2');fixture.cursor=0;all=flatten(ui.default({mode:'seasons'}));
  const changed=all.find(e=>e.type===ui.SportAccountHistory);assert.equal(changed.props.sportId,'2');assert.notEqual(changed.key,initial.key);
  changed.props.onSportChange('');fixture.cursor=0;all=flatten(ui.default({mode:'seasons'}));assert.equal(all.find(e=>e.type===ui.SportAccountHistory).props.sportId,'');
});
test('pagination and detail actions forward selected entries without submitting any API mutation',()=>{
  const entries=Array.from({length:11},(_,i)=>({season:{id:i+1,name:`Mùa ${i+1}`,status:'CLOSED',sportId:1},dataStatus:'FINAL',final:{position:1,ratingPoints:47,rankTier:'IRON'}}));
  let page=1,detail=null;
  const all=flatten(ui.SeasonHistoryTable({entries,page,onPage:n=>{page=n;},onDetail:e=>{detail=e;}}));
  const pager=all.find(e=>e.type===SeasonPager);pager.props.onPage(2);assert.equal(page,2);
  const action=all.find(e=>e.props['aria-label']==='Xem chi tiết Mùa 1');action.props.onClick();assert.equal(detail,entries[0]);
});
test('season details open a centered 720px Dialog and close without changing season evidence',()=>{
  const entry={season:{id:9,sportId:1,name:'Mùa đã chốt',status:'CLOSED'},dataStatus:'FINAL',final:{position:2,ratingPoints:47,rankTier:'IRON',rankedMatches:3,wins:2,losses:1,draws:0,nextSeasonInitialRating:23}};
  tree();fixture.states[2]=entry;const all=tree();
  const dialog=all.find(e=>e.type?.name==='Dialog');assert.equal(dialog.props.open,true);
  assert.ok(all.find(e=>e.type?.name==='DialogContent').props.className.includes('720px'));
  assert.ok(!all.some(e=>e.type==='section'&&e.props['aria-label']==='Chi tiết mùa đã chọn'));
  dialog.props.onOpenChange(false);assert.equal(fixture.states[2],null);assert.equal(entry.final.ratingPoints,47);assert.equal(entry.final.nextSeasonInitialRating,23);
});
