import {NetworkCheckPanel} from './NetworkCheck'
import {useState} from 'react'
import {Activity,ArrowDown,ArrowUp,ArrowUpRight,ChartNoAxesCombined,Copy,Cpu,EthernetPort,FolderOpen,Gpu,HardDrive,MemoryStick,Monitor,Network,Router,Wifi} from 'lucide-react'
import {act,copy,go,useHub} from './bridge'
import {bytes,capacity,pct,rate,trimModel,uptime} from './format'
import {BadgeIcon,Button,Chart,Empty,IconButton,Loading,PageTitle,PanelTitle,Refresh,SearchBox,Segments,Tool} from './shared'
import type {Sample} from './types'
import {DataUsePanel,HistoryPanel} from './Trends'

type Metric = 'cpu'|'ram'|'gpu'|'down'|'up'
const metrics={
 cpu:{icon:Cpu,name:'CPU',color:'iris',get:(s:Sample)=>s.cpu},
 ram:{icon:MemoryStick,name:'Memory',color:'blue',get:pct},
 gpu:{icon:Gpu,name:'GPU',color:'aqua',get:(s:Sample)=>s.gpu},
 down:{icon:Activity,name:'Network',color:'peach',get:(s:Sample)=>s.down},
 up:{icon:ArrowUp,name:'Upload',color:'pink',get:(s:Sample)=>s.up},
}
function MetricDisplay({type,large=false}:{type:Metric;large?:boolean}){
 const {history,sample,info}=useHub()
 const {name,icon,color,get}=metrics[type]
 const raw=sample?get(sample):null
 const network=type==='down'||type==='up'
 const [number,unit]=raw===null?['—','']:network?bytes(raw,1,1000):[Math.round(raw).toString(),'%']
 const points=history.slice(large?-75:-28).map(get).filter(v=>v!=null)
 const limit=network?Math.max(1000,...points)*1.12:100
 const hint=type==='ram'&&sample?capacity(sample.ram-sample.available)+' of '+capacity(sample.ram,0):
   type==='cpu'&&info?trimModel(info.cpu):type==='gpu'&&info?trimModel(info.gpus[0]??'Graphics adapter'):
   network&&sample?rate(type==='down'?sample.up:sample.down):'Collecting samples'
 return <>
   <div className="metricHead"><BadgeIcon icon={icon} color={color} size={17}/><span>{large&&type==='down'?'Download':name}</span></div>
   <div className="metricFlow">
     <strong className={'metricValue'+(network?' bandwidth':'')}>{number}<span>{unit}{unit&&network?'/s':''}</span></strong>
     <div className="metricChart"><Chart series={points} max={limit} large={large} color={'var(--'+color+')'}/></div>
   </div>
   <div className="metricFoot" title={hint}>{network&&(type==='down'?<ArrowUp size={13}/>:<ArrowDown size={13}/>)}<span className="ellipsis">{hint}</span></div>
 </>
}
export function Metrics(){
 return <div className="metrics">{(['cpu','ram','gpu','down'] as const).map(type=>
   <button key={type} className={'panel metric '+type} onClick={()=>go(type==='down'?'network':'performance')}>
      <MetricDisplay type={type}/>
   </button>)}</div>
}

export function PlanSelector(){
 const {sample,info,state}=useHub()
 const active=sample?.scheme??info?.plans.find(p=>p.current)?.id
 if(!info?.plans.length)return <Tool tool="plans">Power options</Tool>
 return <select value={active??''} aria-label="Active power plan" disabled={Boolean(state.active?.scheme)} title={state.active?.scheme?'The active profile sets the power plan. Restore it first.':undefined} onChange={e=>act('power',{id:e.target.value},'Power plan changed')}>
    {info.plans.map(p=><option key={p.id} value={p.id}>{p.name}</option>)}
 </select>
}
export function PerformancePage(){
 const {info,sample,processes}=useHub()
 const [order,setOrder]=useState<'cpu'|'memory'>('memory'),[query,setQuery]=useState('')
 const list=(processes||[]).filter(p=>p.name.toLowerCase().includes(query.trim().toLowerCase())).sort((a,b)=>b[order]-a[order])
 return <>
  <PageTitle title="Performance" sub={sample?'Uptime '+uptime(sample.uptime)+' · '+(info?.threads??'…')+' logical processors':'Sampling hardware…'}>
    <Refresh/><Tool tool="tasks" icon={ChartNoAxesCombined}>Task Manager</Tool>
  </PageTitle>
  <div className="stack">
    <div className="largeCharts">{(['cpu','ram','gpu'] as const).map(m=><div className="panel metric largeMetric" key={m}><MetricDisplay type={m} large/></div>)}</div>
    <HistoryPanel/>
    <section className="panel">
      <PanelTitle title="This PC" icon={Monitor}><PlanSelector/></PanelTitle>
      <dl className="details compactDetails">
       <dt>Windows</dt><dd>{info?.os??'…'}</dd>
       <dt>Processor</dt><dd>{info?.cpu??'…'}</dd>
       <dt>Graphics</dt><dd>{info?.gpus.join(', ')||'Unavailable'}</dd>
       <dt>Memory available</dt><dd>{sample?capacity(sample.available)+' of '+capacity(sample.ram):'…'}</dd>
       {sample?.battery!=null&&<><dt>Battery</dt><dd>{sample.battery}% · {sample.plugged?'Plugged in':'On battery'}</dd></>}
      </dl>
    </section>
    <section className="panel">
     <PanelTitle title="Running apps & processes"><Segments value={order} set={setOrder} label="Sort processes by" items={[['memory','Memory'],['cpu','CPU']]}/></PanelTitle>
     <div className="processHead"><SearchBox placeholder="Find a process" value={query} set={setQuery}/><span>CPU</span><span>Memory</span></div>
     {!processes?<Loading label="Reading processes"/>:list.slice(0,query?100:12).map(p=>
      <div className="processRow" key={p.name}><strong className="ellipsis">{p.name}{p.instances>1&&<span className="subtle"> ({p.instances})</span>}</strong>
        <span>{p.cpu.toFixed(1)}%</span><span>{capacity(p.memory)}</span></div>)}
     {processes&&!list.length&&<Empty compact icon={Cpu} title="No matching processes"/>}
     <p className="hint">Grouped by process name. Memory shows working sets, including shared memory. CPU usage needs two samples.</p>
    </section>
  </div>
 </>
}

export function NetworkPage(){
 const {sample,info}=useHub()
 return <>
  <PageTitle title="Network & storage" sub="Live traffic across active adapters and free space on local drives.">
    <Refresh/><Tool tool="network" icon={Network}>Network settings</Tool>
  </PageTitle>
  <div className="stack">
    <div className="twoColumns">{(['down','up'] as const).map(m=><div className="panel metric largeMetric" key={m}><MetricDisplay type={m} large/></div>)}</div>
    <NetworkCheckPanel/>
    <section className="panel">
      <PanelTitle title="Storage" icon={HardDrive}><Tool tool="storage">Storage settings</Tool></PanelTitle>
      {!info?<Loading label="Reading drives"/>:info.disks.map(d=>{
        const used=100-d.free/d.total*100
        return <div className="drive" key={d.root}>
          <div className="row"><BadgeIcon icon={HardDrive} color={used>90?'peach':'blue'}/>
           <div className="grow"><h3 className="ellipsis" title={d.name}>{d.name} ({d.root.slice(0,2)})</h3><p>{d.format} · {d.type}</p></div>
           <span>{capacity(d.free)} free of {capacity(d.total)}</span>
           <IconButton icon={FolderOpen} label={'Open drive '+d.root} onClick={()=>act('drive',{root:d.root})}/>
          </div>
          <div className="usage"><div style={{width:used+'%',background:used>90?'var(--peach)':'var(--blue)'}}/></div>
        </div>
      })}
    </section>
    <DataUsePanel/>
    <section className="panel">
     <PanelTitle title="Active adapters" icon={Router}><Button small tone="quiet" icon={Wifi} onClick={()=>act('open',{key:'wifi'})}>Wi-Fi <ArrowUpRight size={14}/></Button></PanelTitle>
     {!sample?<Loading/>:sample.adapters.map(a=>
       <details className="adapter" key={a.name}>
        <summary><BadgeIcon icon={a.kind==='Wi-Fi'?Wifi:EthernetPort} color="aqua"/><span className="grow"><strong>{a.name}</strong><small>{a.description}</small></span><span className="meta">{a.speed>0?(a.speed>=1e9?a.speed/1e9+' Gbps':Math.round(a.speed/1e6)+' Mbps'):a.kind}</span><span className="expand">+</span></summary>
        <dl className="details">
          <dt>IPv4</dt><dd className="row selectable">{a.addresses.join(', ')||'Unavailable'}{!!a.addresses.length&&<IconButton icon={Copy} label="Copy address" onClick={()=>copy(a.addresses.join(', '))}/>}</dd>
          <dt>Gateway</dt><dd className="selectable">{a.gateway||'None'}</dd>
          <dt>DNS servers</dt><dd className="selectable">{a.dns.join(', ')||'Unavailable'}</dd>
          <dt>Traffic</dt><dd>{capacity(a.received)} received · {capacity(a.sent)} sent</dd>
        </dl>
       </details>)}
     {sample&&!sample.adapters.length&&<Empty icon={Network} title="No active adapters" compact/>}
    </section>
  </div>
 </>
}
