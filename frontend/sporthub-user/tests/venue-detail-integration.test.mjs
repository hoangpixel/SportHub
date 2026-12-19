import test from 'node:test';
import assert from 'node:assert/strict';
import {act} from 'react';
import {loadComponent, render, element, wrapper, icons} from './helpers/render-component.mjs';
import { courtStatusOptions, editableCourtStatus } from '../src/services/court-contract.mjs';

async function page(allowed, update) {
  const blocks = names => Object.fromEntries(names.split(' ').map(name => [name, wrapper]));
  const service = new Proxy({
    getManagedVenue: async () => ({id:7,name:'Synthetic venue',isActive:true,description:'',ownerName:'Synthetic owner',imageUrl:'/synthetic.png'}),
    getOwnerCourts: async () => [], getSports: async () => [], getCourtPrices: async () => [],
    getAllFacilitiesCatalog: () => [{id:1,name:'Synthetic facility'}],
    syncVenueFacilitiesFromDescription: () => [], updateVenueSafe:update,
    apiError:error=>error.message, packVenueDescriptionWithFacilities:(_,items)=>JSON.stringify(items),
  }, {get:(object,key)=>key in object?object[key]:()=>''});
  const {default:Page}=loadComponent('admin/pages/venue-detail.jsx', {
    'react-router-dom':{useParams:()=>({id:'7'}),Link:({children})=>element('a',null,children)},
    'lucide-react':icons,
    '@/services/authz':{hasPermission:()=>allowed,hasRole:roles=>roles.includes('OWNER')},
    '@/services/venue-map.mjs':{venueCoordinatePayload:()=>({})},
    '@/services/court-contract.mjs':{courtStatusOptions,editableCourtStatus},
    '@/services/timeSlotService':{getActiveManagedTimeSlots:async()=>[]},
    '@/services/venueService':service,
    '@/services/utils':{cn:(...parts)=>parts.filter(Boolean).join(' ')},
    '@/services/toast':{showToast:()=>{},confirmDeleteAlert:async()=>false},
    '@/components/ui/button':{Button:({children,asChild,variant,size,...props})=>asChild?children:element('button',props,children)},
    '@/components/ui/input':{Input:props=>element('input',props)},
    '@/components/ui/card':blocks('Card CardContent CardHeader CardTitle CardDescription'),
    '@/components/ui/tabs':blocks('Tabs TabsContent TabsList TabsTrigger'),
    '@/components/ui/table':blocks('Table TableBody TableCell TableHead TableHeader TableRow'),
    '@/components/ui/avatar':blocks('Avatar AvatarFallback'),
    '@/components/ui/switch':{Switch:()=>null},
    '@/components/shared':{StatusBadge:wrapper,Stars:()=>null,courtStatusMeta:{},venueStatusMeta:{},FormModal:()=>null},
    '@/components/shared/venue-rating':{VenueRating:()=>null},
    '@/services/reviewService':{getManagedVenueReviews:()=>{throw new Error('Unexpected review fetch in facility-only fixture');}},
    '@/components/ui/dialog':blocks('Dialog DialogContent DialogDescription DialogHeader DialogTitle'),
    '@/admin/components/schedule/court-configuration':{CourtConfiguration:()=>null},
    '@/admin/components/venue-operations':{VenueStaffManager:()=>null,CourtOperations:()=>null},
    './venue-detail.css':{},
  });
  const view=await render(Page);await view.flush();return view;
}

test('merged venue page loads without writes, serializes facility actions and releases lock after rejection',async()=>{
  let calls=0,reject;
  const view=await page(true,()=>{calls++;return calls===1?new Promise((_,fail)=>{reject=fail;}):Promise.resolve(true);});
  try {
    assert.equal(calls,0);
    const enable=[...view.container.querySelectorAll('button')].find(b=>b.textContent.trim()==='Bật tất cả');
    await view.event(enable,'click');await view.event(enable,'click');
    assert.equal(calls,1);assert.equal(view.container.querySelector('fieldset').disabled,true);
    await act(async()=>reject(new Error('Synthetic rejected grant')));
    assert.equal(view.container.querySelector('fieldset').disabled,false);
    assert.match(view.container.querySelector('[role="alert"]').textContent,/Synthetic rejected grant/);
    await view.event(enable,'click');assert.equal(calls,2);
    assert.equal(view.container.querySelector('fieldset').disabled,false);
  } finally {await view.cleanup();}
});

test('merged venue page disables writes without explicit permissions',async()=>{
  let calls=0;const view=await page(false,async()=>{calls++;});
  try {
    assert.equal(view.container.querySelector('fieldset').disabled,true);
    for(const label of ['Chỉnh sửa cơ sở','Thêm sân mới']){
      const button=[...view.container.querySelectorAll('button')].find(b=>b.textContent.trim()===label);
      assert.equal(button.disabled,true);await view.event(button,'click');
    }
    assert.equal(calls,0);
  } finally {await view.cleanup();}
});
