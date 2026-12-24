import {readTime,time} from './format'
import {useEffect,useId,useLayoutEffect,useRef,useState, type CSSProperties,type ReactNode,type ButtonHTMLAttributes} from 'react'
import {ArrowUpRight, Check, ChevronRight, CircleAlert, CircleCheck, LoaderCircle, RefreshCw, Search, Trash2, X, type LucideIcon} from 'lucide-react'
import {act,keepEditing,close,dismiss,go,markUnsaved,mayLeave,openTool,report,snapshot,update,useHub} from './bridge'
import type {Page} from './types'

export type ButtonProps=ButtonHTMLAttributes<HTMLButtonElement>&{icon?:LucideIcon;tone?:'primary'|'normal'|'quiet'|'danger'|'glass'|'white';small?:boolean}
export function Button({icon:Icon,tone='normal',small,className='',children,...props}:ButtonProps){
 return <button type="button" className={'button '+tone+(small?' small ':' ')+className} {...props}>{Icon&&<Icon size={small?15:17}/>}{children}</button>
}
export function IconButton({label,icon:Icon,size=17,className='',...props}:ButtonHTMLAttributes<HTMLButtonElement>&{label:string;icon:LucideIcon;size?:number}){
 return <button type="button" className={'iconButton '+className} title={label} aria-label={label} {...props}><Icon size={size}/></button>
}
export function BadgeIcon({icon:Icon,color='iris',size=19}:{icon:LucideIcon;color?:string;size?:number}){
 return <span className={'badgeIcon ink-'+color}><Icon size={size}/></span>
}
export function PageTitle({title,sub,children}:{title:string;sub?:ReactNode;children?:ReactNode}){
 return <div className="pageTitle"><div><h1>{title}</h1>{sub&&<div className="pageSub">{sub}</div>}</div><div className="row titleActions">{children}</div></div>
}
export function PanelTitle({title,icon:Icon,page,children}:{title:string;icon?:LucideIcon;page?:Page;children?:ReactNode}){
 const content=<>{Icon&&<Icon size={19}/>}<h2>{title}</h2>{page&&<ChevronRight className="muted" size={16}/>}</>
 return <div className="panelTitle">{page?<button className="heading" onClick={()=>go(page)}>{content}</button>:<div className="heading">{content}</div>}<div className="row">{children}</div></div>
}
export function Tool({icon:Icon,tool,children}:{icon?:LucideIcon;tool:string;children:ReactNode}){
 return <Button icon={Icon} onClick={()=>openTool(tool)}>{children}<ArrowUpRight size={14} className="muted"/></Button>
}
export function SearchBox({value,set,placeholder}:{value:string;set:(v:string)=>void;placeholder:string}){
 return <div className="searchBox"><Search size={16}/><input aria-label={placeholder} placeholder={placeholder} value={value} onChange={e=>set(e.target.value)}/>{value&&<IconButton label="Clear search" icon={X} size={15} onClick={()=>set('')}/>}</div>
}
export function Switch({value,label,onChange,disabled=false}:{value:boolean;label:string;onChange:(v:boolean)=>void;disabled?:boolean}){
 return <button type="button" role="switch" aria-label={label} aria-checked={value} disabled={disabled} className="switch" onClick={()=>onChange(!value)}><i/></button>
}
export function Setting({label,sub,children,icon:Icon}:{label:string;sub?:string;children?:ReactNode;icon?:LucideIcon}){
 return <div className="setting">{Icon&&<Icon size={19}/>}<div className="grow"><h3>{label}</h3>{sub&&<p>{sub}</p>}</div>{children}</div>
}
export function Toggle({label,sub,icon,value,onChange,disabled}:{label:string;sub?:string;icon?:LucideIcon;value:boolean;onChange:(v:boolean)=>void;disabled?:boolean}){
 return <Setting label={label} sub={sub} icon={icon}><Switch value={value} label={label} onChange={onChange} disabled={disabled}/></Setting>
}
export function Empty({icon:Icon,title,sub,children,compact}:{icon:LucideIcon;title:string;sub?:string;children?:ReactNode;compact?:boolean}){
 return <div className={'empty'+(compact?' compact':'')}><div className="emptyIcon"><Icon size={compact?20:27}/></div><h3>{title}</h3>{sub&&<p>{sub}</p>}{children}</div>
}
export function Loading({label='Loading'}:{label?:string}){
 return <div className="loading"><LoaderCircle size={18}/>{label}…</div>
}
export function Segments<T extends string>({items,value,set,label}:{items:readonly (readonly [T,string])[];value:T;set:(next:T)=>void;label:string}){
 return <div className="segments" role="group" aria-label={label}>{items.map(([id,text])=><button type="button" key={id} onClick={()=>set(id)} aria-pressed={id===value}>{text}</button>)}</div>
}
export function useNow(){
 const [now,set]=useState(Date.now)
 useEffect(()=>{const timer=window.setInterval(()=>set(Date.now()),1000);return ()=>clearInterval(timer)},[])
 return now
}
export function Refresh(){
 const [busy,set]=useState(false)
 return <IconButton label="Refresh PC data" disabled={busy} className={busy?'refresh busy':'refresh'} icon={RefreshCw} onClick={async()=>{set(true);await act('refresh',{},'PC data refreshed');set(false)}}/>
}
/** Messages sit in the browser's top layer, so an open dialog never covers or blocks them. */
export function Message(){
 const {toast}=useHub()
 const box=useRef<HTMLDivElement>(null)
 useEffect(()=>{
   const element=box.current
   if(!toast||!element)return
   element.showPopover()
   return ()=>{if(element.isConnected)element.hidePopover()}
 },[toast])
 const spoken=toast?toast.message+(toast.detail?'. '+toast.detail:''):''
 return <>
  <span className="srOnly" role="status">{toast&&!toast.error?spoken:''}</span><span className="srOnly" role="alert">{toast?.error?spoken:''}</span>
  <div ref={box} popover="manual" className={'toast'+(toast?.error?' error':'')}>{toast&&<>
   {toast.error?<CircleAlert size={19}/>:<CircleCheck size={19}/>}
   <button type="button" className="grow" onClick={()=>{if(toast.target&&mayLeave())go(toast.target);update({toast:null})}}>
     <strong>{toast.message}</strong>{toast.detail&&<small>{toast.detail}</small>}
   </button>
   {toast.action&&<Button small onClick={()=>{const {run}=toast.action!;update({toast:null});if(mayLeave())run()}}>{toast.action.label}</Button>}
   <IconButton icon={X} label="Dismiss message" size={14} onClick={()=>update({toast:null})}/></>}
  </div>
 </>
}
export function Failed({error,retry}:{error:string;retry:()=>unknown}){return <Empty compact icon={CircleAlert} title="Could not load this" sub={error}><Button onClick={retry}>Try again</Button></Empty>}
export function Modal({title,children,wide=false,onClose=dismiss}:{title:string;children:ReactNode;wide?:boolean;onClose?:()=>void}){
 const ref=useRef<HTMLDialogElement>(null)
 const id=useId()
 // Before the messages below, so they always end up above the dialog.
 useLayoutEffect(()=>{
   const element=ref.current!,opener=document.activeElement as HTMLElement|null
   element.showModal()
   element.querySelector<HTMLElement>('[data-focus]')?.focus()
   return ()=>{element.close();if(opener?.isConnected)opener.focus()}
 },[])
 const outside=(e:{clientX:number;clientY:number;target:EventTarget})=>{
   const r=ref.current!.getBoundingClientRect()
   return e.target===ref.current&&(e.clientX<r.x||e.clientX>r.right||e.clientY<r.y||e.clientY>r.bottom)
 }
 const pressed=useRef(false)
 return <dialog ref={ref} className={wide?'modal wide':'modal'} aria-labelledby={id} onCancel={e=>{e.preventDefault();onClose()}}
   onPointerDown={e=>{pressed.current=outside(e)}} onClick={e=>{if(pressed.current&&outside(e))onClose()}}><div className="modalHead"><h2 id={id}>{title}</h2><IconButton icon={X} label="Close dialog" onClick={onClose}/></div>{children}<Message/></dialog>
}
export function Form({children,onSave,submit='Save',danger=false,footer,remove}:{remove?:{label:string;question:string;run:()=>Promise<unknown>};children:ReactNode;onSave:()=>Promise<unknown>;submit?:string;danger?:boolean;footer?:ReactNode}){
 const [busy,setBusy]=useState(false),[error,setError]=useState(''),[removing,setRemoving]=useState(false)
 const field=useRef<HTMLElement|null>(null)
 const {dialog,asking}=useHub()
 useEffect(()=>()=>markUnsaved(false),[])
 const failed=useRef<HTMLDivElement>(null)
 // Save stays in view while a long dialog scrolls, so the reason may be further down.
 useEffect(()=>{if(error&&!busy)failed.current?.scrollIntoView({block:'nearest'})},[error,busy])
 // Typing raises input events. Switches, segments and swatches are buttons, so watch those too.
 const pressed=(e:{target:EventTarget})=>{
   const button=(e.target as Element).closest('[role=switch],[aria-pressed]')
   if(button&&!button.matches('.segments [aria-pressed=true],.swatch[aria-pressed=true]'))markUnsaved(true)
 }
 async function erase(){
   setBusy(true);setError('')
   try{await remove!.run();close()}catch(e){setError(e instanceof Error?e.message:'Could not delete this.');setRemoving(false)}finally{setBusy(false)}
 }
 return <form onInput={()=>markUnsaved(true)} onClick={pressed} onFocus={e=>{if((e.target as Element).matches('input,textarea,select'))field.current=e.target as HTMLElement}} onSubmit={async e=>{
   e.preventDefault();if(busy)return;setBusy(true);setError('')
   try{await onSave();if(dialog===snapshot().dialog)close()}
   catch(err){setError(err instanceof Error?err.message:'Could not save your changes.');setBusy(false)}
 }}>
   <div className="formBody">{children}{error&&<div ref={failed} className="formError" role="alert">{error}</div>}</div>
   {asking?<div className="formFoot" role="alertdialog" aria-label="Discard your changes?"><strong className="grow">Discard your changes?</strong><Button autoFocus onClick={()=>{keepEditing();field.current?.focus()}}>Keep editing</Button><Button tone="danger" onClick={close}>Discard</Button></div>:
   removing?<div className="formFoot" role="alertdialog" aria-label={remove!.question}><strong className="grow">{remove!.question}</strong><Button autoFocus onClick={()=>{setRemoving(false);field.current?.focus()}}>Keep it</Button><Button tone="danger" disabled={busy} onClick={erase}>Delete</Button></div>:
   <div className="formFoot">{remove&&<IconButton icon={Trash2} className="dangerHover" label={remove.label} onClick={()=>setRemoving(true)}/>}{footer}<span className="grow"/><Button onClick={dismiss}>Cancel</Button><Button disabled={busy} type="submit" tone={danger?'danger':'primary'} icon={busy?LoaderCircle:undefined}>{submit}</Button></div>}
 </form>
}
export function ConfirmDialog(){
 const {dialog}=useHub()
 if(dialog?.kind!=='confirm')return null
 return <Modal title={dialog.title}><Form submit={dialog.action} danger={dialog.destructive} onSave={dialog.ok}><p className="description">{dialog.body}</p></Form></Modal>
}
export function AsyncButton({run,children,...rest}:ButtonProps & {run:()=>Promise<unknown>}){
 const [busy,set]=useState(false)
 return <Button {...rest} aria-busy={busy||undefined} disabled={busy||rest.disabled} onClick={async()=>{set(true);try{await run()}catch(e){report(e)}finally{set(false)}}}>{children}</Button>
}
export function Chart({series,color,large=false,max=100}:{series:number[];color:string;large?:boolean;max?:number}){
 const id=useId().replaceAll(':','')
 const w=large?580:150,h=large?120:55
 const pts=series.filter(n=>Number.isFinite(n)).map((v,i)=>[i*w/Math.max(1,series.length-1), h-4-Math.min(1,Math.max(0,v/max))*(h-9)])
 const line=pts.map(([x,y],i)=>{
    if(!i) return 'M0 '+y
    const [prev,py]=pts[i-1]
    const mid=(prev+x)/2
    return 'C'+mid+' '+py+','+mid+' '+y+','+x+' '+y
 }).join(' ')
 if(pts.length<2)return <div className="chart warmup" style={{'--ink':color} as CSSProperties}/>
 return <svg viewBox={'0 0 '+w+' '+h} preserveAspectRatio="none" className="chart" aria-hidden="true">
   <defs><linearGradient id={id} x1="0" y1="0" x2="0" y2="1">
     <stop offset="0%" stopColor={color} stopOpacity=".33"/><stop offset="100%" stopColor={color} stopOpacity=".01"/>
   </linearGradient></defs>
   <path d={line+' L'+w+' '+h+' L0 '+h+' Z'} fill={'url(#'+id+')'}/>
   <path d={line} fill="none" stroke={color} strokeWidth={large?2.3:1.9} strokeLinejoin="round" strokeLinecap="round" vectorEffect="non-scaling-stroke"/>
 </svg>
}
/** The browser's own time field ignores the 24-hour setting, so this one reads and shows times itself. */
export function TimeField({value,set}:{value:string;set:(value:string)=>void}){
 const {state:{settings:{use24Hour}}}=useHub()
 const [draft,setDraft]=useState<string|null>(null)
 const input=useRef<HTMLInputElement>(null)
 const [h,m]=value.split(':').map(Number),shown=value?time(new Date(2026,0,1,h,m),use24Hour):''
 useEffect(()=>{setDraft(d=>d!==null&&readTime(d,use24Hour)===(value||null)?d:value?null:d)},[value])
 useEffect(()=>{input.current?.setCustomValidity(readTime(draft??shown,use24Hour)?'':use24Hour?'Enter a time such as 17:30.':'Enter a time with AM or PM, such as 5:30 PM.')},[draft,shown,use24Hour])
 return <input ref={input} required autoComplete="off" maxLength={11} placeholder={use24Hour?'17:30':'5:30 PM'} value={draft??shown}
   onChange={e=>{setDraft(e.target.value);set(readTime(e.target.value,use24Hour)??'')}} onBlur={()=>{if(value)setDraft(null)}}
   onKeyDown={e=>{if(!value||e.key!=='ArrowUp'&&e.key!=='ArrowDown')return
     e.preventDefault();markUnsaved(true)
     const total=(h*60+m+(e.key==='ArrowUp'?5:1435))%1440
     setDraft(null);set(String(Math.floor(total/60)).padStart(2,'0')+':'+String(total%60).padStart(2,'0'))}}/>
}
export function CheckCircle({done,label,onClick}:{done:boolean;label:string;onClick:()=>void}){
 return <button type="button" role="checkbox" className="checkCircle" aria-checked={done} aria-label={label} title={label} onClick={onClick}>{done&&<Check size={13} strokeWidth={3}/>}</button>
}
