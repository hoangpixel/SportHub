import {useId,useState} from 'react';
import {Popover} from '@base-ui/react/popover';
import {CircleHelp} from 'lucide-react';
import {getRankAsset,rankImageStyle} from '@/services/rank-assets';
import {getRankAppearance} from '@/services/rank-appearance';
import {EloValue} from './rank-tier';
import {cn} from '@/services/utils';
import './rank-emblem.css';

const sizes={sm:32,md:40,lg:56,hero:88};
function EmblemImage({tier,pixels,decorative=false,className,responsive=false}) {
  const {src,label}=getRankAsset(tier);
  const [failed,setFailed]=useState(null);
  const imageStyle=rankImageStyle(tier,responsive?100:pixels);
  const fittedStyle=responsive&&imageStyle?{...imageStyle,...Object.fromEntries(['width','height','left','top'].map(key=>[key,`${imageStyle[key]}%`]))}:imageStyle;
  const length=responsive?'var(--rank-preview-size)':pixels;
  return <span role={decorative?undefined:'img'} aria-label={decorative?undefined:`Bậc ${label}`} aria-hidden={decorative?true:undefined} title={`Bậc ${label}`} className={cn('relative inline-flex shrink-0 items-center justify-center overflow-hidden align-middle',className)} style={{width:length,height:length}}>
    {src&&failed!==src?<img src={src} width={pixels} height={pixels} alt="" style={fittedStyle} className="object-contain" loading="lazy" decoding="async" onError={()=>setFailed(src)}/>:<CircleHelp className="h-3/5 w-3/5 text-muted-foreground" aria-hidden="true"/>}
  </span>;
}
export function RankEmblem({tier,size='md',decorative=false,enablePreview=true,previewScale=4.5,className}) {
  const pixels=sizes[size]??sizes.md,{label}=getRankAsset(tier);
  const [open,setOpen]=useState(false),id=useId();
  if(!enablePreview)return <EmblemImage tier={tier} pixels={pixels} decorative={decorative} className={className}/>;
  return <Popover.Root open={open} onOpenChange={value=>setOpen(value)} triggerId={id} modal={false}>
    <Popover.Trigger id={id} type="button" openOnHover delay={150} closeDelay={120} onFocus={e=>{if(e.currentTarget.matches(':focus-visible'))setOpen(true);}} aria-label={`Bậc ${label}`} className={cn('inline-flex shrink-0 cursor-zoom-in items-center justify-center rounded-lg border-0 bg-transparent p-0 align-middle focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring',className)} style={{width:pixels,height:pixels}}>
      <EmblemImage tier={tier} pixels={pixels} decorative/>
    </Popover.Trigger>
    <Popover.Portal><Popover.Positioner side="top" sideOffset={10} collisionPadding={12} collisionAvoidance={{side:'shift',align:'shift',fallbackAxisSide:'none'}} sticky positionMethod="fixed" className="z-[90]">
      <Popover.Popup initialFocus={false} finalFocus={false} style={{'--rank-preview-target':`${pixels*previewScale}px`}} className="rank-emblem-preview flex max-w-[calc(100vw-24px)] flex-col items-center gap-2 rounded-2xl border bg-popover p-4 text-popover-foreground shadow-xl outline-none">
        <EmblemImage tier={tier} pixels={pixels*previewScale} responsive decorative/>
        <Popover.Title className="text-sm font-semibold">Bậc {label}</Popover.Title>
      </Popover.Popup>
    </Popover.Positioner></Popover.Portal>
  </Popover.Root>;
}
export function RankBadge({tier,size='md',elo,className,previewPixels=200}) {
  const {src,label}=getRankAsset(tier);
  return <span data-rank-tier={src?tier:'UNKNOWN'} title={`Bậc ${label}`} style={getRankAppearance(tier).style} className={cn('rank-visual rank-tier inline-flex max-w-full items-center gap-2 rounded-lg border px-2 py-1 font-semibold leading-tight',className)}>
    <RankEmblem tier={tier} size={size} previewScale={previewPixels/(sizes[size]??sizes.md)} decorative/><span className="min-w-0 break-words">{label}{elo!=null&&<span className="mt-1 block text-sm"><EloValue value={elo} tier={tier}/> Elo</span>}</span>
  </span>;
}
