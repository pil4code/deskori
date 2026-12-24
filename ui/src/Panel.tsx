import {useEffect,useRef} from 'react'
import {BellOff,ClipboardList,Coffee,Crop,Maximize2,MicOff,Pipette,Settings} from 'lucide-react'
import {act,go,report,settings,useHub} from './bridge'
import {pct,time} from './format'
import {Brightness,useDisplays} from './Displays'
import {ClipRow} from './Clipboard'
import {MediaCard} from './Media'
import {Button,IconButton,Loading,useNow} from './shared'
import {SoundPanel} from './Sound'
import {capture,pickColor} from './Tools'

function PanelDisplays(){
 const {list}=useDisplays()
 const shown=list?.filter(d=>d.brightness!==null)??[]
 if(!shown.length)return null
 return <section className="panel panelDisplays">{shown.map(d=><div key={d.id}><small className="ellipsis">{d.name}</small><Brightness display={d}/></div>)}</section>
}
/** The compact control center shown from the tray icon. */
export function TrayView(){
 const {state,runtime,audio,sample,clips}=useHub(),now=useNow()
 const mic=audio?.devices.find(d=>d.primary&&d.input)
 useEffect(()=>{
   const key=(e:KeyboardEvent)=>{if(e.key==='Escape')void act('panel.hide')}
   window.addEventListener('keydown',key);return ()=>window.removeEventListener('keydown',key)
 },[])
 const content=useRef<HTMLDivElement>(null)
 useEffect(()=>{
   const box=content.current
   if(!box)return
   const watch=new ResizeObserver(()=>void act('panel.size',{height:Math.ceil(box.offsetHeight)}))
   watch.observe(box);return ()=>watch.disconnect()
 },[])
 const tiles=[
   {label:'Quiet',icon:BellOff,on:state.settings.quiet,run:()=>settings({quiet:!state.settings.quiet})},
   {label:'Awake',icon:Coffee,on:runtime.awake,run:()=>act('awake',{value:!runtime.awake})},
   {label:'Mute mic',icon:MicOff,on:!!mic?.muted,off:!mic,run:()=>mic&&act('audio.set',{target:'device',id:mic.id,muted:!mic.muted})},
   {label:'Capture',icon:Crop,run:()=>capture(true).catch(report)},
   {label:'Color',icon:Pipette,run:()=>pickColor().catch(report)},
 ]
 return <div className="trayView"><div className="trayContent" ref={content}>
   <header><strong>{time(now,state.settings.use24Hour)}</strong><small>{sample?`CPU ${Math.round(sample.cpu??0)}% · Memory ${Math.round(pct(sample))}%`:''}</small><span className="grow"/>
     <IconButton icon={Settings} label="Settings" onClick={()=>go('settings')}/><IconButton icon={Maximize2} label="Open Deskori" onClick={()=>go('home')}/></header>
   <div className="trayTiles">{tiles.map(({label,icon:Icon,on,off,run})=><button key={label} disabled={off} aria-pressed={on} className={on?'on':''} onClick={()=>void run()}><span><Icon size={19}/></span>{label}</button>)}</div>
   {audio?<SoundPanel home/>:<section className="panel"><Loading/></section>}
   <PanelDisplays/>
   <MediaCard compact/>
   {clips.length>0&&<section className="panel trayClips"><div className="row"><ClipboardList size={15}/><small className="grow">Recent copies</small><Button small tone="quiet" onClick={()=>go('clipboard')}>See all</Button></div>{clips.slice(0,3).map(c=><ClipRow compact clip={c} key={c.id}/>)}</section>}
 </div></div>
}
