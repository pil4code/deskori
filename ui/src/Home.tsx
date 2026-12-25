import {useState} from 'react'
import {Activity,ArrowUpRight,BellOff,Bluetooth,Camera,Coffee,Crop,Pipette,ClipboardList,FolderOpen,Gamepad2,HardDrive,MicOff,Monitor,Moon,Network,NotebookPen,PinOff,Plug,Power,RefreshCw,SlidersHorizontal,VolumeX,Wifi,type LucideIcon} from 'lucide-react'
import {act,allWidgets,go,openTool,pop,report,rpc,settings,snapshot,useHub} from './bridge'
import {BadgeIcon,Button,Form,IconButton,Modal,PageTitle,PanelTitle,Toggle} from './shared'
import {FocusCard} from './Focus'
import {Metrics} from './Performance'
import {MediaCard} from './Media'
import {capture,pickColor} from './Tools'
import {SoundPanel} from './Sound'
import {Upcoming} from './Reminders'
import {HabitStrip} from './Habits'
import {TaskStrip} from './Tasks'
import {deviceIcon} from './Devices'
import type {Widget} from './types'

const names:Record<Widget,string>={metrics:'Performance cards',media:'Now playing',sound:'Sound',focus:'Focus timer',controls:'Quick controls',reminders:'Reminders',habits:'Habits',tasks:'Tasks',pins:'Pinned devices'}
const defaults=['awake','quiet','bluetooth','display']
type Tile={title:string;icon:LucideIcon;color:string;detail:string;action:()=>void;active?:boolean;disabled?:boolean}
function tiles():Record<string,Tile>{
 const {state,runtime,audio}=snapshot()
 const mic=audio?.devices.find(d=>d.primary&&d.input)
 const output=audio?.devices.find(d=>d.primary&&!d.input)
 const tool=(title:string,key:string,icon:LucideIcon,color:string):Tile=>({title,icon,color,action:()=>openTool(key),detail:'Open '+title})
 return {
  awake:{title:'Keep awake',icon:Coffee,color:'peach',detail:'Keep the PC and display awake while Deskori is running',active:runtime.awake,action:()=>act('awake',{value:!runtime.awake})},
  quiet:{title:'Quiet mode',icon:BellOff,color:'iris',detail:'Silence Deskori banners',active:state.settings.quiet,action:()=>settings({quiet:!state.settings.quiet})},
  mic:{title:'Mute mic',icon:MicOff,color:'pink',detail:'Mute or unmute the default microphone',active:!!mic?.muted,disabled:!mic,action:()=>mic&&act('audio.set',{id:mic.id,target:'device',muted:!mic.muted})},
  output:{title:'Mute output',icon:VolumeX,color:'aqua',detail:'Mute or unmute the default output',active:!!output?.muted,disabled:!output,action:()=>output&&act('audio.set',{id:output.id,target:'device',muted:!output.muted})},
  bluetooth:tool('Bluetooth','bluetooth',Bluetooth,'blue'),display:tool('Display','display',Monitor,'aqua'),
  wifi:tool('Wi-Fi','wifi',Wifi,'blue'),network:tool('Network','network',Network,'aqua'),night:tool('Night light','night',Moon,'peach'),
  camera:tool('Camera','camera',Camera,'pink'),storage:tool('Storage','storage',HardDrive,'blue'),
  tasks:tool('Task Manager','tasks',Activity,'aqua'),files:tool('Files','files',FolderOpen,'peach'),
  gaming:tool('Game Mode','gaming',Gamepad2,'iris'),updates:tool('Updates','updates',RefreshCw,'blue'),
  power:tool('Power plans','plans',Power,'peach'),
  capture:{title:'Screenshot',icon:Crop,color:'pink',detail:'Select an area to capture',action:()=>void capture(true).catch(report)},
  color:{title:'Pick color',icon:Pipette,color:'aqua',detail:'Copy a color from the screen',action:()=>void pickColor().catch(report)},
  clipboard:{title:'Clipboard',icon:ClipboardList,color:'blue',detail:'Open clipboard history',action:()=>go('clipboard')},
  note:{title:'New note',icon:NotebookPen,color:'iris',detail:'Create a note',action:()=>pop({kind:'note'})},
 }
}
function tileKeys(){
 try{
   const keys=snapshot().state.settings?.tiles??JSON.parse(localStorage.getItem('tiles')||'null')
   const library=tiles()
   if(Array.isArray(keys)&&keys.length===4&&new Set(keys).size===4&&keys.every((k:string)=>Object.hasOwn(library,k)))return keys as string[]
 }catch{ /* reset invalid layout */ }
 return defaults
}
export function Customize(){
 const {widgets}=useHub()
 const [draft,setDraft]=useState(widgets)
 const [keys,setKeys]=useState(tileKeys)
 const available=tiles()
 function pick(i:number,key:string){
   const next=[...keys],old=next.indexOf(key)
   if(old!==-1)next[old]=keys[i]
   next[i]=key
   setKeys(next)
 }
 return <Modal title="Customize overview" wide>
  <Form submit="Apply layout" onSave={async()=>{
    if(!draft.some(w=>!['pins','habits','tasks'].includes(w)))throw new Error('Choose at least one main section.')
    await rpc('settings',{...snapshot().state.settings,widgets:draft,tiles:keys})
  }} footer={<Button tone="quiet" onClick={()=>{setDraft(allWidgets);setKeys(defaults)}}>Reset</Button>}>
    <div className="widgetToggles">{allWidgets.map(id=><Toggle key={id} label={names[id]} value={draft.includes(id)} onChange={v=>setDraft(v?[...draft,id]:draft.filter(i=>i!==id))}/>)}</div>
    {draft.includes('controls')&&<><h3>Quick control shortcuts</h3>
      <div className="tilePicker">{keys.map((key,i)=>
        <label key={i} className="field">Position {i+1}<select value={key} onChange={e=>pick(i,e.target.value)}>
          {Object.entries(available).map(([id,t])=><option key={id} value={id}>{t.title}</option>)}
        </select></label>)}</div></>}
  </Form>
 </Modal>
}

function Control({title,icon:Icon,color,active,action,detail,disabled}:Tile){
 const toggle=active!==undefined
 return <button className={'control ink-'+color+(active?' on':'')} title={detail} aria-pressed={active} disabled={disabled} onClick={action}>
   <span className="controlTop"><span className="controlIcon"><Icon size={20}/></span>{toggle?<span className={'tinySwitch'+(active?' active':'')}><i/></span>:<ArrowUpRight className="muted" size={14}/>}</span>
   <span>{title}</span>
 </button>
}
function QuickControls(){
 const available=tiles()
 return <section className="panel controls">
  <PanelTitle title="Quick controls"/>
  <div className="controlGrid">{tileKeys().map(key=><Control key={key} {...available[key]}/>)}</div>
 </section>
}

function PinnedDevices(){
 const {state:{pins,pinNames},devices}=useHub()
 if(!devices||!pins.length)return null
 return <section className="panel">
  <PanelTitle title="Pinned devices" page="devices"/>
  <div className="shortcutGrid">{pins.map(id=>{
    const d=devices.find(x=>x.id===id)
    const name=d?.name||pinNames?.[id]||'Pinned device'
    return <div key={id} className="shortcut">
      <button className="launch" disabled={!d} onClick={()=>d&&pop({kind:'device',item:d})} title={name}>
       <BadgeIcon icon={d?deviceIcon(d):Plug} color={d?.problem?'peach':d?'aqua':'gray'}/>
       <span className="grow"><strong className="ellipsis">{name}</strong><small>{d?d.problem?'Code '+d.problem:d.group:'Disconnected'}</small></span>
      </button>
      <IconButton icon={PinOff} label={'Unpin '+name} onClick={()=>act('device.pin',{id})}/>
    </div>
  })}</div>
 </section>
}
export function Home(){
 const {state,widgets}=useHub()
 const today=new Date().toLocaleDateString('en-US',{weekday:'long',month:'long',day:'numeric'})
 const active=state.presets.find(p=>p.id===state.active?.profileId)
 return <>
   <PageTitle title="Overview" sub={today}>
     {active&&<Button icon={Gamepad2} onClick={()=>go('gaming')}>{active.name} active</Button>}
     <Button icon={SlidersHorizontal} onClick={()=>pop({kind:'customize'})}>Customize</Button>
   </PageTitle>
   <div className="stack homeStack">
    {widgets.includes('metrics')&&<Metrics/>}
    {widgets.includes('media')&&<MediaCard compact/>}
    <div className="overviewGrid">
      {widgets.includes('sound')&&<SoundPanel home/>}
      {widgets.includes('focus')&&<FocusCard home/>}
      {widgets.includes('controls')&&<QuickControls/>}
      {widgets.includes('reminders')&&<Upcoming/>}
    </div>
    {widgets.includes('habits')&&<HabitStrip/>}
    {widgets.includes('tasks')&&<TaskStrip/>}
    {widgets.includes('pins')&&<PinnedDevices/>}
   </div>
 </>
}
