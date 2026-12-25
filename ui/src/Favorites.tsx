import {useEffect,useLayoutEffect,useRef,useState,type KeyboardEvent as Keys,type PointerEvent,type ReactNode} from 'react'
import {flushSync} from 'react-dom'
import {ArrowDown,ArrowUp,Star,StarOff} from 'lucide-react'
import {act,snapshot,toast,update} from './bridge'
import type {Page} from './types'

/** Pages kept at the top of the sidebar. They stay in their own group too. */
export const most=8
const full='Favorites are full'
/** Only real pages count: a backup can name one that this version does not have. */
export const favorites=(known:readonly Page[])=>(snapshot().state.settings.favorites??[]).filter((k,i,all):k is Page=>known.includes(k as Page)&&all.indexOf(k)===i).slice(0,most)
const link=(page:string,pinned:boolean)=>document.querySelector<HTMLElement>((pinned?'[data-favorite]':'.navRow:not([data-favorite])')+' .navLink[data-page="'+page+'"]')
function show(favorites:string[]|null|undefined){
 const {state}=snapshot()
 // Drawn right away, so the focus can follow a row that moved or went away.
 flushSync(()=>update({state:{...state,settings:{...state.settings,favorites}}}))
}
async function save(favorites:Page[]){
 const before=snapshot().state.settings
 show(favorites) // shown at once, so quick key presses build on each other
 if(!await act('settings',{...before,favorites}))show(before.favorites)
}
export function togglePin(page:Page,known:readonly Page[]){
 const list=favorites(known),at=list.indexOf(page)
 if(at<0&&list.length>=most)return toast(full,'Remove one first. There is room for '+most+' pages.')
 const next=at<0?[...list,page]:list.filter(k=>k!==page)
 void save(next)
 // The row with the focus may be gone. Continue at its neighbor, or at the page's own place.
 if(document.activeElement===document.body)(link(next[Math.min(at,next.length-1)]??'',true)??link(page,false)??document.querySelector<HTMLElement>('.navLink'))?.focus()
}
function move(page:Page,to:number,known:readonly Page[]){
 const list=favorites(known),at=list.indexOf(page)
 if(at<0||to<0||to>=list.length||to===at)return ''
 const next=list.filter(k=>k!==page);next.splice(to,0,page)
 void save(next)
 // The row moved in the page, which can drop the focus.
 const row=link(page,true);row?.focus();row?.scrollIntoView({block:'nearest'})
 return (to+1)+' of '+next.length
}
type Menu={id:number;page:Page;x:number;y:number}
let serial=0
export function usePageMenu(known:readonly Page[],name:(page:Page)=>string){
 const [menu,open]=useState<Menu|null>(null),[said,say]=useState('')
 const shift=(page:Page,by:number)=>{const at=move(page,favorites(known).indexOf(page)+by,known);if(at)say(name(page)+' is now '+at)}
 const rowProps=(page:Page,pinned:boolean)=>({
   onContextMenu:(e:React.MouseEvent)=>{e.preventDefault();open({id:++serial,page,x:e.clientX,y:e.clientY})},
   onKeyDown:(e:Keys)=>{
     const by=e.key==='ArrowUp'?-1:e.key==='ArrowDown'?1:0
     if(e.key==='ContextMenu'||e.key==='F10'&&e.shiftKey){
       const r=e.currentTarget.getBoundingClientRect()
       e.preventDefault();open({id:++serial,page,x:r.left+12,y:r.bottom+3})
     }else if(pinned&&e.altKey&&by){e.preventDefault();shift(page,by)}
   }
 })
 const view=<>{menu&&<PageMenu key={menu.id} menu={menu} label={name(menu.page)} known={known} shift={shift} close={()=>open(now=>now===menu?null:now)}/>}<span className="srOnly" role="status">{said}</span></>
 return {rowProps,view,say}
}
function PageMenu({menu:{page,x,y},label,known,shift,close}:{menu:Menu;label:string;known:readonly Page[];shift:(page:Page,by:number)=>void;close:()=>void}){
 const box=useRef<HTMLDivElement>(null),list=favorites(known),at=list.indexOf(page),none=at<0&&list.length>=most
 useLayoutEffect(()=>{
   const el=box.current!
   el.showPopover()
   const r=el.getBoundingClientRect()
   el.style.left=Math.max(8,Math.min(x,innerWidth-r.width-8))+'px';el.style.top=Math.max(8,Math.min(y,innerHeight-r.height-8))+'px'
   el.querySelector('button')?.focus()
   const gone=(e:Event)=>{if((e as ToggleEvent).newState==='closed')close()}
   el.addEventListener('toggle',gone)
   return ()=>el.removeEventListener('toggle',gone)
 },[])
 // Closing first gives the focus back to the page in the sidebar.
 const item=(icon:ReactNode,text:string,run:()=>void,off=false,keys='')=><button type="button" role="menuitem" tabIndex={-1} aria-disabled={off||undefined} aria-keyshortcuts={keys?keys.replace('↑','ArrowUp').replace('↓','ArrowDown').replace(' ','+'):undefined} onClick={()=>{if(off)return;box.current?.hidePopover();run()}}>{icon}<span className="grow">{text}</span>{keys&&<kbd aria-hidden="true">{keys}</kbd>}</button>
 return <div ref={box} popover="auto" role="menu" aria-label={label} className="pageMenu" onContextMenu={e=>e.preventDefault()} onKeyDown={e=>{
   const all=[...box.current!.querySelectorAll('button')],now=all.indexOf(document.activeElement as HTMLButtonElement)
   const to=e.key==='ArrowDown'?now+1:e.key==='ArrowUp'?now-1:e.key==='Home'?0:e.key==='End'?-1:null
   if(to!==null){e.preventDefault();all.at(to%all.length)?.focus()}
   if(e.key==='Tab'){e.preventDefault();box.current?.hidePopover()}
 }}>
  {at<0?item(<Star size={16}/>,none?full:'Add to Favorites',()=>togglePin(page,known),none):item(<StarOff size={16}/>,'Remove from Favorites',()=>togglePin(page,known))}
  {list.length>1&&at>=0&&<>{item(<ArrowUp size={16}/>,'Move up',()=>shift(page,-1),!at,'Alt ↑')}{item(<ArrowDown size={16}/>,'Move down',()=>shift(page,1),at===list.length-1,'Alt ↓')}</>}
 </div>
}
export function PinStar({page,label,pinned,known}:{page:Page;label:string;pinned:boolean;known:readonly Page[]}){
 // Not a stop for the Tab key, which would double the way through the sidebar. The menu key does the same.
 const text=(pinned?'Remove ':'Add ')+label+(pinned?' from':' to')+' Favorites'
 return <button type="button" tabIndex={-1} className={'navStar'+(pinned?' on':'')} title={pinned?'Remove from Favorites':'Add to Favorites'} aria-label={text} onClick={()=>togglePin(page,known)}><Star size={15}/></button>
}
/** Rows that can be dragged into a new order. A finger scrolls instead and uses the menu. */
export function FavoriteRows({known,name,say,children}:{known:readonly Page[];name:(page:Page)=>string;say:(text:string)=>void;children:(mark:(page:Page)=>string)=>ReactNode}){
 const box=useRef<HTMLDivElement>(null),start=useRef<{page:Page;y:number}|null>(null),[drop,setDrop]=useState<{page:Page;to:Page;after:boolean}|null>(null)
 const stop=()=>{start.current=null;setDrop(null)}
 useEffect(()=>{
   if(!drop)return
   const key=(e:KeyboardEvent)=>{if(e.key==='Escape')stop()}
   window.addEventListener('keydown',key);return ()=>window.removeEventListener('keydown',key)
 },[!drop])
 return <div ref={box} className={'favoriteRows'+(drop?' dragging':'')}
  onPointerDown={e=>{const row=(e.target as Element).closest<HTMLElement>('.navLink');start.current=row&&!e.button&&e.pointerType!=='touch'?{page:row.dataset.page as Page,y:e.clientY}:null}}
  onPointerMove={(e:PointerEvent)=>{
    const from=start.current
    if(!from||!drop&&Math.abs(e.clientY-from.y)<6)return
    if(!e.buttons)return stop()
    if(!drop)box.current!.setPointerCapture(e.pointerId) // from here on letting go no longer opens the page
    const rows=[...box.current!.querySelectorAll<HTMLElement>('.navLink')],next=rows.find(r=>{const b=r.getBoundingClientRect();return e.clientY<b.top+b.height/2}),to=(next??rows.at(-1)!).dataset.page as Page
    if(to!==drop?.to||drop.after===!!next)setDrop({page:from.page,to,after:!next})
  }}
  onPointerUp={()=>{
    if(drop&&drop.to!==drop.page){
      const list=favorites(known),at=list.indexOf(drop.page),before=list.indexOf(drop.to)+(drop.after?1:0),said=move(drop.page,before>at?before-1:before,known)
      if(said)say(name(drop.page)+' is now '+said)
    }
    stop()
  }} onPointerCancel={stop}>
  {children(page=>!drop?'':drop.page===page?' held':drop.to===page?drop.after?' dropAfter':' dropBefore':'')}
 </div>
}
