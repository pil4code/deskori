import {useEffect,useState} from 'react'
import {AppWindow,Eraser,FileSearch,FolderOpen,HeartPulse,PackageOpen,Rocket,ShieldCheck,Trash2} from 'lucide-react'
import {confirmAction,report,rpc,toast,useHub} from './bridge'
import {capacity} from './format'
import {BadgeIcon,Button,CheckCircle,Empty,Failed,IconButton,Loading,PageTitle,PanelTitle,SearchBox,Segments,Switch,Tool} from './shared'
import type {BigFile,CleanupItem,DriveHealth,InstalledApp,StartupApp} from './types'

function useLoad<T>(command:string){
 const [data,set]=useState<T|null>(null),[error,setError]=useState('')
 const load=()=>{setError('');return rpc<T>(command).then(set).catch(e=>setError(e.message))}
 useEffect(()=>{void load()},[command])
 return {data,set,load,error}
}

function Cleanup(){
 const {data,load,error}=useLoad<CleanupItem[]>('care.scan')
 const {data:drives,load:loadDrives,error:driveError}=useLoad<DriveHealth[]>('care.health')
 const [picked,pick]=useState<string[]>(['temp','crash','reports'])
 const chosen=data?.filter(i=>picked.includes(i.key)&&i.files>0)??[]
 const total=chosen.reduce((sum,i)=>sum+i.bytes,0)
 function clean(){
   const bin=chosen.some(i=>i.key==='bin')
   confirmAction('Clean '+capacity(total)+'?',chosen.map(i=>i.name).join(', ')+' will be permanently deleted.'+(bin?' Files in the Recycle Bin cannot be restored afterwards.':'')+' Files in use are skipped.','Clean up',async()=>{
     try{
       const done=await rpc<{bytes:number;files:number;binFailed?:boolean}>('care.clean',{keys:chosen.map(i=>i.key)})
       const removed=done.files.toLocaleString('en-US')+(done.files===1?' file removed':' files removed')
       toast(capacity(done.bytes)+' freed',removed+(done.binFailed?'. Windows could not empty the Recycle Bin.':''),done.binFailed)
     }finally{void load()}
   },true)
 }
 return <>
  <section className="panel">
   <PanelTitle title="Clean up" icon={Eraser}>{!error&&data&&<Button tone="primary" small disabled={!chosen.length} onClick={clean}>{chosen.length?'Clean '+capacity(total):picked.length?'Nothing to clean':'Nothing selected'}</Button>}</PanelTitle>
   {error?<Failed error={error} retry={load}/>:!data?<Loading label="Measuring"/>:data.map(i=><div className="listRow" key={i.key}>
     <CheckCircle done={picked.includes(i.key)} label={'Include '+i.name} onClick={()=>pick(p=>p.includes(i.key)?p.filter(k=>k!==i.key):[...p,i.key])}/>
     <div className="grow"><h3>{i.name}</h3><p>{i.detail}</p></div><span className="amount">{i.files?capacity(i.bytes):'Empty'}</span></div>)}
  </section>
  <section className="panel">
   <PanelTitle title="Drive health" icon={HeartPulse}/>
   {driveError?<Failed error={driveError} retry={loadDrives}/>:!drives?<Loading/>:drives.length?drives.map((d,i)=><div className="listRow" key={d.name+i}><BadgeIcon icon={HeartPulse} color={d.health==='Healthy'?'aqua':'peach'}/><div className="grow"><h3>{d.name}</h3><p>{d.kind} · {capacity(d.size,0)}</p></div><span className={'status'+(d.health==='Healthy'?'':' warning')}><i/>{d.health}</span></div>):<p>Windows did not report drive health on this PC.</p>}
  </section>
 </>
}
function Startup(){
 const {data,set,load,error}=useLoad<StartupApp[]>('care.startup')
 const [busy,setBusy]=useState('')
 async function toggle(app:StartupApp,value:boolean){
   setBusy(app.id)
   try{set(await rpc<StartupApp[]>('care.startup.set',{id:app.id,value}));toast(app.name+(value?' starts with Windows':' no longer starts with Windows'))}
   catch(e){report(e)}finally{setBusy('')}
 }
 return <section className="panel">
   <PanelTitle title="Apps that start with Windows" icon={Rocket}><Tool tool="startup">Startup settings</Tool></PanelTitle>
   {error?<Failed error={error} retry={load}/>:!data?<Loading/>:data.length?data.map(a=><div className="listRow" key={a.id}><BadgeIcon icon={AppWindow} color={a.enabled?'aqua':'gray'}/><div className="grow"><h3>{a.name}</h3><p className="ellipsis" title={a.command}>{a.source}{a.editable?'':' · Change in Startup settings'}</p></div>
     <Switch label={'Start '+a.name+' with Windows'} value={a.enabled} disabled={!a.editable||!!busy} onChange={v=>toggle(a,v)}/></div>):<Empty compact icon={Rocket} title="No startup apps"/>}
 </section>
}
function LargeFiles(){
 const {info}=useHub()
 const [scope,setScope]=useState('user'),[files,setFiles]=useState<BigFile[]|null>(null),[busy,setBusy]=useState(false)
 useEffect(()=>()=>{void rpc('care.cancel').catch(()=>{})},[])
 async function scan(){
   setBusy(true)
   try{const found=await rpc<BigFile[]|null>('care.large',{scope});if(found)setFiles(found)}catch(e){report(e)}finally{setBusy(false)}
 }
 const name=(path:string)=>path.slice(path.lastIndexOf('\\')+1)
 return <section className="panel">
   <PanelTitle title="Large files" icon={FileSearch}>
     <select aria-label="Where to look" value={scope} disabled={busy} onChange={e=>{setScope(e.target.value);setFiles(null)}}><option value="user">My files</option>{info?.disks.map(d=><option key={d.root} value={d.root}>{d.name} ({d.root.slice(0,2)})</option>)}</select>
     {busy?<Button onClick={()=>void rpc('care.cancel')}>Stop</Button>:<Button tone="primary" onClick={scan}>Scan</Button>}
   </PanelTitle>
   {busy?<Loading label="Looking for files over 50 MB"/>:!files?<Empty compact icon={FileSearch} title="Find what takes up space" sub="Lists up to 60 files over 50 MB. Windows, installed programs and online-only files are left out."/>:files.length?files.map(f=><div className="listRow" key={f.path}><div className="grow"><h3 className="ellipsis">{name(f.path)}</h3><p className="ellipsis" title={f.path}>{f.path}</p></div><span className="amount">{capacity(f.size)}</span>
     <IconButton icon={FolderOpen} label={'Show '+name(f.path)+' in its folder'} onClick={()=>rpc('care.reveal',{id:f.path}).catch(report)}/>
     <IconButton icon={Trash2} className="dangerHover" label={'Move '+name(f.path)+' to Recycle Bin'} onClick={()=>confirmAction('Move to Recycle Bin?',name(f.path)+' ('+capacity(f.size)+'). Only remove files you recognize. Apps and games can stop working without theirs. In a synced folder it is also removed from your other devices.','Move to Recycle Bin',async()=>{setFiles(await rpc<BigFile[]>('care.recycle',{id:f.path}));toast('Moved to Recycle Bin')},true)}/></div>):<Empty compact icon={ShieldCheck} title="No files over 50 MB here"/>}
 </section>
}
/** Also shown on the Storage map page. */
export function Installed(){
 const {data,load,error}=useLoad<InstalledApp[]>('care.installed')
 const [query,setQuery]=useState(''),[order,setOrder]=useState<'name'|'size'>('size'),[all,setAll]=useState(false)
 const q=query.trim().toLowerCase()
 const list=(data??[]).filter(a=>(a.name+' '+a.publisher).toLowerCase().includes(q)).sort((a,b)=>order==='size'?b.size-a.size:a.name.localeCompare(b.name))
 const shown=all||q?list:list.slice(0,30)
 return <section className="panel">
   <PanelTitle title="Installed apps" icon={PackageOpen}><Tool tool="apps">Uninstall in Windows</Tool></PanelTitle>
   <div className="toolbar"><SearchBox placeholder="Find an installed app" value={query} set={setQuery}/><Segments label="Sort apps by" value={order} set={setOrder} items={[['size','Size'],['name','Name']]}/></div>
   {error?<Failed error={error} retry={load}/>:!data?<Loading/>:shown.map(a=><div className="listRow" key={a.name+a.version}><div className="grow"><h3 className="ellipsis">{a.name}</h3><p className="ellipsis">{[a.publisher,a.version].filter(Boolean).join(' · ')||'Unknown publisher'}</p></div><span className="amount">{a.size?capacity(a.size):'—'}</span></div>)}
   {data&&!list.length&&<Empty compact icon={PackageOpen} title="No matching apps"/>}
   {shown.length<list.length&&<div className="more"><Button onClick={()=>setAll(true)}>Show all {list.length}</Button></div>}
 </section>
}
type Tab='clean'|'startup'|'files'|'apps'
export function CarePage(){
 const [tab,setTab]=useState<Tab>('clean')
 return <>
  <PageTitle title="PC care" sub="Free up space and decide what runs when you sign in."/>
  <div className="toolbar"><Segments<Tab> label="PC care section" value={tab} set={setTab} items={[['clean','Clean up'],['startup','Startup'],['files','Large files'],['apps','Apps']]}/></div>
  <div className="stack">{tab==='clean'?<Cleanup/>:tab==='startup'?<Startup/>:tab==='files'?<LargeFiles/>:<Installed/>}</div>
 </>
}
