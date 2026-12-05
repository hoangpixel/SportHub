import { useId, useRef, useState } from 'react';
import { Combobox } from '@base-ui/react/combobox';
import { Check, ChevronDown, Search } from 'lucide-react';
import { Button, buttonVariants } from '@/components/ui/button';
import { cn } from '@/services/utils';

export const sportSearchText = text => String(text ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/gi, 'd').toLocaleLowerCase('vi').trim();

// The .NET public sports API returns the full list; search is local to the supplied options.
const allSports={id:'',name:'Tất cả môn thể thao'};
export function SportPicker({ sports = [], value, onChange, loading = false, error, retry, triggerRef, includeAll=false, label='Môn thể thao', showHint=true,disabled=false,placeholder='Chọn môn thể thao',searchLabel='Tìm môn thể thao',hideLabel=false,compact=false }) {
  const labelId = useId(), valueId = useId();
  const trigger = useRef(null), input = useRef(null);
  const [open, setOpen] = useState(false), [query, setQuery] = useState('');
  const options = loading || error ? [] : (includeAll?[allSports,...sports]:sports).filter(s => sportSearchText(s.name).includes(sportSearchText(query)));
  const selected=value??(includeAll?allSports:null);
  return <div className={cn('min-w-0',!hideLabel&&'space-y-2')}>
    <span id={labelId} className={hideLabel?'sr-only':'text-sm font-semibold'}>{label}</span>
    <Combobox.Root items={options} value={selected} filter={null} inputValue={query}
      onInputValueChange={(text, event) => { if (['input-change', 'input-clear'].includes(event.reason)) setQuery(text); }}
      open={open} onOpenChange={next => { setOpen(next); if (next) setQuery(''); }}
      itemToStringLabel={sport => sport.name} isItemEqualToValue={(a, b) => a.id === b.id}
      onValueChange={sport => { if (sport) { onChange(includeAll&&sport.id===''?null:sport); setOpen(false); } }}>
      <Combobox.Trigger ref={node => { trigger.current = node; if (triggerRef) triggerRef.current = node; }} disabled={disabled} aria-busy={loading} aria-labelledby={`${labelId} ${valueId}`} className={cn(buttonVariants({ variant: 'outline', size: 'lg' }), 'w-full justify-between gap-3 px-3 text-left',compact?'h-11':'h-12')}>
        <span id={valueId} className="min-w-0 truncate">{selected?.name || placeholder}</span>
        <ChevronDown size={18} className="shrink-0 text-muted-foreground" aria-hidden="true" />
      </Combobox.Trigger>
      <Combobox.Portal><Combobox.Positioner align="start" sideOffset={8} collisionPadding={16} positionMethod="fixed" className="z-[100] w-[var(--anchor-width)] max-w-[calc(100vw-2rem)]">
        <Combobox.Popup initialFocus={input} finalFocus={trigger} className="flex max-h-[min(28rem,calc(100dvh-2rem))] flex-col overflow-y-auto rounded-xl border bg-popover text-popover-foreground shadow-xl">
          <div className="shrink-0 border-b p-3"><div className="flex items-center gap-2 rounded-lg border bg-background px-3 focus-within:ring-2 focus-within:ring-ring">
            <Search size={17} className="shrink-0 text-muted-foreground" aria-hidden="true" />
            <Combobox.Input ref={input} aria-label={searchLabel} placeholder="Nhập để tìm…" maxLength={150} className="h-11 w-full min-w-0 bg-transparent text-base outline-none" />
          </div></div>
          <div aria-live="polite" className="px-3 text-sm">
            {loading && <p role="status" className="py-5 text-muted-foreground">Đang tải danh sách môn thể thao…</p>}
            {!loading && error && <div role="alert" className="space-y-3 py-4"><p>Không thể tải danh sách môn thể thao. Vui lòng thử lại.</p><Button variant="outline" onClick={retry}>Thử lại</Button></div>}
            {!loading && !error && options.length === 0 && <p className="py-5 text-muted-foreground">Không tìm thấy lựa chọn phù hợp.</p>}
          </div>
          <Combobox.List aria-label="Kết quả tìm môn thể thao" className="max-h-[min(18rem,40dvh)] overflow-y-auto p-1">
            {sport => <Combobox.Item key={sport.id} value={sport} className="flex cursor-pointer items-center gap-2 rounded-lg px-3 py-3 text-sm outline-none data-highlighted:bg-accent data-highlighted:text-accent-foreground">
              <span className="w-4 shrink-0"><Combobox.ItemIndicator><Check size={16} aria-hidden="true" /></Combobox.ItemIndicator></span><span className="min-w-0 break-words">{sport.name}</span>
            </Combobox.Item>}
          </Combobox.List>
        </Combobox.Popup>
      </Combobox.Positioner></Combobox.Portal>
    </Combobox.Root>
    {showHint&&<p className="text-xs leading-relaxed text-muted-foreground">Tìm theo tên có dấu hoặc không dấu trong tất cả môn thể thao.</p>}
  </div>;
}
