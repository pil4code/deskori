import {useMemo,useState} from 'react'
import {ArrowUpRight,Bluetooth,Camera,ChevronRight,CircleAlert,Copy,Cpu,HardDrive,Headphones,Keyboard,Monitor,Mouse,Network,Pin,PinOff,Plug,Printer,Usb,Wrench,type LucideIcon} from 'lucide-react'
import {act,copy,pop,useHub} from './bridge'
import {BadgeIcon,Button,Empty,IconButton,Loading,Modal,PageTitle,Refresh,SearchBox,Tool} from './shared'
import type {Hardware} from './types'

const groups:Record<string,[LucideIcon,string]>={
 Audio:[Headphones,'iris'],Bluetooth:[Bluetooth,'blue'],Cameras:[Camera,'aqua'],Displays:[Monitor,'blue'],
 Input:[Keyboard,'peach'],Storage:[HardDrive,'aqua'],Network:[Network,'blue'],Printers:[Printer,'pink'],USB:[Usb,'iris'],System:[Cpu,'gray']
}
export function deviceIcon(d:Hardware){
 return d.className==='Mouse'?Mouse:groups[d.group]?.[0]??Plug
}
function PinControl({device}:{device:Hardware}){
 const pinned=useHub().state.pins.includes(device.id)
 return <IconButton icon={pinned?PinOff:Pin} className={pinned?'marked':''} label={pinned?'Unpin device':'Pin device'} onClick={()=>act('device.pin',{id:device.id,name:device.name})}/>
}
function DeviceStatus({d}:{d:Hardware}){
 return <span className={'status'+(d.problem?' warning':d.problem===null?' neutral':'')}><i/>{d.problem?'Code '+d.problem:d.problem===null?'Unknown':'Present'}</span>
}
export function DeviceDialog({item:d}:{item:Hardware}){
 const {devices}=useHub()
 const present=devices?.some(v=>v.id===d.id)
 return <Modal title="Device details" wide>
   <div className="formBody">
    <div className="row deviceDetail"><BadgeIcon icon={deviceIcon(d)} color={groups[d.group]?.[1]}/><div className="grow"><h2>{d.name}</h2><p>{d.group}</p></div><PinControl device={d}/></div>
    <dl className="details">
      <dt>Status</dt><dd>{present?<DeviceStatus d={d}/>:'Disconnected'}</dd>
      <dt>Device class</dt><dd>{d.className||'Unknown'}</dd>
      <dt>Manufacturer</dt><dd>{d.maker||'Unknown'}</dd>
      <dt>Driver version</dt><dd>{d.driver||'Unavailable'}</dd>
      {d.location&&<><dt>Location</dt><dd>{d.location}</dd></>}
      <dt>Instance ID</dt><dd className="selectable">{d.id}</dd>
    </dl>
    {!!d.problem&&<div className="hint warning"><CircleAlert size={16}/>{d.problem===39?'Windows could not load this driver.':'Windows reported a device issue.'} Open Properties for details and driver options.</div>}
   </div>
   <div className="formFoot">
     <Button icon={Copy} onClick={()=>copy(d.id)}>Copy ID</Button><span className="grow"/>
     <Button tone="primary" icon={ArrowUpRight} disabled={!present} onClick={()=>act('properties',{id:d.id})}>Windows properties</Button>
   </div>
 </Modal>
}

export function DevicesPage(){
 const {devices,state:{pins}}=useHub()
 const [query,setQuery]=useState(''),[group,setGroup]=useState('All')
 const [limit,setLimit]=useState(40)
 const counts=useMemo(()=>{
   const c:Record<string,number>={All:devices?.length??0,Pinned:0,Issues:0}
   for(const d of devices??[]){
     c[d.group]=(c[d.group]??0)+1
     if(d.problem)c.Issues++
     if(pins.includes(d.id))c.Pinned++
   }
   return c
 },[devices,pins])
 const list=useMemo(()=>{
   const q=query.toLowerCase().trim()
   const visible=(devices||[]).filter(d=>{
     if(group!=='All'&&group!==d.group&&!(group==='Pinned'&&pins.includes(d.id))&&!(group==='Issues'&&d.problem))return false
     return !q||[d.name,d.group,d.maker,d.id,d.className,d.driver].join(' ').toLowerCase().includes(q)
   })
   const score=(d:Hardware)=>pins.includes(d.id)?-3:d.problem?-2:d.group==='System'?4:d.className==='HIDClass'?3:d.group==='Audio'||d.group==='Displays'?0:1
   return visible.sort((a,b)=>score(a)-score(b))
 },[devices,group,pins,query])
 return <>
  <PageTitle title="Devices" sub={devices?devices.length+' present in Windows · '+counts.Issues+' flagged':'Checking connected hardware…'}>
    <Refresh/><Tool tool="manager" icon={Wrench}>Device Manager</Tool><Tool tool="bluetooth" icon={Bluetooth}>Pair device</Tool>
  </PageTitle>
  <div className="toolbar">
    <SearchBox placeholder="Find devices and drivers" value={query} set={q=>{setQuery(q);setLimit(40)}}/>
    <div className="row">
      <button className={'filter'+(group==='Pinned'?' selected':'')} onClick={()=>setGroup(group==='Pinned'?'All':'Pinned')}><Pin size={15}/> Pinned {counts.Pinned}</button>
      <select aria-label="Device category" value={group} onChange={e=>{setGroup(e.target.value);setLimit(40)}}>
       {['All','Pinned','Issues',...Object.keys(groups).filter(g=>counts[g])].map(g=><option key={g} value={g}>{g==='All'?'All devices':g} ({counts[g]})</option>)}
      </select>
    </div>
  </div>
  <section className="panel deviceList">
    {!devices?<Loading label="Reading device information"/>:list.slice(0,limit).map(d=>
      <div className="deviceRow" key={d.id}>
        <button className="deviceButton" onClick={()=>pop({kind:'device',item:d})}>
          <BadgeIcon icon={deviceIcon(d)} color={groups[d.group]?.[1]}/>
          <span className="grow"><strong className="ellipsis" title={d.name}>{d.name}</strong><small className="ellipsis">{d.group}{d.maker?' · '+d.maker:''}</small></span>
          <DeviceStatus d={d}/>
          <ChevronRight className="muted" size={16}/>
        </button>
        <PinControl device={d}/>
      </div>)}
    {devices&&!list.length&&<Empty icon={group==='Pinned'?Pin:Plug} title={group==='Pinned'&&!query?'No pinned devices connected':'No matching devices'} sub={group==='Pinned'?'Pin hardware in the device list for quick access.':'Try another search or category.'}/>}
    {list.length>limit&&<div className="more"><Button onClick={()=>setLimit(n=>n+60)}>Show more · {list.length-limit} remaining</Button></div>}
  </section>
 </>
}
