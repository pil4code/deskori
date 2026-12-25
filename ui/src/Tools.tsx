import {useEffect,useState} from 'react'
import {AppWindow,Crop,FolderOpen,Keyboard,Monitor,Moon,Pipette,ScanText,Search} from 'lucide-react'
import {snapshot,act,copy,go,pop,rpc,settings,toast,update,useHub} from './bridge'
import {AsyncButton,Button,Empty,Failed,IconButton,Loading,PageTitle,PanelTitle,SearchBox,Segments,Toggle,useNow} from './shared'
import {countdown} from './format'
import type {HotkeyName,StartApp} from './types'

export type Saved={name:string;copied:boolean}|null
export function tellSaved(saved:Saved){
 if(saved)toast(saved.copied?'Screenshot copied and saved':'Screenshot saved',saved.name,false,'captures',{label:'Edit',run:()=>pop({kind:'shot',name:saved.name})})
}
export async function capture(area:boolean){tellSaved(await rpc<Saved>(area?'capture.area':'capture.screen'))}
export async function copyText(){
 const text=await rpc<string|null>('capture.text')
 if(text)toast('Text copied',text.length>90?text.slice(0,90)+'…':text)
 else if(text==='')toast('No text found','Try a larger area around the text.')
}
export async function pickColor(){
 const hex=await rpc<string|null>('color.pick')
 if(hex)toast(hex+' copied')
}
let appsRead=0
/** Keeps the list on screen while a newer one loads, so apps installed meanwhile turn up. */
export async function loadApps(always=true){
 if(!always&&snapshot().apps&&Date.now()-appsRead<60000)return
 update({apps:await rpc<StartApp[]>('apps.list')})
 appsRead=Date.now()
}
const keys:[HotkeyName,string,string][]=[['capture','Screenshot an area','S'],['clipboard','Open clipboard history','V'],['text','Copy text from the screen','T'],['color','Pick a color','C'],['record','Stop a recording, or open the recorder','R'],['mic','Mute or unmute the microphone','M']]
export function HotkeySettings(){
 const {state:{settings:p}}=useHub()
 const active=p.hotkeys??[]
 return <>{keys.map(([key,label,letter])=><Toggle key={key} label={label} sub={'Ctrl + Alt + Shift + '+letter} value={active.includes(key)}
   onChange={on=>settings({hotkeys:on?[...active,key]:active.filter(k=>k!==key)})}/>)}<WindowKeys/></>
}
const arrows:HotkeyName[]=['winLeft','winRight','winFull','winCenter']
export function WindowKeys(){
 const {state:{settings:p}}=useHub()
 const active=p.hotkeys??[]
 return <Toggle label="Place the window in use" sub="Ctrl + Alt + Shift + arrow keys. Left and right half, up for full size, down for the center." value={arrows.some(k=>active.includes(k))}
   onChange={on=>settings({hotkeys:[...active.filter(k=>!arrows.includes(k)),...(on?arrows:[])]})}/>
}
const icons=new Map<string,string|null>()
/** Real icons for the apps on screen. A letter stands in until they arrive. */
function useIcons(ids:string[]){
 const [,redraw]=useState(0)
 const key=ids.join('\n')
 useEffect(()=>{
   const missing=key.split('\n').filter(id=>id&&!icons.has(id))
   if(!missing.length)return
   let live=true
   const wait=setTimeout(()=>{
     rpc<Record<string,string|null>>('apps.icons',{ids:missing}).then(found=>{
       for(const id of missing)icons.set(id,found?.[id]??null)
       if(live)redraw(n=>n+1)
     }).catch(()=>{/* letters are fine */})
   },120)
   return ()=>{live=false;clearTimeout(wait)}
 },[key])
}
function AppIcon({app}:{app:StartApp}){
 const src=icons.get(app.id)
 return src?<img className="appIcon" src={src} alt=""/>:<span className="appLetter">{[...app.name][0].toUpperCase()}</span>
}
function rgb(hex:string){const n=parseInt(hex.slice(1),16);return `rgb(${n>>16}, ${n>>8&255}, ${n&255})`}
const waits:[number,string][]=[[15,'15 min'],[30,'30 min'],[60,'1 hour'],[120,'2 hours']]
function SleepTimerPanel(){
 const {runtime:{sleepTimer}}=useHub(),now=useNow()
 const [action,setAction]=useState<'sleep'|'shutdown'>('sleep')
 const left=sleepTimer?Math.max(0,Math.ceil((Date.parse(sleepTimer.at)-now)/1000)):0
 return <section className="panel toolPanel">
  <PanelTitle title="Sleep timer" icon={Moon}/>
  {sleepTimer?<><p role="timer">Your PC {sleepTimer.action==='sleep'?'goes to sleep':'shuts down'} in <strong>{countdown(left)}</strong>.</p>
    <div className="wrap"><Button tone="primary" onClick={()=>act('sleep.cancel',{},'Sleep timer canceled')}>Cancel timer</Button></div></>:<>
    <p>Deskori warns you one minute before. Quitting Deskori cancels the timer.</p>
    <div className="wrap"><Segments label="When the time is up" items={[['sleep','Sleep'],['shutdown','Shut down']]} value={action} set={setAction}/>
    {waits.map(([minutes,label])=><Button key={minutes} aria-label={(action==='sleep'?'Sleep':'Shut down')+' in '+label} onClick={()=>act('sleep.start',{minutes,action})}>{label}</Button>)}</div></>}
 </section>
}
export function ToolsPage(){
 const {state:{colors},apps}=useHub()
 const [query,setQuery]=useState('')
 const [failed,setFailed]=useState('')
 const load=()=>{setFailed('');return loadApps().catch(e=>setFailed(e.message))}
 useEffect(()=>{if(!apps)void load();else loadApps(false).catch(()=>{/* the list on screen still works */})},[])
 const q=query.trim().toLowerCase()
 const list=(apps??[]).filter(a=>a.name.toLowerCase().includes(q))
 const shown=list.slice(0,q?60:18)
 useIcons(shown.map(a=>a.id))
 return <>
  <PageTitle title="Tools" sub="Small everyday helpers in one place."/>
  <div className="stack">
   <div className="twoColumns">
    <section className="panel toolPanel">
      <PanelTitle title="Screenshots" icon={Crop}><Button small tone="quiet" onClick={()=>go('captures')}>See all</Button><IconButton icon={FolderOpen} label="Open screenshots folder" onClick={()=>act('capture.folder')}/></PanelTitle>
      <p>Saved to Pictures, in the Deskori folder, and copied to your clipboard. Copy text reads the words in an area instead, right on this PC.</p>
      <div className="wrap"><AsyncButton tone="primary" icon={Crop} run={()=>capture(true)}>Select an area</AsyncButton><AsyncButton icon={Monitor} run={()=>capture(false)}>Whole screen</AsyncButton><AsyncButton icon={ScanText} run={copyText}>Copy text</AsyncButton></div>
    </section>
    <section className="panel toolPanel">
      <PanelTitle title="Color picker" icon={Pipette}>{colors.length>0&&<Button small tone="quiet" onClick={()=>act('color.clear')}>Clear</Button>}</PanelTitle>
      {colors.length?<div className="pickedColors">{colors.map(c=><button key={c} style={{background:c}} title={c+' · '+rgb(c)} aria-label={'Copy '+c} onClick={()=>copy(c)}/>)}</div>:<p>Pick any pixel on your screen. Its color code is copied for you.</p>}
      <div className="wrap"><AsyncButton tone="primary" icon={Pipette} run={pickColor}>Pick a color</AsyncButton></div>
    </section>
   </div>
   <SleepTimerPanel/>
   <section className="panel">
     <PanelTitle title="App launcher" icon={AppWindow}><SearchBox placeholder="Find an app" value={query} set={setQuery}/></PanelTitle>
     {failed?<Failed error={failed} retry={load}/>:!apps?<Loading label="Reading your apps"/>:list.length?<div className="appGrid">{shown.map(a=><button key={a.id} title={a.name} onClick={()=>act('apps.launch',{id:a.id},'Opening '+a.name)}><AppIcon app={a}/><span className="ellipsis">{a.name}</span></button>)}</div>:<Empty compact icon={Search} title="No matching apps"/>}
     {apps&&!q&&list.length>18&&<p className="hint moreApps">Search to find all {apps.length} apps. They also show up in Ctrl K.</p>}
   </section>
   <section className="panel"><PanelTitle title="Global shortcuts" icon={Keyboard}/><HotkeySettings/></section>
  </div>
 </>
}
