import {useEffect,useRef} from 'react'
import {AlarmClock,BellOff,ClipboardList,Coffee,Crop,Maximize2,MicOff,Pipette,Settings} from 'lucide-react'
import {TimerRow} from './Clock'
import {TapeRow} from './Recorder'
import {HabitStrip} from './Habits'
import {act,go,report,settings,useHub} from './bridge'
import {due,pct,sorted,time,when} from './format'
import {Brightness,useDisplays} from './Displays'
import {ClipRow} from './Clipboard'
import {MediaCard} from './Media'
import {Button,IconButton,Loading,useNow} from './shared'
import {SoundPanel} from './Sound'
import {capture,pickColor} from './Tools'
import type {Countdown} from './types'

function PanelDisplays(){
 const {list}=useDisplays()
 const shown=list?.filter(d=>d.brightness!==null)??[]
 if(!shown.length)return null
 return <section className="panel panelDisplays">{shown.map(d=><div key={d.id}><small className="ellipsis">{d.name}</small><Brightness display={d}/></div>)}</section>
}
/** What is running or comes next. Takes no room when there is nothing. */
function Glance(){
 const {state}=useHub()
 // Running ones first, the next to ring on top. One that is done stays for an hour.
 const place=(t:Countdown)=>t.end?Date.parse(t.end):t.finished?1e15:2e15
 const timers=state.clocks.timers.filter(t=>t.end||(t.finished?Date.now()-Date.parse(t.finished)<3600000:t.remaining<t.seconds)).sort((a,b)=>place(a)-place(b)).slice(0,3)
 const next=sorted(state.reminders.filter(r=>!r.done))[0]
 // A new minute redraws the panel, so a reminder turns late on time.
 if(!timers.length&&!next)return null
 const late=next&&Date.parse(due(next))<=Date.now()
 return <section className="panel glance" aria-label="Coming up">
  {timers.map(t=><TimerRow key={t.id} timer={t}/>)}
  {next&&<div className="glanceRow"><AlarmClock size={15}/><button className="ellipsis grow" title={next.title} onClick={()=>go('reminders')}>{next.title}</button><small className={late?'late':''}>{when(due(next),state.settings.use24Hour)}</small></div>}
 </section>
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
   <TapeRow/>
   {audio?<SoundPanel home/>:<section className="panel"><Loading/></section>}
   <PanelDisplays/>
   <MediaCard compact/>
   <Glance/>
   <HabitStrip max={2}/>
   {clips.length>0&&<section className="panel trayClips"><div className="row"><ClipboardList size={15}/><small className="grow">Recent copies</small><Button small tone="quiet" onClick={()=>go('clipboard')}>See all</Button></div>{clips.slice(0,3).map(c=><ClipRow compact clip={c} key={c.id}/>)}</section>}
 </div></div>
}
