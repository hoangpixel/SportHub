import { useEffect, useId, useRef, useState } from 'react';
import { Combobox } from '@base-ui/react/combobox';
import { Check, ChevronDown, Search, X } from 'lucide-react';
import { Button, buttonVariants } from '@/components/ui/button';
import { seasonService as api } from '@/services/seasonService';
import { seasonLabels } from '@/services/season-contract';
import { ReadState, SeasonPager, useSeasonRead } from './season-ui';
import { cn } from '@/services/utils';

export function seasonOptionLabel(season) {
  return `Mùa ${season.seasonNumber} — ${season.name} · ${Object.hasOwn(seasonLabels,season.status)?seasonLabels[season.status]:'Chưa xác định trạng thái'}`;
}

// Remote filtering, bounded pages, and a controlled selected object independent of option pages.
export function SeasonPicker({ sportId, value, onChange, resetLabel='Về mùa hiện tại', placeholder='Mùa hiện tại', hint, loadSeasons, includeSportName=false }) {
  const labelId=useId(), valueId=useId(), hintId=useId();
  const trigger=useRef(null), input=useRef(null);
  const [open,setOpen]=useState(false), [query,setQuery]=useState('');
  const [request,setRequest]=useState({search:'',page:1});
  useEffect(()=>{
    const timer=setTimeout(()=>setRequest({search:query.trim(),page:1}),250);
    return ()=>clearTimeout(timer);
  },[query]);
  const state=useSeasonRead(()=>open?(loadSeasons?loadSeasons({search:request.search||undefined,page:request.page,size:20}):api.seasons(sportId,{search:request.search || undefined,page:request.page,size:20})):null,[sportId,open,request.search,request.page,loadSeasons]);
  const searching=query.trim()!==request.search;
  const loading=open && (searching || state.loading);
  const options=loading || state.error ? [] : state.data?.items || [];
  const choose=season=>{onChange(season);setOpen(false);};
  const changeOpen=next=>{setOpen(next);if(next){setQuery('');setRequest({search:'',page:1});}};

  return <div className="space-y-2 min-w-0">
    <span id={labelId} className="text-sm font-semibold">Chọn mùa giải</span>
    <Combobox.Root items={options} value={value} onValueChange={choose} open={open} onOpenChange={changeOpen}
      filter={null} inputValue={query} onInputValueChange={(text,event)=>{if(['input-change','input-clear'].includes(event.reason))setQuery(text);}}
      itemToStringLabel={seasonOptionLabel} isItemEqualToValue={(a,b)=>a.id===b.id}>
      <Combobox.Trigger ref={trigger} aria-labelledby={`${labelId} ${valueId}`} className={cn(buttonVariants({variant:'outline',size:'lg'}),'h-12 w-full justify-between gap-3 px-3 text-left')}>
        <span id={valueId} className="min-w-0 truncate" title={value?seasonOptionLabel(value):placeholder}>{value?`${includeSportName?`${value.sportName||`Môn #${value.sportId}`} · `:''}${seasonOptionLabel(value)}`:placeholder}</span>
        <ChevronDown size={18} className="shrink-0 text-muted-foreground" aria-hidden="true"/>
      </Combobox.Trigger>
      <Combobox.Portal>
        <Combobox.Positioner align="start" sideOffset={8} collisionPadding={16} positionMethod="fixed" collisionAvoidance={{side:'shift',align:'shift',fallbackAxisSide:'none'}} className="z-50 w-[var(--anchor-width)] max-w-[calc(100vw-2rem)]">
          <Combobox.Popup initialFocus={input} finalFocus={trigger} className="flex max-h-[min(30rem,calc(100dvh-2rem))] flex-col overflow-y-auto rounded-xl border bg-popover text-popover-foreground shadow-xl">
            <div className="shrink-0 border-b p-3">
              <div className="flex items-center gap-2 rounded-lg border bg-background px-3 focus-within:ring-2 focus-within:ring-ring">
                <Search size={17} className="shrink-0 text-muted-foreground" aria-hidden="true"/>
                <Combobox.Input ref={input} aria-label="Tìm mùa theo tên hoặc số mùa" aria-describedby={hintId} maxLength={150} placeholder="Tên mùa hoặc số mùa…" className="h-11 w-full min-w-0 bg-transparent text-base outline-none"/>
                {query && <button type="button" aria-label="Xóa tìm kiếm mùa" onClick={()=>{setQuery('');input.current?.focus();}} className="rounded p-1 focus-visible:outline-2 focus-visible:outline-ring"><X size={17} aria-hidden="true"/></button>}
              </div>
              <p id={hintId} className="mt-2 text-xs leading-relaxed text-muted-foreground">{loadSeasons?'Tìm trong các mùa có thành tích cá nhân đã xác minh, thuộc tất cả môn.':'Tìm trong tất cả mùa của môn này.'} Nhập một phần tên hoặc số mùa chính xác, ví dụ: 5.</p>
            </div>
            <div aria-live="polite" className="px-3 text-sm"><ReadState loading={loading} error={!searching && state.error} retry={state.retry}/>{!loading && !state.error && options.length===0 && <p className="py-5 text-muted-foreground">Không tìm thấy mùa giải phù hợp.</p>}</div>
            <Combobox.List aria-label="Kết quả tìm mùa giải" className="min-h-16 max-h-[min(18rem,40dvh)] overflow-y-auto p-1">
              {season=><Combobox.Item key={season.id} value={season} className="flex cursor-pointer items-start gap-2 rounded-lg px-3 py-3 text-sm outline-none data-highlighted:bg-accent data-highlighted:text-accent-foreground">
                <span className="mt-0.5 w-4 shrink-0"><Combobox.ItemIndicator><Check size={16} aria-hidden="true"/></Combobox.ItemIndicator></span>
                <span className="min-w-0"><span className="line-clamp-2 font-semibold break-words [overflow-wrap:anywhere]" title={season.name}>{season.name}</span><span className="mt-1 block text-xs text-muted-foreground">{includeSportName?`${season.sportName||`Môn #${season.sportId}`} · `:''}Mùa {season.seasonNumber} · {Object.hasOwn(seasonLabels,season.status)?seasonLabels[season.status]:'Chưa xác định trạng thái'}</span></span>
              </Combobox.Item>}
            </Combobox.List>
            <div className="shrink-0 space-y-3 border-t p-3">
              {!loading && !state.error && state.data && <SeasonPager label="Phân trang kết quả tìm mùa" total={state.data.total} page={request.page} size={20} noun="mùa" disabled={loading} onPage={page=>setRequest(r=>({...r,page}))}/>}
              <Button variant="ghost" className="w-full" onClick={()=>choose(null)}>{resetLabel}</Button>
            </div>
          </Combobox.Popup>
        </Combobox.Positioner>
      </Combobox.Portal>
    </Combobox.Root>
    {hint!==false&&<p className="text-xs leading-relaxed text-muted-foreground">{hint??(value?'Đang xem mùa đã chọn. Tìm kiếm và chuyển trang trong danh sách không thay đổi bảng xếp hạng.':'Đang xem mùa hiện tại của môn này. Mở danh sách để tìm mùa khác.')}</p>}
  </div>;
}
