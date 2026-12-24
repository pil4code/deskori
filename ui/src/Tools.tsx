import {useEffect,useState} from 'react'
import {AppWindow,Crop,FolderOpen,Keyboard,Monitor,Pipette,Search} from 'lucide-react'
import {act,copy,report,rpc,settings,toast,update,useHub} from './bridge'
import {AsyncButton,Button,Empty,IconButton,Loading,PageTitle,PanelTitle,SearchBox,Toggle} from './shared'
import type {HotkeyName,StartApp} from './types'

export async function capture(area:boolean){
 const saved=await rpc<{name:string;copied:boolean}|null>(area?'capture.area':'capture.screen')
 if(saved)toast(saved.copied?'Screenshot copied and saved':'Screenshot saved',saved.name)
}
export async function pickColor(){
 const hex=await rpc<string|null>('color.pick')
 if(hex)toast(hex+' copied')
}
export async function loadApps(){
 try{update({apps:await rpc<StartApp[]>('apps.list')})}catch(e){report(e)}
}
const keys:[HotkeyName,string,string][]=[['capture','Screenshot an area','S'],['clipboard','Open clipboard history','V'],['color','Pick a color','C'],['mic','Mute or unmute the microphone','M']]
export function HotkeySettings(){
 const {state:{settings:p}}=useHub()
 const active=p.hotkeys??[]
 return <>{keys.map(([key,label,letter])=><Toggle key={key} label={label} sub={'Ctrl + Alt + Shift + '+letter} value={active.includes(key)}
   onChange={on=>settings({hotkeys:on?[...active,key]:active.filter(k=>k!==key)})}/>)}</>
}
function rgb(hex:string){const n=parseInt(hex.slice(1),16);return `rgb(${n>>16}, ${n>>8&255}, ${n&255})`}
export function ToolsPage(){
 const {state:{colors},apps}=useHub()
 const [query,setQuery]=useState('')
 useEffect(()=>{if(!apps)void loadApps()},[])
 const q=query.trim().toLowerCase()
 const list=(apps??[]).filter(a=>a.name.toLowerCase().includes(q))
 return <>
  <PageTitle title="Tools" sub="Small everyday helpers in one place."/>
  <div className="stack">
   <div className="twoColumns">
    <section className="panel toolPanel">
      <PanelTitle title="Screenshots" icon={Crop}><IconButton icon={FolderOpen} label="Open screenshots folder" onClick={()=>act('capture.folder')}/></PanelTitle>
      <p>Saved to Pictures, in the Deskori folder, and copied to your clipboard.</p>
      <div className="wrap"><AsyncButton tone="primary" icon={Crop} run={()=>capture(true)}>Select an area</AsyncButton><AsyncButton icon={Monitor} run={()=>capture(false)}>Whole screen</AsyncButton></div>
    </section>
    <section className="panel toolPanel">
      <PanelTitle title="Color picker" icon={Pipette}>{colors.length>0&&<Button small tone="quiet" onClick={()=>act('color.clear')}>Clear</Button>}</PanelTitle>
      {colors.length?<div className="pickedColors">{colors.map(c=><button key={c} style={{background:c}} title={c+' · '+rgb(c)} aria-label={'Copy '+c} onClick={()=>copy(c)}/>)}</div>:<p>Pick any pixel on your screen. Its color code is copied for you.</p>}
      <div className="wrap"><AsyncButton tone="primary" icon={Pipette} run={pickColor}>Pick a color</AsyncButton></div>
    </section>
   </div>
   <section className="panel">
     <PanelTitle title="App launcher" icon={AppWindow}><SearchBox placeholder="Find an app" value={query} set={setQuery}/></PanelTitle>
     {!apps?<Loading label="Reading your apps"/>:list.length?<div className="appGrid">{list.slice(0,q?60:18).map(a=><button key={a.id} title={a.name} onClick={()=>act('apps.launch',{id:a.id},'Opening '+a.name)}><span className="appLetter">{[...a.name][0].toUpperCase()}</span><span className="ellipsis">{a.name}</span></button>)}</div>:<Empty compact icon={Search} title="No matching apps"/>}
     {apps&&!q&&list.length>18&&<p className="hint moreApps">Search to find all {apps.length} apps. They also show up in Ctrl K.</p>}
   </section>
   <section className="panel"><PanelTitle title="Global shortcuts" icon={Keyboard}/><HotkeySettings/></section>
  </div>
 </>
}
