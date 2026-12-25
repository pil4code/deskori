import {useEffect,useState,useSyncExternalStore,type ReactNode} from 'react'
import {AppWindow,Archive,ArrowDown,ArrowRight,ArrowUp,CalendarDays,Check,ChevronDown,CircleAlert,CircleCheck,ClipboardCopy,Copy,Download,FileText,Film,Folder,FolderInput,FolderOpen,Image,Inbox,ListOrdered,Minus,Monitor,Music,Pencil,Plus,Shapes,Sparkles,Trash2,Undo2,X,type LucideIcon} from 'lucide-react'
import {act,confirmAction,pop,report,rpc,snapshot,toast,useHub} from './bridge'
import {capacity,when} from './format'
import {AsyncButton,BadgeIcon,Button,Empty,Failed,Form,IconButton,Loading,Modal,PageTitle,PanelTitle,Segments,Setting,Switch,Toggle} from './shared'
import type {TidyRule} from './types'
import './tidy.css'

type Tab='sort'|'shelf'
type Place='downloads'|'desktop'|'folder'
type By='kind'|'month'|'rules'
type Undo={count:number;at:string;folder:string}
type ShelfFile={id:string;name:string;folder:string;size:number}
type Host={busy:string|null;undo:Undo|null;shelf:ShelfFile[];folder:string|null}
type Row={id:number;name:string;to:number;as:string|null;size:number;modified:string;problem:string|null}
type Left={folders:number;hidden:number;unfinished:number;busy:number;shortcuts:number;online:number;links:number;more:number}
type Plan={plan:string;folder:string;desktop:boolean;app:boolean;left:Left;stay:number;folders:{name:string;inside:boolean}[];rows:Row[]}
type Report={done:number;total:number;bytes:number;problems:{file:string;why:string}[];failed:number;stopped:boolean;gone:number}
type Job={kind:string;stage?:string;done?:number;total?:number}
type Note={good:boolean;title:string;lines:string[];open?:'tidy.open'|'tidy.shelf.open';undo?:boolean}

// Kept outside the page, so work goes on and results stay while another page is open.
let view={tab:'sort' as Tab,host:null as Host|null,failed:'',job:null as Job|null,own:false,place:null as Place|null,by:'kind' as By,shortcuts:false,
 plan:null as Plan|null,made:'',problem:'',list:0,off:new Set<number>(),open:null as number|null,notes:{} as Partial<Record<Tab,Note|null>>}
type View=typeof view
const listeners=new Set<()=>void>()
function change(values:Partial<View>){view={...view,...values};listeners.forEach(f=>f())}
const useView=()=>useSyncExternalStore(f=>{listeners.add(f);return ()=>{listeners.delete(f)}},()=>view)
const note=(tab:Tab,value:Note|null)=>change({notes:{...view.notes,[tab]:value}})
const jobs:Record<string,string>={tidy:'Tidying up',tidyUndo:'Putting everything back',shelf:'Working on the shelf'}
async function load(){
 change({failed:''})
 try{const host=await rpc<Host>('tidy.state');change({host,job:view.own?view.job:host.busy?{kind:host.busy}:null})}
 catch(e){change({failed:(e as Error).message})}
}
window.addEventListener('files',e=>{
 const step=(e as CustomEvent<Job>).detail
 if(step.kind!=='idle')change({job:step})
 else if(!view.own){change({job:null});if(snapshot().page==='tidy')void load()}
})
/** One task at a time. Windows sends its progress. */
async function run(kind:string,work:()=>Promise<void>){
 change({own:true,job:{kind}})
 try{await work()}catch(e){report(e)}finally{change({own:false,job:null,list:view.list+1});void load()}
}
const count=(n:number,one:string,many=one+'s')=>n.toLocaleString('en-US')+' '+(n===1?one:many)
const nameOf=(path:string)=>path.slice(path.lastIndexOf('\\')+1)||path
const places:[Place,string,LucideIcon][]=[['downloads','Downloads',Download],['desktop','Desktop',Monitor],['folder','Another folder',FolderOpen]]
const looks:Record<string,[LucideIcon,string]>={Pictures:[Image,'blue'],Videos:[Film,'pink'],Music:[Music,'peach'],Documents:[FileText,'iris'],Archives:[Archive,'aqua'],'Apps and installers':[AppWindow,'blue'],Other:[Shapes,'gray']}
const order=Object.keys(looks)

function JobPanel({job}:{job:Job}){
 const [stopping,stop]=useState(false)
 const {stage,done=0,total=0}=job,part=total>0?Math.min(1,done/total):null,name=jobs[job.kind]??'Another file task is running'
 return <section className="panel fileJob" aria-label="Current task"><div className="grow"><div className="row"><h3 className="grow">{name}</h3><span className="amount">{part===null?'':Math.floor(part*100)+'%'}</span></div>
   <div className={'usage'+(part===null?' unsure':'')} role="progressbar" aria-label={name} aria-valuemin={0} aria-valuemax={100} aria-valuenow={part===null?undefined:Math.floor(part*100)}><div style={{width:part===null?'30%':part*100+'%',background:'var(--accent)'}}/></div>
   <p>{!total?'Getting ready':stage==='bytes'?capacity(done)+' of '+capacity(total):done.toLocaleString('en-US')+' of '+count(total,'file')}</p></div>
   <Button disabled={stopping} onClick={()=>{stop(true);void act('tidy.cancel')}}>{stopping?'Stopping':'Stop'}</Button></section>
}
function outcome(r:Report,title:string,extra:string[]=[]):Note{
 return {good:!r.failed&&!r.stopped&&!r.gone,title,lines:[...extra,...r.stopped?['You stopped it before the end.']:[],...r.problems.slice(0,5).map(p=>p.file+': '+p.why),...r.failed>5?['And '+count(r.failed-5,'more file')+'.']:[],
   ...r.gone?[count(r.gone,'file')+' '+(r.gone===1?'is':'are')+' no longer where the tidy put '+(r.gone===1?'it':'them')+', so '+(r.gone===1?'it was':'they were')+' left alone.']:[]]}
}
function askUndo(){
 const undo=view.host?.undo
 if(!undo)return
 confirmAction('Undo the last tidy?',`${count(undo.count,'file')} ${undo.count===1?'goes':'go'} back to ${nameOf(undo.folder)}. A newer file there is never replaced.`,'Undo',async()=>{
   void run('tidyUndo',async()=>{
     const {report:r}=await rpc<{report:Report}>('tidy.undo')
     note('sort',outcome(r,r.done===r.total&&r.done?'Everything is back, '+count(r.done,'file'):`Put back ${r.done.toLocaleString('en-US')} of ${count(r.total,'file')}`,r.failed||r.stopped?['Try undo again for the rest.']:[]))
   })})
}
function NotePanel({tab}:{tab:Tab}){
 const {notes,host:h,job}=useView(),value=notes[tab]
 if(!value)return null
 return <section className={'panel fileNote'+(value.good?'':' bad')} role="status">{value.good?<CircleCheck size={22}/>:<CircleAlert size={22}/>}
  <div className="grow"><h3>{value.title}</h3>{value.lines.map((l,i)=><p key={i}>{l}</p>)}</div>
  {value.undo&&h?.undo&&<Button small icon={Undo2} disabled={!!job} onClick={askUndo}>Undo</Button>}{value.open&&<Button small icon={FolderOpen} onClick={()=>act(value.open!)}>Open folder</Button>}
  <IconButton icon={X} label="Close this message" onClick={()=>note(tab,null)}/></section>
}
function UndoBar(){
 const {host:h,job,notes}=useView(),{state:{settings:{use24Hour}}}=useHub()
 if(!h?.undo||notes.sort?.undo)return null
 return <div className="callout undoBar"><Undo2 size={18}/><span className="grow">Last tidy: {count(h.undo.count,'file')} from <span title={h.undo.folder}>{nameOf(h.undo.folder)}</span> · {when(h.undo.at,use24Hour)}</span><Button small disabled={!!job} onClick={askUndo}>Undo</Button></div>
}

const words:Record<TidyRule['when'],(value:string)=>string>={name:v=>`Name contains “${v}”`,ending:v=>'Ending is '+v,older:v=>`Older than ${v} ${v==='1'?'day':'days'}`,larger:v=>`Larger than ${Number(v).toLocaleString('en-US')} MB`}
const goal=(r:TidyRule)=>r.folder??r.to
export function TidyRuleDialog({item}:{item?:TidyRule}){
 const [kind,setKind]=useState<TidyRule['when']>(item?.when??'name'),[value,setValue]=useState(item?.value??''),[to,setTo]=useState(item?.to??'')
 const [own,setOwn]=useState(!!item?.folder),[folder,setFolder]=useState<{id:string;path:string}|null>(item?.folder?{id:'keep',path:item.folder}:null)
 const number=kind==='older'||kind==='larger'
 async function pick(){const chosen=await rpc<{id:string;path:string}|null>('tidy.rule.folder');if(chosen)setFolder(chosen)}
 return <Modal title={item?'Edit rule':'New rule'}><Form submit="Save rule" remove={item&&{label:'Delete rule',question:'Delete this rule?',run:()=>rpc('tidy.rule.delete',{id:item.id})}}
   onSave={async()=>{if(own&&!folder)throw new Error('Choose a folder first.');await rpc('tidy.rule.save',{id:item?.id??'',when:kind,value,to,folder:own?folder!.id:''})}}>
   <label className="field">Files where<select data-focus value={kind} onChange={e=>{const next=e.target.value as TidyRule['when'];if((next==='older'||next==='larger')!==number)setValue('');setKind(next)}}><option value="name">the name contains</option><option value="ending">the ending is</option><option value="older">the last change is older than</option><option value="larger">the size is larger than</option></select></label>
   <label className="field">{kind==='name'?'Text in the name':kind==='ending'?'Endings':kind==='older'?'Days':'Size in MB'}<input required maxLength={number?7:120} inputMode={number?'numeric':undefined} value={value} placeholder={{name:'invoice',ending:'pdf, docx',older:'30',larger:'500'}[kind]} onChange={e=>setValue(number?e.target.value.replace(/\D/g,''):e.target.value)}/></label>
   <div className="field"><span id="tidyGoal">Move them to</span><Segments label="Move them to" value={own?'own':'inside'} set={v=>setOwn(v==='own')} items={[['inside','A folder inside'],['own','A folder I choose']]}/></div>
   {own?<div className="tidyChosen"><Folder size={18}/><span className="grow">{folder?folder.path:'No folder chosen yet'}</span><AsyncButton small run={pick}>{folder?'Change':'Choose'}</AsyncButton></div>
     :<label className="field">Folder name<input required maxLength={60} value={to} placeholder="Invoices" onChange={e=>setTo(e.target.value)}/><span className="hint">Made inside the folder you tidy, if it is not there yet.</span></label>}
 </Form></Modal>
}
function RulesPanel(){
 const {state:{tidy}}=useHub(),{job}=useView(),busy=!!job
 return <section className="panel" aria-label="Your rules"><PanelTitle title="Your rules" icon={ListOrdered}>{tidy.rules.length>0&&<Button small icon={Plus} disabled={busy} onClick={()=>pop({kind:'tidyRule'})}>Add rule</Button>}</PanelTitle>
  {!tidy.rules.length?<Empty compact icon={ListOrdered} title="Say what goes where" sub="For example, everything with “invoice” in its name goes to Invoices. Files without a rule stay where they are."><Button tone="primary" onClick={()=>pop({kind:'tidyRule'})}>Add a rule</Button></Empty>:<>
  <ol className="tidyRules">{tidy.rules.map((r,i)=>{const name=words[r.when](r.value);return <li key={r.id} className={'listRow'+(r.enabled?'':' paused')}><span className="tidyTurn" aria-hidden="true">{i+1}</span>
    <div className="grow"><h3>{name}</h3><p className="tidyGoal"><ArrowRight size={13} aria-label="goes to"/><span className="ellipsis" title={goal(r)}>{goal(r)}</span></p></div>
    <IconButton icon={ArrowUp} size={16} label={'Move up: '+name} disabled={busy||!i} onClick={()=>act('tidy.rule.shift',{id:r.id,by:-1})}/><IconButton icon={ArrowDown} size={16} label={'Move down: '+name} disabled={busy||i===tidy.rules.length-1} onClick={()=>act('tidy.rule.shift',{id:r.id,by:1})}/>
    <IconButton icon={Pencil} size={16} label={'Edit: '+name} disabled={busy} onClick={()=>pop({kind:'tidyRule',item:r})}/><Switch label={'Use: '+name} value={r.enabled} disabled={busy} onChange={()=>act('tidy.rule.toggle',{id:r.id})}/></li>})}</ol>
  <p className="hint">Rules are read from the top. The first one that fits a file decides.</p></>}</section>
}

function Tick({value,label,onClick,disabled}:{value:boolean|'mixed';label:string;onClick:()=>void;disabled?:boolean}){
 return <button type="button" role="checkbox" className="checkCircle" aria-checked={value} aria-label={label} title={label} disabled={disabled} onClick={onClick}>{value==='mixed'?<Minus size={12} strokeWidth={3}/>:value&&<Check size={13} strokeWidth={3}/>}</button>
}
function leftWords(p:Plan){
 const l=p.left,said:[number,string,string?][]=[[p.stay,view.by==='rules'?'file without a rule':'file that is in place','files '+(view.by==='rules'?'without a rule':'that are in place')],[l.folders,'folder'],[l.shortcuts,'shortcut'],[l.unfinished,'unfinished download'],[l.busy,'file in use','files in use'],[l.online,'online-only file'],[l.hidden,'hidden file'],[l.links,'link to another file','links to other files']]
 return said.filter(([n])=>n).map(([n,one,many])=>count(n,one,many)).join(', ')
}
function Preview({plan,fresh}:{plan:Plan;fresh:boolean}){
 const {off,open,job,by}=useView(),{state:{settings:{use24Hour}}}=useHub()
 const [shown,setShown]=useState(100)
 const busy=!!job||!fresh,good=plan.rows.filter(r=>!r.problem),bad=plan.rows.filter(r=>r.problem),chosen=good.filter(r=>!off.has(r.id))
 const groups=plan.folders.map((f,to)=>({...f,to,rows:good.filter(r=>r.to===to)})).filter(g=>g.rows.length)
   .sort((a,b)=>by==='kind'?order.indexOf(a.name)-order.indexOf(b.name):by==='month'?b.name.localeCompare(a.name):b.rows.length-a.rows.length)
 const into=new Set(chosen.map(r=>r.to)).size,left=leftWords(plan),place=nameOf(plan.folder)
 function set(ids:number[],on:boolean){const next=new Set(view.off);for(const id of ids)if(on)next.delete(id);else next.add(id);change({off:next})}
 const start=()=>void run('tidy',async()=>{
   const ids=[...off]
   const {report:r}=await rpc<{report:Report}>('tidy.run',{plan:plan.plan,off:ids})
   note('sort',{...outcome(r,r.done===r.total?`Tidied ${count(r.done,'file')} in ${place}`:r.done?`Tidied ${r.done.toLocaleString('en-US')} of ${count(r.total,'file')}`:'Nothing was moved'),...r.done?{open:'tidy.open',undo:true}:{}})
 })
 if(!plan.rows.length)return <section className="panel"><Empty icon={Sparkles} title={plan.stay?'Nothing to move':place+' is tidy'} sub={left?'Left where they are: '+left+'.':'There are no loose files here.'}><Button onClick={()=>change({list:view.list+1})}>Look again</Button></Empty></section>
 return <section className="panel tidyPreview" aria-label="Preview" aria-busy={!fresh}>
  <div className="tidySummary"><div className="grow"><h2>{chosen.length?`${count(chosen.length,'file')} into ${count(into,'folder')}`:'No files chosen'}</h2><p><span title={plan.folder}>{place}</span> · {capacity(chosen.reduce((s,r)=>s+r.size,0))}. Nothing moves until you press the button.</p></div>
   <Button tone="primary" icon={Sparkles} disabled={busy||!chosen.length} onClick={start}>{chosen.length?'Tidy '+count(chosen.length,'file'):'Tidy up'}</Button></div>
  {plan.app&&<div className="callout tidyWarn"><CircleAlert size={18}/><span>This looks like the folder of an app. Moving its files can stop the app from working.</span></div>}
  {plan.left.more>0&&<div className="callout tidyWarn"><CircleAlert size={18}/><span>This folder is very full. These are the first {count(plan.rows.length+plan.stay,'file')}, {count(plan.left.more,'more file')} can follow in the next round.</span></div>}
  <ul className="tidyGroups">{groups.map(g=>{
    const on=g.rows.filter(r=>!off.has(r.id)).length,[Icon,ink]=(by==='kind'&&looks[g.name])||[by==='month'?CalendarDays:Folder,'iris'],isOpen=open===g.to,id='tidy-'+g.to
    return <li key={g.to} className={on?'':'out'}><div className="tidyGroup"><Tick value={on===g.rows.length?true:on?'mixed':false} label={'Move files to '+g.name} disabled={busy} onClick={()=>set(g.rows.map(r=>r.id),on!==g.rows.length)}/>
     <button type="button" className="tidyFold grow" aria-expanded={isOpen} aria-controls={isOpen?id:undefined} aria-label={g.name+', '+count(g.rows.length,'file')} onClick={()=>{setShown(100);change({open:isOpen?null:g.to})}}><BadgeIcon icon={Icon} color={ink}/><span className="grow"><strong className="ellipsis" title={g.name}>{g.name}</strong>
      <small className="ellipsis">{g.rows.slice(0,3).map(r=>r.name).join(', ')}{g.rows.length>3?' and more':''}</small></span>
      <span className="amount">{on===g.rows.length?count(on,'file'):`${on.toLocaleString('en-US')} of ${count(g.rows.length,'file')}`}</span><span className="amount tidySize">{capacity(g.rows.filter(r=>!off.has(r.id)).reduce((s,r)=>s+r.size,0))}</span><ChevronDown size={17} className="muted"/></button></div>
     {isOpen&&<ul className="tidyFiles" id={id} aria-label={'Files for '+g.name}>{g.rows.slice(0,shown).map(r=><li key={r.id} className={off.has(r.id)?'out':''}><Tick value={!off.has(r.id)} label={'Move '+r.name} disabled={busy} onClick={()=>set([r.id],off.has(r.id))}/>
       <div className="grow"><span className="ellipsis" title={r.name}>{r.name}</span>{r.as&&<small className="ellipsis" title={r.as}>That name is taken, so it becomes {r.as}</small>}</div><span className="amount tidyDate">{when(r.modified,use24Hour)}</span><span className="amount tidySize">{capacity(r.size)}</span></li>)}
       {g.rows.length>shown&&<li className="more"><Button small onClick={()=>setShown(shown+300)}>Show more of {count(g.rows.length,'file')}</Button></li>}</ul>}
    </li>})}</ul>
  {bad.length>0&&<div className="tidyBad"><h3>{count(bad.length,'file')} cannot move</h3>{bad.slice(0,20).map(r=><p key={r.id}>{r.name}: {r.problem}</p>)}{bad.length>20&&<p>And {count(bad.length-20,'more file')}.</p>}</div>}
  {left&&<p className="hint">Left where they are: {left}.</p>}
 </section>
}
function SortTab(){
 const {place,by,shortcuts,plan,made,problem,list,job,host:h}=useView(),{state:{tidy}}=useHub()
 const rules=by==='rules'?JSON.stringify(tidy.rules):'',key=[place,by,shortcuts,list,h!.folder,rules].join('|')
 const waiting=by==='rules'&&!tidy.rules.some(r=>r.enabled),busy=!!job
 useEffect(()=>{
   if(!place||busy||waiting||made===key)return
   let live=true
   change({problem:''})
   rpc<Plan>('tidy.plan',{place,by,shortcuts}).then(p=>{if(live)change({plan:p,made:key,off:new Set(),open:null})}).catch(e=>{if(live)change({plan:null,problem:e.message})})
   return ()=>{live=false}
 },[key,busy,waiting,made])
 async function choose(next:Place){
   if(next==='folder'){const folder=await rpc<string|null>('tidy.pick');if(!folder)return;change({host:{...view.host!,folder}})}
   change({place:next,plan:null,problem:'',list:view.list+1,shortcuts:false});note('sort',null)
 }
 return <>
  <NotePanel tab="sort"/><UndoBar/>
  <section className="panel" aria-label="What to tidy"><div className="tidyPlaces" role="group" aria-label="Folder">{places.map(([id,name,Icon])=><button type="button" key={id} aria-pressed={place===id} disabled={busy} onClick={()=>choose(id).catch(report)}><Icon size={21}/><span className="grow"><strong>{name}</strong><small className="ellipsis" title={id==='folder'?h!.folder??undefined:undefined}>{id==='folder'?h!.folder?nameOf(h!.folder):'Choose any folder':id==='downloads'?'Where browsers save files':'Files on your desktop'}</small></span></button>)}</div>
   <div className="tidyHow"><span className="muted">Sort into folders by</span><Segments<By> label="Sort by" value={by} set={by=>change({by,problem:''})} items={[['kind','Kind'],['month','Month'],['rules','My rules']]}/></div>
   {plan?.desktop&&place&&<Toggle label="Also move shortcuts" sub="App icons on the desktop stay in place when this is off." value={shortcuts} disabled={busy} onChange={shortcuts=>change({shortcuts})}/>}</section>
  {by==='rules'&&<RulesPanel/>}
  {!place?<section className="panel"><Empty icon={Inbox} title="Pick a folder to start" sub="You see where every file would go before anything moves. Folders, hidden files and files in use stay where they are."/></section>
   :waiting?tidy.rules.length>0&&<section className="panel"><Empty compact icon={ListOrdered} title="All rules are off" sub="Turn one on to see a preview."/></section>
   :problem?<section className="panel"><Failed error={problem} retry={()=>change({list:view.list+1,problem:''})}/></section>
   :plan?!(busy&&made!==key)&&<Preview plan={plan} fresh={made===key}/>:!busy&&<section className="panel"><Loading label="Looking at the files"/></section>}
  <section className="panel tidySuggest"><Setting label="Suggest a tidy" sub={'One quiet notification, at most once a week, when Downloads has more than '+tidy.most+' loose files.'} icon={Sparkles}>
   {tidy.suggest&&<select aria-label="Number of loose files" value={tidy.most} onChange={e=>act('tidy.suggest',{on:true,most:+e.target.value})}>{[...new Set([20,50,100,200,tidy.most])].sort((a,b)=>a-b).map(n=><option key={n} value={n}>{n} files</option>)}</select>}
   <Switch label="Suggest a tidy" value={tidy.suggest} onChange={on=>act('tidy.suggest',{on,most:tidy.most})}/></Setting></section>
 </>
}

async function shelve(command:'tidy.shelf.add'|'tidy.shelf.drop',files?:File[]){
 const r=await rpc<{added:number;refused:number}|null>(command,{},files)
 if(!r)return
 if(r.refused)toast(r.added?'Added '+count(r.added,'file'):'Nothing was added','Folders cannot go on the shelf.')
 else if(!r.added)toast('Already on the shelf')
 await load()
}
function ShelfTab(){
 const {host:h,job}=useView(),busy=!!job,files=h!.shelf,missing=files.filter(f=>f.size<0),there=files.length-missing.length
 useEffect(()=>{const again=()=>void load();window.addEventListener('focus',again);return ()=>window.removeEventListener('focus',again)},[])
 const remove=(ids:string[],message?:string)=>act('tidy.shelf.remove',{ids},message).then(load)
 async function copyAll(){const r=await rpc<{length:number;missing:number}>('tidy.shelf.copy');toast('Copied '+count(r.length,'file'),(r.missing?count(r.missing,'file')+' could not be found. ':'')+'Paste them in any folder, mail or chat.')}
 const send=(move:boolean)=>run('shelf',async()=>{
   const r=await rpc<Report|null>('tidy.shelf.send',{move})
   if(!r)return
   const verb=move?'Moved':'Copied'
   note('shelf',{...outcome(r,r.done===r.total?verb+' '+count(r.done,'file'):r.done?`${verb} ${r.done.toLocaleString('en-US')} of ${count(r.total,'file')}`:`Nothing was ${verb.toLowerCase()}`,move&&r.done?['The shelf now points to the new place.']:[]),...r.done?{open:'tidy.shelf.open'}:{}})
 })
 return <><NotePanel tab="shelf"/>
  {!files.length?<section className="panel tidyDrop"><Empty icon={Inbox} title="Drop files here" sub="Collect files from different folders, then copy or move them all at once. The files stay where they are, the shelf only remembers them."><AsyncButton tone="primary" disabled={busy} run={()=>shelve('tidy.shelf.add')}>Add files</AsyncButton></Empty></section>:
  <section className="panel tidyDrop" aria-label="Files on the shelf"><div className="tidySummary"><div className="grow"><h2>{count(files.length,'file')} on the shelf</h2><p>{capacity(files.reduce((s,f)=>s+Math.max(0,f.size),0))}{missing.length?`. ${count(missing.length,'file')} cannot be found`:''}</p></div>
    <div className="wrap"><AsyncButton icon={ClipboardCopy} disabled={busy||!there} run={copyAll}>Copy all</AsyncButton><Button icon={Copy} disabled={busy||!there} onClick={()=>void send(false)}>Copy to folder</Button><Button icon={FolderInput} disabled={busy||!there} onClick={()=>void send(true)}>Move to folder</Button></div></div>
   {files.map(f=>{const lost=f.size<0;return <div className={'listRow'+(lost?' paused':'')} key={f.id}><BadgeIcon icon={lost?CircleAlert:FileText} color={lost?'peach':'iris'}/><div className="grow"><h3 className="ellipsis" title={f.name}>{f.name}</h3><p className="ellipsis" title={f.folder}>{f.folder}</p></div>
     <span className={'amount'+(lost?' warning':'')}>{lost?'Not found':capacity(f.size)}</span>{!lost&&<IconButton icon={FolderOpen} label={'Show '+f.name+' in its folder'} onClick={()=>act('tidy.shelf.reveal',{id:f.id})}/>}<IconButton icon={X} label={'Take '+f.name+' off the shelf'} disabled={busy} onClick={()=>remove([f.id])}/></div>})}
   <div className="tidyFoot"><p className="hint grow">Drop more files anywhere on this page. Taking a file off the shelf does not touch the file.</p><AsyncButton small icon={Plus} disabled={busy} run={()=>shelve('tidy.shelf.add')}>Add files</AsyncButton>
    {missing.length>0&&<Button small disabled={busy} onClick={()=>remove(missing.map(f=>f.id))}>Remove missing</Button>}<Button small icon={Trash2} disabled={busy} onClick={()=>remove(files.map(f=>f.id),'The shelf is empty')}>Empty the shelf</Button></div></section>}
 </>
}

/** Files can be dropped anywhere on the page. */
function useDrop(){
 const [over,setOver]=useState(false)
 useEffect(()=>{
   let leave=0
   const files=(e:DragEvent)=>!!e.dataTransfer?.types.includes('Files')
   const free=()=>!!view.host&&!view.job&&!snapshot().dialog
   function drag(e:DragEvent){
     if(!files(e))return
     e.preventDefault();e.dataTransfer!.dropEffect=free()?'copy':'none'
     clearTimeout(leave);leave=window.setTimeout(()=>setOver(false),250) // no event says that a drag left the window
     setOver(free())
   }
   function drop(e:DragEvent){
     if(!files(e))return
     e.preventDefault();clearTimeout(leave);setOver(false)
     const list=[...e.dataTransfer!.files]
     if(!free()||!list.length)return
     change({tab:'shelf'})
     shelve('tidy.shelf.drop',list).catch(report)
   }
   window.addEventListener('dragenter',drag);window.addEventListener('dragover',drag);window.addEventListener('drop',drop)
   return ()=>{clearTimeout(leave);window.removeEventListener('dragenter',drag);window.removeEventListener('dragover',drag);window.removeEventListener('drop',drop)}
 },[])
 return over
}
function Dropping():ReactNode{return <div className="tidyOver" aria-hidden="true"><Inbox size={30}/><strong>Drop to put them on the shelf</strong></div>}

export function TidyPage(){
 const {tab,host:h,failed,job}=useView(),over=useDrop()
 useEffect(()=>{void load()},[])
 return <>
  <PageTitle title="Tidy up" sub="Sort a messy folder, or collect files on the shelf."/>
  <div className="toolbar"><Segments<Tab> label="Tidy up tool" value={tab} set={tab=>{change({tab});void load()}} items={[['sort','Sort a folder'],['shelf',h?.shelf.length?'Shelf · '+h.shelf.length:'Shelf']]}/></div>
  <div className="stack">{job&&<JobPanel key={job.kind} job={job}/>}
   {failed&&!h?<section className="panel"><Failed error={failed} retry={load}/></section>:!h?<section className="panel"><Loading/></section>:tab==='sort'?<SortTab/>:<ShelfTab/>}</div>
  {over&&<Dropping/>}
 </>
}
