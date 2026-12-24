import {useEffect,useRef,useState,useSyncExternalStore,type ReactNode} from 'react'
import {ArrowRight,CheckCheck,CircleAlert,CircleCheck,CircleX,Copy,CopyCheck,FileCheck2,FileText,Files,FolderOpen,Image,Images,ListX,PencilLine,Plus,Search,Sparkles,Trash2,Undo2,X} from 'lucide-react'
import {act,confirmAction,copy,report,rpc,toast,useHub} from './bridge'
import {capacity,when} from './format'
import {compareSums,sumNames,type Sums} from './checksum'
import {AsyncButton,BadgeIcon,Button,CheckCircle,Empty,Failed,IconButton,Loading,PageTitle,PanelTitle,Segments,Toggle} from './shared'
import './files.css'

type Tab='rename'|'same'|'pictures'|'check'
type Picked={id:string;name:string;folder:string;size:number}
type Undo={count:number;at:string;from:string;to:string}
type SameFile={id:string;path:string;size:number;modified:string}
type SameGroup={id:string;size:number;files:SameFile[]}
type Scan={groups:SameGroup[];files:number;unread:number;more:number}
type Host={busy:string|null;renames:number;undo:Undo|null;pictures:Picked[];check:Picked|null;formats:string[];folder:string|null;scan:Scan|null;converted:boolean}
type Job={kind:string;stage?:string;done?:number;total?:number}
type Row={id:string;folder:string;from:string;to:string;problem:string|null}
type Renamed={done:number;total:number;stopped:string|null;file:string|null;left:string[]}
type Converted={saved:number;total:number;before:number;after:number;animated:number;problems:string[];failed:number;stopped:boolean;folders:number}
type Recycled={groups:SameGroup[];moved:number;bytes:number;problems:string[];stopped:boolean}
type Note={good:boolean;title:string;lines:string[]}
const plain={find:'',replace:'',matchCase:false,before:'',after:'',case:'keep',date:'none',datePlace:'start',time:false,number:'none',start:1,digits:2,order:'name',trim:false}
const size={format:'jpeg',quality:85,side:'none',limit:'1920',clean:true}

// Kept outside the page, so work goes on and results stay while another page is open.
let view={tab:'rename' as Tab,host:null as Host|null,failed:'',job:null as Job|null,own:false,rules:plain,list:0,notes:{} as Partial<Record<Tab,Note|null>>,
 minimum:0,marked:[] as string[],options:size,sums:null as Sums|null,pasted:''}
type View=typeof view
const listeners=new Set<()=>void>()
function change(values:Partial<View>){view={...view,...values};listeners.forEach(f=>f())}
const useView=()=>useSyncExternalStore(f=>{listeners.add(f);return ()=>{listeners.delete(f)}},()=>view)
const host=(values:Partial<Host>)=>change({host:{...view.host!,...values}})
const note=(tab:Tab,value:Note|null)=>change({notes:{...view.notes,[tab]:value}})
async function load(){
 change({failed:''})
 try{
   const state=await rpc<Host>('files.state')
   change({host:state,job:view.own?view.job:state.busy?{kind:state.busy}:null,list:view.list+1})
   if(!state.formats.includes(view.options.format))change({options:{...view.options,format:state.formats[0]}})
 }catch(e){change({failed:(e as Error).message})}
}
window.addEventListener('files',e=>{
 const step=(e as CustomEvent<Job>).detail
 if(step.kind!=='idle')change({job:step})
 else if(!view.own){change({job:null});void load()} // started before the page was reloaded
})
/** One task at a time. Windows sends its progress. */
async function run(kind:string,work:()=>Promise<void>){
 change({own:true,job:{kind}})
 try{await work()}catch(e){report(e)}finally{change({own:false,job:null})}
}
const count=(n:number,one:string,many=one+'s')=>n.toLocaleString('en-US')+' '+(n===1?one:many)
const nameOf=(path:string)=>path.slice(path.lastIndexOf('\\')+1)
const folderOf=(path:string)=>path.slice(0,Math.max(3,path.lastIndexOf('\\')))

const jobs:Record<string,string>={rename:'Renaming',undo:'Putting the old names back',same:'Looking for duplicates',recycle:'Checking and moving to the Recycle Bin',convert:'Converting pictures',check:'Reading the file'}
function JobPanel({job}:{job:Job}){
 const [stopping,stop]=useState(false)
 const {stage,done=0,total=0}=job,part=total>0?Math.min(1,done/total):null
 const detail=stage==='look'?count(done,'file')+' found so far':stage==='compare'?'Comparing '+count(total,'file')+' of the same size':
   stage==='check'?(job.kind==='same'?'Making sure the content is the same. ':'')+capacity(done)+' of '+capacity(total):total?done.toLocaleString('en-US')+' of '+total.toLocaleString('en-US'):'Getting ready'
 return <section className="panel fileJob" aria-label="Current task"><div className="grow"><div className="row"><h3 className="grow">{jobs[job.kind]??'Working'}</h3><span className="amount">{part===null?'':Math.floor(part*100)+'%'}</span></div>
   <div className={'usage'+(part===null?' unsure':'')} role="progressbar" aria-label={jobs[job.kind]??'Working'} aria-valuemin={0} aria-valuemax={100} aria-valuenow={part===null?undefined:Math.floor(part*100)}><div style={{width:part===null?'30%':part*100+'%',background:'var(--accent)'}}/></div>
   <p>{detail}</p></div>
   <Button disabled={stopping} onClick={()=>{stop(true);void act('files.cancel')}}>{stopping?'Stopping':'Stop'}</Button></section>
}
function NotePanel({tab,children}:{tab:Tab;children?:ReactNode}){
 const value=useView().notes[tab]
 if(!value)return null
 return <section className={'panel fileNote'+(value.good?'':' bad')} role="status">{value.good?<CircleCheck size={22}/>:<CircleAlert size={22}/>}
  <div className="grow"><h3>{value.title}</h3>{value.lines.map((l,i)=><p key={i}>{l}</p>)}</div>{children}<IconButton icon={X} label="Close this message" onClick={()=>note(tab,null)}/></section>
}

type Rules=typeof plain
function renamed(r:Renamed,undo=false):Note{
 const lines:string[]=[]
 if(r.stopped)lines.push(r.file?`Stopped at ${r.file}. ${r.stopped}`:r.stopped,undo?'Try undo again for the rest.':r.done?'The other files keep their old names. You can undo the ones that changed.':r.left.length?'No file has its new name.':'No names were changed.')
 if(!undo&&r.left.length)lines.push('Left with a temporary name: '+r.left.join(', ')+'. Use Undo to bring the old names back.')
 if(undo&&r.left.length)lines.push('Not changed back, because the old name is used again or the file is busy: '+r.left.join(', ')+(r.total-r.done>r.left.length?' and more':'')+'.')
 return {good:!r.stopped&&!r.left.length,title:r.done===r.total?(undo?'Old names are back for ':'Renamed ')+count(r.total,'file'):`${undo?'Changed back':'Renamed'} ${r.done} of ${count(r.total,'file')}`,lines}
}
function UndoBar(){
 const {host:h,job}=useView(),{state:{settings:{use24Hour}}}=useHub()
 if(!h?.undo)return null
 const {count:n,at,from,to}=h.undo
 return <div className="callout undoBar"><Undo2 size={18}/><span className="grow">Last batch: {count(n,'file')} renamed · {when(at,use24Hour)}</span>
  <Button small disabled={!!job} onClick={()=>confirmAction('Undo the last batch?',`${count(n,'file')} ${n===1?'gets its old name':'get their old names'} back. For example, ${from} becomes ${to} again.`,'Undo',async()=>{
    void run('undo',async()=>{
      const done=await rpc<{report:Renamed;undo:Undo|null}>('files.rename.undo')
      host({undo:done.undo});note('rename',renamed(done.report,true));change({list:view.list+1})
    })})}>Undo</Button></div>
}
function Field({label,children}:{label:string;children:ReactNode}){return <label className="field">{label}{children}</label>}
function RenameTab(){
 const {host:h,job,rules,list}=useView()
 const [plan,setPlan]=useState<{plan:string;rows:Row[]}|null>(null),[fresh,setFresh]=useState(false),[error,setError]=useState('')
 const [all,setAll]=useState(false),[only,setOnly]=useState(false)
 const asked=useRef(0),busy=!!job,has=!!h!.renames
 const set=(values:Partial<Rules>)=>change({rules:{...view.rules,...values}})
 useEffect(()=>{
   const turn=++asked.current
   setFresh(false)
   if(!has||busy)return
   const wait=setTimeout(()=>{
     rpc<{plan:string;rows:Row[]}>('files.rename.plan',{rules}).then(p=>{if(turn===asked.current){setPlan(p);setFresh(true);setError('')}}).catch(e=>{if(turn===asked.current)setError(e.message)})
   },160)
   return ()=>clearTimeout(wait)
 },[rules,list,has,busy])
 async function pick(add:boolean){if(await rpc('files.rename.pick',{add})){if(!add)setPlan(null);note('rename',null);await load()}}
 async function remove(ids:string[]){await rpc('files.rename.remove',{ids});if(ids.length===h!.renames){setPlan(null);change({rules:plain})}await load()}
 if(!has)return <><NotePanel tab="rename"/><UndoBar/><section className="panel"><Empty icon={PencilLine} title="Rename many files at once" sub="Choose files, set a few rules and see every new name before anything changes. You can undo the last batch."><AsyncButton tone="primary" disabled={busy} run={()=>pick(false)}>Choose files</AsyncButton></Empty></section></>
 const rows=plan?.rows??[],bad=rows.filter(r=>r.problem),changed=rows.filter(r=>!r.problem&&r.from!==r.to).length
 const shown=only&&bad.length?bad:rows,places=new Set(rows.map(r=>r.folder)).size>1
 function start(){
   void run('rename',async()=>{
     const done=await rpc<{report:Renamed;undo:Undo|null}>('files.rename.run',{plan:plan!.plan})
     host({undo:done.undo});note('rename',renamed(done.report))
     // The same rules again would add everything twice.
     change({list:view.list+1,...(done.report.done?{rules:{...plain,order:view.rules.order}}:{})})
   })
 }
 return <>
  <NotePanel tab="rename"/><UndoBar/>
  <div className="renameLayout">
   <section className="panel renameRules" aria-label="Rename rules">
    <PanelTitle title="Rules" icon={PencilLine}><Button small tone="quiet" disabled={rules===plain} onClick={()=>change({rules:plain})}>Reset</Button></PanelTitle>
    <div className="fields"><Field label="Find"><input maxLength={120} value={rules.find} onChange={e=>set({find:e.target.value})}/></Field><Field label="Replace with"><input maxLength={120} placeholder="Nothing" value={rules.replace} onChange={e=>set({replace:e.target.value})}/></Field></div>
    {rules.find!==''&&<Toggle label="Match capital letters" value={rules.matchCase} onChange={matchCase=>set({matchCase})}/>}
    <div className="fields"><Field label="Add before"><input maxLength={120} value={rules.before} onChange={e=>set({before:e.target.value})}/></Field><Field label="Add after"><input maxLength={120} value={rules.after} onChange={e=>set({after:e.target.value})}/></Field>
     <Field label="Numbers"><select value={rules.number} onChange={e=>set({number:e.target.value})}><option value="none">No numbers</option><option value="end">At the end</option><option value="start">At the start</option><option value="only">Instead of the name</option></select></Field>
     <Field label="Capital letters"><select value={rules.case} onChange={e=>set({case:e.target.value})}><option value="keep">Keep as is</option><option value="lower">all small</option><option value="upper">ALL CAPITALS</option><option value="title">Every Word</option><option value="first">First letter only</option></select></Field></div>
    {rules.number!=='none'&&<div className="fields three"><Field label="Start with"><input type="number" min={0} max={999999} value={rules.start} onChange={e=>set({start:Math.min(999999,Math.max(0,Math.trunc(+e.target.value)||0))})}/></Field>
     <Field label="Digits"><select value={rules.digits} onChange={e=>set({digits:+e.target.value})}>{[1,2,3,4,5,6].map(n=><option key={n} value={n}>{'1'.padStart(n,'0')}</option>)}</select></Field>
     <Field label="Count by"><select value={rules.order} onChange={e=>set({order:e.target.value})}><option value="name">Name</option><option value="oldest">Oldest first</option><option value="newest">Newest first</option></select></Field></div>}
    <div className="fields"><Field label="Date"><select value={rules.date} onChange={e=>set({date:e.target.value})}><option value="none">No date</option><option value="taken">Date taken (photos)</option><option value="modified">Date last changed</option></select></Field>
     {rules.date!=='none'&&<Field label="Place of the date"><select value={rules.datePlace} onChange={e=>set({datePlace:e.target.value})}><option value="start">At the start</option><option value="end">At the end</option></select></Field>}</div>
    {rules.date!=='none'&&<Toggle label="Include the time" value={rules.time} onChange={time=>set({time})}/>}
    <Toggle label="Remove extra spaces" value={rules.trim} onChange={trim=>set({trim})}/>
    <p className="hint">The ending of a file, such as .jpg, never changes.</p>
   </section>
   <section className="panel renamePreview" aria-label="New names" aria-busy={!fresh&&!error}>
    <PanelTitle title="New names" icon={FileText}><IconButton icon={Plus} label="Add more files" disabled={busy} onClick={()=>pick(true).catch(report)}/><IconButton icon={ListX} label="Empty the list" disabled={busy||!plan} onClick={()=>remove(rows.map(r=>r.id)).catch(report)}/>
     <Button tone="primary" small disabled={busy||!fresh||!!bad.length||!changed} onClick={start}>{changed&&!bad.length?'Rename '+count(changed,'file'):'Rename'}</Button></PanelTitle>
    {error?<Failed error={error} retry={()=>change({list:view.list+1})}/>:!plan?<Loading label="Working out the names"/>:<>
     {bad.length>0&&<div className="renameProblems" role="status"><CircleAlert size={17}/><span className="grow">{bad.length===1?'1 name needs':bad.length+' names need'} a change first</span>
       <Button small aria-pressed={only} onClick={()=>setOnly(!only)}>{only?'Show all':'Show only these'}</Button><Button small disabled={busy} onClick={()=>remove(bad.map(r=>r.id)).catch(report)}>Take off the list</Button></div>}
     <ul className="renameList">{(all?shown:shown.slice(0,150)).map(r=><li key={r.id} className={r.problem?'bad':r.from!==r.to?'changed':''}>
       <div className="names"><span className="ellipsis" title={r.from}>{r.from}</span><ArrowRight size={14} aria-label="becomes"/><span className="ellipsis new" title={r.to}>{r.from===r.to&&!r.problem?'Stays the same':r.to}</span></div>
       <IconButton icon={X} size={14} label={'Take '+r.from+' off the list'} disabled={busy} onClick={()=>remove([r.id]).catch(report)}/>
       {r.problem&&<p className="why">{r.problem}</p>}{places&&<p className="ellipsis where" title={r.folder}>{r.folder}</p>}</li>)}</ul>
     {!all&&shown.length>150&&<div className="more"><Button onClick={()=>setAll(true)}>Show all {shown.length}</Button></div>}
     <p className="hint">{count(rows.length,'file')} in the list. Only the names change, never the content.</p></>}
   </section>
  </div></>
}

function SameTab(){
 const {host:h,job,minimum,marked}=useView(),{state:{settings:{use24Hour}}}=useHub()
 const [shown,setShown]=useState(40)
 const {folder,scan}=h!,busy=!!job,groups=scan?.groups??[]
 async function pick(){if(await rpc('files.same.pick')){change({marked:[]});note('same',null);await load()}}
 const find=()=>void run('same',async()=>{
   change({marked:[]});host({scan:null});note('same',null)
   const found=await rpc<Scan|null>('files.same.find',{minimum})
   setShown(40);host({scan:found})
 })
 if(!folder)return <><NotePanel tab="same"/><section className="panel"><Empty icon={CopyCheck} title="Find files you have twice" sub="Deskori compares the full content, not only the names. You decide which copy stays."><AsyncButton tone="primary" disabled={busy} run={pick}>Choose a folder</AsyncButton></Empty></section></>
 const files=groups.flatMap(g=>g.files),chosen=files.filter(f=>marked.includes(f.id)),freed=chosen.reduce((s,f)=>s+f.size,0)
 const waste=groups.reduce((s,g)=>s+g.size*(g.files.length-1),0)
 const suggest=(newest:boolean)=>change({marked:groups.flatMap(g=>{const sorted=[...g.files].sort((a,b)=>Date.parse(a.modified)-Date.parse(b.modified));if(newest)sorted.reverse();return sorted.slice(1).map(f=>f.id)})})
 function toggle(group:SameGroup,id:string){
   const next=marked.includes(id)?marked.filter(x=>x!==id):[...marked,id]
   if(group.files.every(f=>next.includes(f.id)))return toast('One copy always stays','Clear the mark on another copy first.')
   change({marked:next})
 }
 const recycle=()=>confirmAction('Move '+count(chosen.length,'copy','copies')+' to the Recycle Bin?',`${capacity(freed)}, for example ${nameOf(chosen[0].path)}. Every file is checked again right before it moves, and one copy of each stays. In a synced folder the files are also removed from your other devices.`,'Move to Recycle Bin',async()=>{
   void run('recycle',async()=>{
     const done=await rpc<Recycled>('files.same.recycle',{ids:chosen.map(f=>f.id)})
     host({scan:{...view.host!.scan!,groups:done.groups}});change({marked:[]})
     note('same',{good:!done.problems.length&&!done.stopped,title:done.moved?`Moved ${count(done.moved,'copy','copies')} (${capacity(done.bytes)}) to the Recycle Bin`:'Nothing was moved',lines:[...done.stopped?['You stopped it. The rest was left alone.']:[],...done.problems.slice(0,5),...done.problems.length>5?['And more.']:[]]})
   })},true)
 return <>
  <NotePanel tab="same"/>
  <section className="panel"><PanelTitle title="Where to look" icon={Search}/>
   <div className="sameSearch"><div className="grow"><h3 className="ellipsis" title={folder}>{folder}</h3><p>Includes its subfolders. Hidden files, app folders, links and online-only files are left out.</p></div>
    <div className="wrap"><select aria-label="Size of files" value={minimum} disabled={busy} onChange={e=>change({minimum:+e.target.value})}><option value={0}>All sizes</option><option value={1048576}>Over 1 MB</option><option value={10485760}>Over 10 MB</option><option value={104857600}>Over 100 MB</option></select>
    <AsyncButton disabled={busy} run={pick}>Change folder</AsyncButton><Button tone="primary" disabled={busy} onClick={find}>{scan?'Search again':'Find duplicates'}</Button></div></div></section>
  {scan&&(!groups.length?<section className="panel"><Empty compact icon={Sparkles} title="No duplicates" sub={'Checked '+count(scan.files,'file')+'.'+(scan.unread?' '+count(scan.unread,'file')+' could not be read.':'')}/></section>:<>
   <section className="panel sameSummary"><div className="grow"><h2>{capacity(waste)} in extra copies</h2><p>{count(groups.length,'group')} among {count(scan.files,'file')}{scan.unread?'. '+count(scan.unread,'file')+' could not be read':''}{scan.more?'. Only the largest groups are listed':''}.</p></div>
    <div className="wrap"><Button disabled={busy} onClick={()=>suggest(false)}>Keep the oldest</Button><Button disabled={busy} onClick={()=>suggest(true)}>Keep the newest</Button>{chosen.length>0&&<Button tone="quiet" disabled={busy} onClick={()=>change({marked:[]})}>Clear</Button>}
    <Button tone="primary" icon={Trash2} disabled={busy||!chosen.length} onClick={recycle}>{chosen.length?'Remove '+chosen.length+' ('+capacity(freed)+')':'Choose copies to remove'}</Button></div></section>
   {groups.slice(0,shown).map(g=><section className="panel sameGroup" key={g.id} aria-label={'Copies of '+nameOf(g.files[0].path)}>
     <PanelTitle title={nameOf(g.files[0].path)} icon={Files}><span className="amount">{g.files.length} copies · {capacity(g.size)} each</span></PanelTitle>
     {g.files.map(f=>{const out=marked.includes(f.id);return <div className={'listRow'+(out?' leaving':'')} key={f.id}><CheckCircle done={out} label={'Remove '+f.path} onClick={()=>{if(!busy)toggle(g,f.id)}}/>
       <div className="grow"><h3 className="ellipsis" title={f.path}>{nameOf(f.path)}</h3><p className="ellipsis" title={folderOf(f.path)}>{folderOf(f.path)}</p></div><span className="amount changedAt">{when(f.modified,use24Hour)}</span><span className={'fate'+(out?' out':'')}>{out?'Remove':'Keep'}</span>
       <IconButton icon={FolderOpen} label={'Show '+f.path+' in its folder'} onClick={()=>act('files.same.reveal',{id:f.id})}/></div>})}
   </section>)}
   {groups.length>shown&&<div className="more"><Button onClick={()=>setShown(shown+40)}>Show more groups</Button></div>}
  </>)}</>
}

function FileRow({file,children,icon=FileText}:{file:Picked;children?:ReactNode;icon?:typeof FileText}){
 return <div className="listRow"><BadgeIcon icon={icon}/><div className="grow"><h3 className="ellipsis" title={file.name}>{file.name}</h3><p className="ellipsis" title={file.folder}>{file.folder}</p></div><span className="amount">{file.size<0?'Not found':capacity(file.size)}</span>{children}</div>
}
const formatNames:Record<string,string>={jpeg:'JPEG',png:'PNG',webp:'WebP'}
function PicturesTab(){
 const {host:h,job,options:o}=useView()
 const [all,setAll]=useState(false)
 const {pictures,formats,converted}=h!,busy=!!job
 const set=(values:Partial<typeof size>)=>change({options:{...view.options,...values}})
 async function pick(add:boolean){if(await rpc('files.pictures.pick',{add})){note('pictures',null);await load()}}
 async function remove(ids:string[]){await rpc('files.pictures.remove',{ids});await load()}
 const limit=Number(o.limit),wrong=o.side!=='none'&&!(Number.isInteger(limit)&&limit>=16&&limit<=20000)
 const convert=()=>void run('convert',async()=>{
   const r=await rpc<Converted>('files.pictures.run',{...o,limit:o.side==='none'?0:limit})
   const saved=r.before-r.after
   if(r.saved)host({converted:true})
   note('pictures',{good:!r.failed&&!r.stopped&&r.saved>0,title:r.saved?'Saved '+count(r.saved,'copy','copies')+(saved>0?', '+capacity(saved)+' smaller':saved<0?', '+capacity(-saved)+' larger':''):'No pictures were converted',
     lines:[...r.saved?[`${capacity(r.before)} before, ${capacity(r.after)} now. The copies are in the Converted folder next to ${r.folders>1?'each original':'the originals'}.`]:[],...r.stopped?['You stopped it before the end.']:[],...r.animated?['Only the first image was used from '+count(r.animated,'file')+' with several images.']:[],...r.problems.slice(0,5),...r.failed>5?['And '+(r.failed-5)+' more.']:[]]})
 })
 const message=<NotePanel tab="pictures">{converted&&<Button small icon={FolderOpen} onClick={()=>act('files.pictures.open')}>Open folder</Button>}</NotePanel>
 if(!pictures.length)return <>{message}<section className="panel"><Empty icon={Images} title="Convert or shrink pictures" sub="Save smaller copies or another format. Your originals are never changed."><AsyncButton tone="primary" disabled={busy} run={()=>pick(false)}>Choose pictures</AsyncButton></Empty></section></>
 return <>{message}
  <div className="renameLayout">
   <section className="panel renameRules" aria-label="Options"><PanelTitle title="Save as" icon={Image}/>
    <Segments label="Format" value={o.format} set={format=>set({format})} items={formats.map(f=>[f,formatNames[f]] as const)}/>
    {o.format==='png'?<p>PNG keeps every detail and see-through areas. Photos get large.</p>:<Field label="Quality"><select value={o.quality} onChange={e=>set({quality:+e.target.value})}><option value={95}>Best, larger files</option><option value={85}>Good</option><option value={65}>Small files</option></select></Field>}
    <div className="fields"><Field label="Size"><select value={o.side} onChange={e=>set({side:e.target.value})}><option value="none">Keep the size</option><option value="longest">Limit the longest side</option><option value="width">Limit the width</option><option value="height">Limit the height</option></select></Field>
     {o.side!=='none'&&<Field label="At most, in pixels"><input inputMode="numeric" maxLength={5} value={o.limit} aria-invalid={wrong} onChange={e=>set({limit:e.target.value.replace(/\D/g,'')})}/></Field>}</div>
    {wrong&&<p className="errorText" role="alert">Enter a number from 16 to 20000.</p>}
    <Toggle label="Remove location and camera details" sub={o.clean||o.format!=='png'?'The date taken stays, so photos still sort well.':'PNG cannot keep all of these details.'} value={o.clean} onChange={clean=>set({clean})}/>
    <p className="hint">Smaller pictures are never enlarged. Turned photos are saved the right way up.</p>
   </section>
   <section className="panel" aria-label="Chosen pictures"><PanelTitle title={count(pictures.length,'picture')} icon={Images}><IconButton icon={Plus} label="Add more pictures" disabled={busy} onClick={()=>pick(true).catch(report)}/><IconButton icon={ListX} label="Empty the list" disabled={busy} onClick={()=>remove(pictures.map(f=>f.id)).catch(report)}/><Button tone="primary" small disabled={busy||wrong} onClick={convert}>Convert</Button></PanelTitle>
    {(all?pictures:pictures.slice(0,60)).map(f=><FileRow key={f.id} file={f} icon={Image}><IconButton icon={X} size={14} label={'Take '+f.name+' off the list'} disabled={busy} onClick={()=>remove([f.id]).catch(report)}/></FileRow>)}
    {!all&&pictures.length>60&&<div className="more"><Button onClick={()=>setAll(true)}>Show all {pictures.length}</Button></div>}
   </section>
  </div></>
}

function CheckTab(){
 const {host:h,job,sums,pasted}=useView()
 const file=h!.check,busy=!!job
 const read=()=>run('check',async()=>change({sums:await rpc<Sums|null>('files.check.run')}))
 async function pick(){if(await rpc('files.check.pick')){change({sums:null,pasted:''});await load();void read()}}
 if(!file)return <section className="panel"><Empty icon={FileCheck2} title="Is this file the real one?" sub="Some websites show a checksum next to a download. If it matches, your file is complete and unchanged."><AsyncButton tone="primary" disabled={busy} run={pick}>Choose a file</AsyncButton></Empty></section>
 const answer=sums?compareSums(pasted,sums):null
 return <>
  <section className="panel"><PanelTitle title="File" icon={FileCheck2}><AsyncButton small disabled={busy} run={pick}>Choose another</AsyncButton></PanelTitle><FileRow file={file}/>
   {!sums&&!busy&&<div className="wrap checkStart"><Button tone="primary" onClick={()=>void read()}>Read the checksums</Button></div>}</section>
  {sums&&<>
   <section className="panel"><PanelTitle title="Compare" icon={CopyCheck}/><Field label="Paste the checksum from the website"><input spellCheck={false} autoComplete="off" maxLength={600} className="mono" value={pasted} onChange={e=>change({pasted:e.target.value})}/></Field>
    <div aria-live="polite">{answer?.kind==='match'?<div className="verdict good"><CircleCheck size={34}/><div><strong>Match</strong><p>The {answer.name} checksum is the same. Your file is complete and unchanged.</p></div></div>:
     answer?.kind==='different'?<div className="verdict wrong"><CircleX size={34}/><div><strong>No match</strong><p>The {answer.name} checksum is different. Do not open this file. Download it again from the official site.</p></div></div>:
     answer?.kind==='unknown'?<div className="verdict"><CircleAlert size={34}/><div><strong>Not a full checksum</strong><p>Paste a SHA-256, SHA-1 or MD5 value, 64, 40 or 32 letters and digits long.</p></div></div>:null}</div></section>
   <section className="panel"><PanelTitle title="Checksums" icon={CheckCheck}/>{sumNames.map(([key,name])=><div className="listRow" key={key}><div className="grow"><h3>{name}</h3><p className="mono">{sums[key]}</p></div><IconButton icon={Copy} label={'Copy '+name} onClick={()=>copy(sums[key])}/></div>)}</section>
  </>}</>
}

export function FilesPage(){
 const {tab,host:h,failed,job}=useView()
 useEffect(()=>{void load()},[])
 return <>
  <PageTitle title="File tools" sub="Rename, find and convert files. You always see what happens first."/>
  <div className="toolbar"><Segments<Tab> label="File tool" value={tab} set={tab=>change({tab})} items={[['rename','Rename many'],['same','Find duplicates'],['pictures','Convert pictures'],['check','Check a file']]}/></div>
  <div className="stack">{job&&<JobPanel key={job.kind} job={job}/>}
   {failed&&!h?<section className="panel"><Failed error={failed} retry={load}/></section>:!h?<section className="panel"><Loading/></section>:tab==='rename'?<RenameTab/>:tab==='same'?<SameTab/>:tab==='pictures'?<PicturesTab/>:<CheckTab/>}</div>
 </>
}
