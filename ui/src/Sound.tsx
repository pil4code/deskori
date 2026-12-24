import {useEffect,useRef,useState,type CSSProperties} from 'react'
import {AudioLines,ChevronDown,Headphones,Mic,MicOff,Music2,Settings2,SlidersHorizontal,Volume,Volume1,Volume2,VolumeX} from 'lucide-react'
import {act,go,openTool,report,rpc,snapshot,update,useHub} from './bridge'
import {BadgeIcon,Button,Empty,IconButton,Loading,PageTitle,PanelTitle,Tool} from './shared'
import {MediaCard} from './Media'
import type {Endpoint,Channel} from './types'

type Level=Endpoint|Channel
function saveLocal(id:string,patch:Partial<Level>){
 const audio=snapshot().audio
 if(!audio)return
 update({audio:{...audio,devices:audio.devices.map(i=>i.id===id?{...i,...patch}:i),sessions:audio.sessions.map(i=>i.id===id?{...i,...patch}:i)}})
}
export function Range({value,set,label,disabled=false}:{value:number;set:(n:number)=>void;label:string;disabled?:boolean}){
 return <input type="range" min="0" max="100" step="1" value={value} onChange={e=>set(e.currentTarget.valueAsNumber)}
   className="range" style={{'--value':value+'%'} as CSSProperties} aria-label={label} aria-valuetext={value+' percent'} disabled={disabled}/>
}
function useAudioLevel(item:Level){
 const [adjusting,setAdjusting]=useState<number|null>(null)
 const queued=useRef<number|null>(null),sending=useRef(false),release=useRef<number|undefined>(undefined)
 const target='input' in item?'device':'session'
 useEffect(()=>()=>{window.clearTimeout(release.current)},[])
 const set=(value:number)=>{
   window.clearTimeout(release.current)
   setAdjusting(value)
   queued.current=value
   if(!sending.current)void flush()
 }
 async function flush(){
   sending.current=true
   try{
     while(queued.current!==null){
       const volume=queued.current
       queued.current=null
       await rpc('audio.set',{target,id:item.id,volume})
       saveLocal(item.id,{volume})
       await new Promise(resolve=>setTimeout(resolve,35))
     }
   }catch(e){queued.current=null;report(e)}
   finally{sending.current=false;release.current=window.setTimeout(()=>setAdjusting(null),450)}
 }
 const toggle=async()=>{
   const muted=!item.muted
   if(await act('audio.set',{target,id:item.id,muted}))saveLocal(item.id,{muted})
 }
 return {level:adjusting??item.volume,set,toggle}
}

function EndpointControl({device,choices}:{device:Endpoint;choices:Endpoint[]}){
 const {level,set,toggle}=useAudioLevel(device)
 const input=device.input,muted=device.muted
 const Icon=input?(muted?MicOff:Mic):(muted?VolumeX:level===0?Volume:level<45?Volume1:Volume2)
 const label=input?'Microphone':'Output'
 return <div className={'endpoint'+(muted?' mutedLevel':'')}>
   <div className="endpointHead">
     <div className="devicePicker">
       <span className="ellipsis" title={device.name}>{device.name}</span><ChevronDown size={14}/>
       <select aria-label={'Default '+label.toLowerCase()} value={device.id} title={device.name}
          onChange={e=>act('audio.default',{id:e.target.value},label+' changed')}>
         {choices.map(d=><option key={d.id} value={d.id}>{d.name}</option>)}
       </select>
     </div>
     <span className="levelValue">{muted?'Muted':level+'%'}</span>
   </div>
   <div className="sliderRow">
     <IconButton icon={Icon} size={19} className="mute" label={(muted?'Unmute ':'Mute ')+label.toLowerCase()} onClick={toggle}/>
     <Range value={level} set={set} label={label+' volume'}/>
   </div>
 </div>
}
export function SoundPanel({home=false}:{home?:boolean}){
 const {audio}=useHub()
 return <section className="panel soundPanel">
   <PanelTitle title={home?'Sound':'Playback & recording'} icon={home?undefined:Headphones}>
     {home?<Button small tone="quiet" icon={SlidersHorizontal} onClick={()=>go('sound')}>Mixer</Button>:
       <Button small icon={Volume2} onClick={()=>act('audio.test')}>Test sound</Button>}
   </PanelTitle>
   {!audio?<Loading label="Getting audio devices"/>:audio.error?<p className="errorText">{audio.error}</p>:
    <div className="audioControls">{[false,true].map(input=>{
      const choices=audio.devices.filter(d=>d.input===input)
      const device=choices.find(d=>d.primary)
      return device?<EndpointControl key={device.id} device={device} choices={choices}/>:
         <div key={String(input)} className="noDevice"><BadgeIcon icon={input?MicOff:VolumeX}/><span>No default {input?'microphone':'output'}</span><Button tone="quiet" small onClick={()=>openTool('sound')}>Set up</Button></div>
    })}</div>}
 </section>
}

function ChannelRow({item}:{item:Level}){
 const {level,set,toggle}=useAudioLevel(item)
 const device='input'in item
 return <div className={'channel'+(item.muted?' mutedLevel':'')}>
   <BadgeIcon icon={device?(item.input?Mic:Headphones):Music2} color={device?'aqua':'iris'}/>
   <div className="grow">
     <h3 title={item.name} className="ellipsis">{item.name}</h3>
     <p>{device?(item.input?'Microphone':'Playback')+(item.primary?' · Default':''):item.active?'Playing':'Inactive'}</p>
   </div>
   <div className="channelSlider"><IconButton label={(item.muted?'Unmute ':'Mute ')+item.name} className="mute" icon={device&&item.input?(item.muted?MicOff:Mic):(item.muted?VolumeX:Volume2)} onClick={toggle}/>
   <Range value={level} set={set} label={item.name+' volume'}/><span className="levelValue">{level}%</span></div>
 </div>
}
export function SoundPage(){
 const {audio}=useHub()
 return <>
   <PageTitle title="Sound" sub="Choose Windows defaults and balance individual apps."><Tool tool="sound" icon={Settings2}>Sound settings</Tool></PageTitle>
   <div className="stack">
    <MediaCard/>
    <div className="twoColumns">
      <SoundPanel/>
      <section className="panel audioGuide">
       <PanelTitle title="Windows audio" icon={AudioLines}/>
       <p>Switching a device updates the default for media and system sound. Calling apps can use their own communication device.</p>
       <div className="wrap">
         <Tool tool="legacySound">More sound options</Tool>
         <Tool tool="mixer">Windows mixer</Tool>
       </div>
      </section>
    </div>
    <section className="panel">
     <PanelTitle title="App mixer"><span className="meta">Default output</span></PanelTitle>
     {!audio?<Loading/>:audio.sessions.length?audio.sessions.map(s=><ChannelRow item={s} key={s.id}/>):audio.error?<p>{audio.error}</p>:<Empty compact icon={Music2} title="No audio sessions" sub="Apps appear here when they use your default output."/>}
    </section>
    <section className="panel">
      <PanelTitle title="All sound devices"><span className="count">{audio?.devices.length??0}</span></PanelTitle>
      {audio?.devices.map(d=><ChannelRow item={d} key={d.id}/>)}
      {audio?.error&&!audio.devices.length&&<p>{audio.error}</p>}
      {audio&&!audio.error&&!audio.devices.length&&<Empty compact icon={Headphones} title="No active audio devices"/>}
    </section>
   </div>
 </>
}
