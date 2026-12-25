import {useEffect,useMemo,useRef,useState,type CSSProperties} from 'react'
import {AppWindow,ArrowUpToLine,Bookmark,Columns2,Grid2x2,Keyboard,Layers,LayoutPanelLeft,Minus,Pencil,Pin,Plus,Rows2,ShieldAlert,Undo2,X,type LucideIcon} from 'lucide-react'
import {pop,report,rpc,toast,useHub} from './bridge'
import {AsyncButton,Button,CheckCircle,Empty,Failed,Form,IconButton,Loading,Modal,PageTitle,PanelTitle,Toggle} from './shared'
import {WindowKeys} from './Tools'
import type {WindowLayout} from './types'
import './windows.css'

type Area={x:number;y:number;width:number;height:number}
type Screen={id:string;name:string;primary:boolean;bounds:Area;work:Area}
type OpenWindow={id:string;app:string;name:string;title:string;icon:string;screen:string;state:'normal'|'max'|'min';top:boolean;admin:boolean;bounds:Area}
type View={screens:Screen[];windows:OpenWindow[];undo:boolean}
type Outcome={kept:string[];problems:string[]}
type Restored={placed:number;total:number;problems:string[];missing:{name:string;title:string}[]}

/** Left, top, width and height in twelfths of the screen. */
type Box=[number,number,number,number]
const tiles:[string,[string,string,Box][]][]=[
 ['Halves',[['left','Left half',[0,0,6,12]],['right','Right half',[6,0,6,12]],['top','Top half',[0,0,12,6]],['bottom','Bottom half',[0,6,12,6]]]],
 ['Quarters',[['topLeft','Top left quarter',[0,0,6,6]],['topRight','Top right quarter',[6,0,6,6]],['bottomLeft','Bottom left quarter',[0,6,6,6]],['bottomRight','Bottom right quarter',[6,6,6,6]]]],
 ['Thirds',[['thirdLeft','Left third',[0,0,4,12]],['thirdMiddle','Middle third',[4,0,4,12]],['thirdRight','Right third',[8,0,4,12]],['twoThirdsLeft','Left two thirds',[0,0,8,12]],['twoThirdsRight','Right two thirds',[4,0,8,12]]]],
 ['Whole',[['full','Full size',[0,0,12,12]],['center','Center',[3,2.5,6,7]]]],
]
const box=([x,y,w,h]:Box):CSSProperties=>({left:x/.12+'%',top:y/.12+'%',width:w/.12+'%',height:h/.12+'%'})

function tell({kept,problems}:Outcome){
 if(problems.length)toast(problems[0],problems.slice(1).join(' ')||undefined,true)
 else if(kept.length)toast(kept.join(', ')+(kept.length===1?' keeps its own size':' keep their own size'),'Moved as close as the app allows.')
}
/** Also used by the search window, where the last used window is meant. */
export const placeLast=(zone:string)=>rpc<Outcome>('wins.last',{zone}).then(tell).catch(report)
export async function restoreLayout(item:WindowLayout){
 const done=await rpc<Restored>('wins.restore',{id:item.id})
 const missing=done.missing.length,detail=[missing?missing+(missing===1?' window is':' windows are')+' not open.':'',...done.problems].filter(Boolean).join(' ')
 if(!done.placed)toast(missing===done.total?'None of these windows are open':'No window was moved',missing===done.total?'Open the apps first. Deskori never starts them for you.':detail,true)
 else toast(done.placed===done.total?item.name+' restored':done.placed+' of '+done.total+' windows placed',detail||undefined)
 return done
}

const pictures=new Map<string,string|null>()
function usePictures(icons:string[]){
 const [,redraw]=useState(0)
 const key=[...new Set(icons)].filter(Boolean).sort().join('\n')
 useEffect(()=>{
   const missing=key.split('\n').filter(i=>i&&!pictures.has(i))
   if(!missing.length)return
   let live=true
   rpc<Record<string,string|null>>('wins.icons',{ids:missing}).then(found=>{
     for(const i of missing)pictures.set(i,found?.[i]??null)
     if(live)redraw(n=>n+1)
   }).catch(()=>{/* letters are fine */})
   return ()=>{live=false}
 },[key])
}
function WindowIcon({item}:{item:OpenWindow}){
 const src=pictures.get(item.icon)
 return src?<img className="appIcon" src={src} alt=""/>:<span className="appLetter" aria-hidden="true">{([...item.name][0]??'?').toUpperCase()}</span>
}

/** Reads again while the page is open. Nothing is drawn again unless something changed. */
function useWindows(){
 const [view,set]=useState<View|null>(null),[error,setError]=useState('')
 const last=useRef(''),turn=useRef(0),order=useRef<string[]>([]),live=useRef(true)
 async function load(){
   const mine=++turn.current
   try{
     const next=await rpc<View>('wins.list')
     if(!live.current||mine!==turn.current)return // a newer answer is on its way
     const text=JSON.stringify(next)
     if(text!==last.current){last.current=text;set(next)}
     setError('')
   }catch(e){if(live.current&&mine===turn.current)setError(e instanceof Error?e.message:'Windows did not answer.')}
 }
 useEffect(()=>{
   live.current=true
   let timer=0
   const again=async()=>{if(!document.hidden)await load();if(live.current)timer=window.setTimeout(again,1500)}
   void again()
   return ()=>{live.current=false;clearTimeout(timer)}
 },[])
 // Windows lists the last used one first, which jumps around. Rows keep their place, new windows go on top.
 const rows=useMemo(()=>{
   const all=view?.windows??[],fresh=all.filter(w=>!order.current.includes(w.id)).map(w=>w.id)
   order.current=[...fresh,...order.current.filter(id=>all.some(w=>w.id===id))]
   return order.current.map(id=>all.find(w=>w.id===id)!)
 },[view])
 return {view,rows,error,load}
}

function ScreenMap({view,chosen,target,pick}:{view:View;chosen:string[];target:string;pick:(id:string)=>void}){
 const all=view.screens
 const left=Math.min(...all.map(s=>s.bounds.x)),top=Math.min(...all.map(s=>s.bounds.y))
 const width=Math.max(...all.map(s=>s.bounds.x+s.bounds.width))-left,height=Math.max(...all.map(s=>s.bounds.y+s.bounds.height))-top
 const inside=(a:Area,b:Area):CSSProperties=>({left:(a.x-b.x)/b.width*100+'%',top:(a.y-b.y)/b.height*100+'%',width:a.width/b.width*100+'%',height:a.height/b.height*100+'%'})
 return <div className="screenMap" role="group" aria-label="Screen to use" style={{aspectRatio:width+' / '+height,maxWidth:150*width/height}}>
   {all.map(s=><button type="button" key={s.id} className="mapScreen" style={inside(s.bounds,{x:left,y:top,width,height})} aria-pressed={s.id===target} aria-label={s.name+(s.primary?', main screen':'')+', '+s.bounds.width+' by '+s.bounds.height} title={s.name+(s.primary?' (main)':'')+' · '+s.bounds.width+' × '+s.bounds.height} onClick={()=>pick(s.id)}>
     <span className="mapInner">{view.windows.filter(w=>w.screen===s.id&&w.state!=='min').reverse().map(w=><i key={w.id} className={chosen.includes(w.id)?'chosen':''} style={inside(w.bounds,s.bounds)}/>)}
     <em>{all.length>1?s.name:'Your screen'}</em></span>
   </button>)}
 </div>
}
function Tile({label,boxes,...rest}:{label:string;boxes:Box[];disabled?:boolean;onClick:()=>void}){
 return <button type="button" className="tile" aria-label={label} title={label} {...rest}><span>{boxes.map((b,i)=><i key={i} style={box(b)}/>)}</span></button>
}
const grids:Record<number,Box[]>={
 2:[[0,0,6,12],[6,0,6,12]],3:[[0,0,4,12],[4,0,4,12],[8,0,4,12]],4:[[0,0,6,6],[6,0,6,6],[0,6,6,6],[6,6,6,6]],
 5:[[0,0,4,6],[4,0,4,6],[8,0,4,6],[0,6,6,6],[6,6,6,6]],6:[[0,0,4,6],[4,0,4,6],[8,0,4,6],[0,6,4,6],[4,6,4,6],[8,6,4,6]]
}
function Arrange({view,picked,run}:{view:View;picked:OpenWindow[];run:(command:string,data:object)=>Promise<void>}){
 const [screen,setScreen]=useState('')
 const only=picked.length===1?picked[0]:null,ids=picked.map(w=>w.id)
 useEffect(()=>setScreen(''),[ids.join()])
 const target=view.screens.some(s=>s.id===screen)?screen:picked[0]?.screen??view.screens.find(s=>s.primary)?.id??''
 const locked=picked.find(w=>w.admin)
 const go=(way:string)=>()=>void run('wins.arrange',{ids,way,screen:target})
 return <section className="panel placePanel" aria-label="Place windows">
   <div className="placeHead">{only?<><WindowIcon item={only}/><div className="grow"><h2 className="ellipsis" title={only.title}>{only.title}</h2><small className="ellipsis">{only.name}</small></div></>:
     <div className="grow"><h2>{picked.length?picked.length+' windows selected':'No window selected'}</h2><small>{picked.length>6?'Choose up to six to arrange them.':picked.length?'Pick how to arrange them.':'Choose a window from the list.'}</small></div>}</div>
   {locked&&<p className="callout"><ShieldAlert size={18}/><span>{locked.name} runs as administrator. Windows does not let Deskori move or change it.</span></p>}
   {only&&!locked&&<>
     <div className="wrap"><Button small icon={ArrowUpToLine} onClick={()=>void run('wins.front',{id:only.id})}>Bring to front</Button><Button small icon={Minus} aria-label="Minimize window" disabled={only.state==='min'} onClick={()=>void run('wins.minimize',{id:only.id})}>Minimize</Button></div>
     <Toggle icon={Pin} label="Keep on top" sub="Stays above your other windows." value={only.top} onChange={value=>void run('wins.top',{id:only.id,value})}/>
   </>}
   {!locked&&<>
     <ScreenMap view={view} chosen={ids} target={target} pick={setScreen}/>
     {view.screens.length>1&&picked.length<2&&<p className="hint placeHint">Choose a screen, then a position.</p>}
     {picked.length<2?<div className="tileGroups">{tiles.map(([name,list])=><div key={name} role="group" aria-label={name}><small>{name}</small><div className="tiles">{list.map(([zone,label,b])=><Tile key={zone} label={label} boxes={[b]} disabled={!only} onClick={()=>void run('wins.place',{id:only!.id,zone,screen:target})}/>)}</div></div>)}</div>:
      picked.length<=6?<div className="ways">{picked.length===2?<><Button icon={Columns2} tone="primary" onClick={go('side')}>Side by side</Button><Button icon={Rows2} onClick={go('stack')}>One above the other</Button></>:
       <><span className="gridPreview" aria-hidden="true">{grids[picked.length].map((b,i)=><i key={i} style={box(b)}/>)}</span><Button icon={Grid2x2} tone="primary" onClick={go('grid')}>Arrange in a grid</Button></>}
       <p className="hint">The first window you selected goes first.</p></div>:null}
   </>}
 </section>
}

export function LayoutDialog({item}:{item?:WindowLayout}){
 const [name,setName]=useState(item?.name??''),[replace,setReplace]=useState(false)
 return <Modal title={item?'Edit layout':'Save this layout'}><Form submit={item?'Save changes':'Save layout'} onSave={()=>rpc('wins.save',{id:item?.id??'',name,replace}).then(()=>toast('Layout saved'))}
   remove={item&&{label:'Delete layout',question:'Delete this layout?',run:()=>rpc('wins.delete',{id:item.id})}}>
   <label className="field">Name<input data-focus required maxLength={50} placeholder="For example, Work" value={name} onChange={e=>setName(e.target.value)}/></label>
   {item&&<Toggle icon={LayoutPanelLeft} label="Use the current positions" sub="Replaces what this layout remembers." value={replace} onChange={setReplace}/>}
   <p className="hint">Remembers where each open window is, with its title, so it can be found again. Restoring never opens apps.</p>
 </Form></Modal>
}
function Layouts({changed}:{changed:()=>void}){
 const list=useHub().state.layouts??[]
 const [left,setLeft]=useState<{id:string;missing:Restored['missing']}|null>(null)
 const apps=(l:WindowLayout)=>{const names=[...new Set(l.windows.map(w=>w.name))];return names.slice(0,4).join(', ')+(names.length>4?' and '+(names.length-4)+' more':'')}
 async function restore(item:WindowLayout){setLeft(null);const {missing}=await restoreLayout(item);if(missing.length)setLeft({id:item.id,missing});changed()}
 return <section className="panel">
   <PanelTitle title="Saved layouts" icon={Bookmark}>{list.length>0&&<Button small icon={Plus} onClick={()=>pop({kind:'layout'})}>Save current layout</Button>}</PanelTitle>
   {list.length?list.map(l=><div className="listRow layoutRow" key={l.id}><span className="layoutPicture" aria-hidden="true"><LayoutPanelLeft size={18}/></span>
     <div className="grow"><h3>{l.name}</h3><p>{l.windows.length} {l.windows.length===1?'window':'windows'} · {apps(l)}</p>
       {left?.id===l.id&&<div className="notOpen" role="status"><strong>Not open right now</strong><ul>{left.missing.slice(0,8).map((m,i)=><li key={i}>{m.name}{m.title!==m.name&&': '+m.title}</li>)}</ul>{left.missing.length>8&&<span>and {left.missing.length-8} more</span>}</div>}</div>
     <AsyncButton small aria-label={'Restore '+l.name} run={()=>restore(l)}>Restore</AsyncButton><IconButton icon={Pencil} label={'Edit '+l.name} onClick={()=>pop({kind:'layout',item:l})}/></div>):
   <Empty compact icon={Bookmark} title="Remember a good arrangement" sub="Save where your open windows are now, and put them back with one click later."><Button icon={Plus} onClick={()=>pop({kind:'layout'})}>Save current layout</Button></Empty>}
 </section>
}

export function WindowsPage(){
 const {view,rows,error,load}=useWindows()
 const [picks,setPicks]=useState<string[]|null>(null),busy=useRef(false)
 usePictures(rows.map(w=>w.icon))
 // Until the person chooses, the window used last is ready to be placed.
 const first=useRef('')
 if(!first.current&&view){const usable=view.windows.filter(w=>!w.admin);first.current=(usable.find(w=>!w.top&&w.state!=='min')??usable[0])?.id??''} // windows kept on top always come first in the list
 const picked=(picks??[first.current]).map(id=>rows.find(w=>w.id===id)).filter(w=>!!w)
 const ids=picked.map(w=>w.id)
 async function run(command:string,data:object={}){
   if(busy.current)return
   busy.current=true
   try{const done=await rpc<Outcome|null>(command,data);if(done)tell(done)}catch(e){report(e)}finally{busy.current=false}
   await load()
 }
 const place=(w:OpenWindow)=>[w.name===w.title?'':w.name,w.state==='min'?'Minimized':view!.screens.length>1?view!.screens.find(s=>s.id===w.screen)?.name:w.state==='max'?'Full size':''].filter(Boolean).join(' · ')||'Open'
 return <>
  <PageTitle title="Window layout" sub="Put your open windows where you want them."><Button icon={Undo2} disabled={!view?.undo} onClick={()=>void run('wins.undo')}>Undo</Button></PageTitle>
  <div className="stack">
   {error&&!view?<section className="panel"><Failed error={error} retry={load}/></section>:!view?<section className="panel"><Loading label="Looking for open windows"/></section>:
   <div className="twoColumns windowColumns">
    <section className="panel windowList">
     <PanelTitle title="Open windows" icon={Layers}>{ids.length>1?<Button small tone="quiet" icon={X} onClick={()=>setPicks([])}>Clear</Button>:<span className="count" aria-label={rows.length+' open'}>{rows.length}</span>}</PanelTitle>
     {rows.length?<><p className="hint">Click one to place it. Tick several to arrange them together.</p>
      <ul>{rows.map(w=><li key={w.id} className={'windowRow'+(ids.includes(w.id)?' chosen':'')}>
       <CheckCircle done={ids.includes(w.id)} label={'Select '+w.title} onClick={()=>setPicks(ids.includes(w.id)?ids.filter(i=>i!==w.id):[...ids,w.id])}/>
       <button type="button" className="windowMain" aria-pressed={ids.length===1&&ids[0]===w.id} onClick={()=>setPicks([w.id])}><WindowIcon item={w}/><span className="grow"><strong className="ellipsis" title={w.title}>{w.title}</strong><small className="ellipsis">{place(w)}</small></span></button>
       {w.top&&<Mark icon={Pin} label="Stays on top"/>}{w.admin&&<Mark icon={ShieldAlert} label="Runs as administrator"/>}
      </li>)}</ul></>:<Empty compact icon={AppWindow} title="No open windows" sub="Open an app and it shows up here by itself. Windows on other virtual desktops are left out."/>}
    </section>
    <Arrange view={view} picked={picked} run={run}/>
   </div>}
   <Layouts changed={()=>void load()}/>
   <section className="panel"><PanelTitle title="Keyboard" icon={Keyboard}/><WindowKeys/></section>
  </div>
 </>
}
function Mark({icon:Icon,label}:{icon:LucideIcon;label:string}){return <span className="windowMark" role="img" aria-label={label} title={label}><Icon size={15}/></span>}
