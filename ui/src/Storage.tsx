import './storage.css'
import {useEffect,useLayoutEffect,useMemo,useRef,useState,useSyncExternalStore,type KeyboardEvent} from 'react'
import {Archive,AppWindow,ChevronRight,CircleAlert,Copy,CornerLeftUp,File,FileText,Folder,FolderOpen,FolderSearch,HardDrive,Image,Layers,Music,RefreshCw,Shapes,Trash2,TrendingUp,Video,type LucideIcon} from 'lucide-react'
import {act,confirmAction,copy,go,report,rpc,toast,useHub} from './bridge'
import {Installed} from './Care'
import {capacity,when} from './format'
import {AsyncButton,BadgeIcon,Button,Empty,Failed,IconButton,Loading,PageTitle,PanelTitle,Segments} from './shared'
import {neighbor,squarify,visibleCount,type Box} from './treemap'
import type {Disk} from './types'

type Kind='video'|'pictures'|'music'|'documents'|'apps'|'archives'|'other'
type Part={name:string;folder:boolean;bytes:number;kind:Kind}
type Item=Part&{id:string;files:number;modified:string|null;locked:string|null;inside:Part[]}
type Opened={id:string;name:string;path:string;crumbs:{id:string;name:string}[];bytes:number;files:number;kinds:Record<Kind,number>;items:Item[];rest:number;restFiles:number}
type Change={name:string;before:number;after:number}
type Growth={at:string;before:number;after:number;grew:Change[];shrank:Change[]}
type Shown={path:string;at:string;folders:number;denied:number;links:number;online:number;used:number|null;bin:boolean;growth:Growth|null;view:Opened}
type Progress={files:number;folders:number;bytes:number;at:string}
type Host={drives:Disk[];folder:string|null;busy:string|null;progress:Progress|null;shown:Shown|null}
type Sort='size'|'name'|'files'

const kinds:Record<Kind,[string,string,LucideIcon]>={video:['Video','iris',Video],pictures:['Pictures','peach',Image],music:['Music','pink',Music],documents:['Documents','blue',FileText],
 apps:['Apps and games','aqua',AppWindow],archives:['Archives','gray',Archive],other:['Other','gray',File]}
const order=Object.keys(kinds) as Kind[]
const count=(n:number,one:string,many=one+'s')=>n.toLocaleString('en-US')+' '+(n===1?one:many)
const share=(n:number,all:number)=>{const p=all>0?n/all*100:0;return p>0&&p<1?'<1%':Math.round(p)+'%'}
const placeName=(path:string)=>path.length<=3?'Drive '+path.slice(0,2):path.slice(path.lastIndexOf('\\')+1)

// Kept outside the page, so a scan goes on and its result stays while another page is open.
let view={tab:'map' as 'map'|'apps',look:'map' as 'map'|'list',sort:'size' as Sort,host:null as Host|null,failed:'',problem:'',choosing:false}
type View=typeof view
const listeners=new Set<()=>void>()
function change(values:Partial<View>){view={...view,...values};listeners.forEach(f=>f())}
const useView=()=>useSyncExternalStore(f=>{listeners.add(f);return ()=>{listeners.delete(f)}},()=>view)
const host=(values:Partial<Host>)=>{if(view.host)change({host:{...view.host,...values}})}
async function load(){
 change({failed:''})
 try{
   const next=await rpc<Host>('storage.state'),old=view.host?.shown
   // Coming back to the page keeps the folder that was open.
   change({host:old&&next.shown?.at===old.at?{...next,shown:old}:next})
 }catch(e){change({failed:(e as Error).message})}
}
window.addEventListener('storagemap',e=>{
 const step=(e as CustomEvent<{kind:string;progress?:Progress;error?:string}>).detail
 if(step.kind==='progress'){host({progress:step.progress!});return}
 if(step.kind==='forgotten'){host({shown:null});return}
 change({problem:step.kind==='failed'?step.error||'The scan did not finish.':'',...(step.kind==='done'?{choosing:false}:{})})
 void load()
})
async function scan(drive=''){
 const {host:h}=view
 change({problem:'',host:h&&{...h,busy:drive||h.folder,progress:null}})
 try{await rpc('storage.scan',{drive})}catch(e){change({problem:(e as Error).message});await load()}
}
let turn=0
async function open(id=''){
 const mine=++turn
 try{const shown=await rpc<Shown>('storage.open',{id});if(mine===turn){host({shown});return true}}catch(e){report(e)}
 return false
}

function Scanning({busy,progress,drives}:{busy:string;progress:Progress|null;drives:Disk[]}){
 const [stopping,stop]=useState(false)
 const drive=drives.find(d=>d.root===busy),used=drive?drive.total-drive.free:0
 const part=progress&&used>0?Math.min(.99,progress.bytes/used):null
 return <section className="panel storageScan" aria-label="Current scan"><BadgeIcon icon={FolderSearch}/><div className="grow">
   <div className="row"><h3 className="grow ellipsis">Adding up {placeName(busy)}</h3><span className="amount">{part===null?'':'About '+Math.floor(part*100)+'%'}</span></div>
   <div className={'usage'+(part===null?' unsure':'')} role="progressbar" aria-label={'Adding up '+placeName(busy)} aria-valuemin={0} aria-valuemax={100} aria-valuenow={part===null?undefined:Math.floor(part*100)}><div style={{width:part===null?'30%':part*100+'%',background:'var(--accent)'}}/></div>
   <p className="ellipsis">{progress?`${capacity(progress.bytes)} in ${count(progress.files,'file')} so far${progress.at?' · '+progress.at:''}`:'Getting ready'}</p></div>
   <Button disabled={stopping} onClick={()=>{stop(true);void act('storage.cancel')}}>{stopping?'Stopping':'Stop'}</Button></section>
}

function Places({h,back}:{h:Host;back:boolean}){
 const busy=!!h.busy
 return <section className="panel"><PanelTitle title="Where do you want to look?" icon={FolderSearch}>{back&&<Button small onClick={()=>change({choosing:false})}>Back to the map</Button>}</PanelTitle>
  <div className="storagePlaces">{h.drives.map(d=>{const used=d.total-d.free;return <div className="storagePlace" key={d.root}><BadgeIcon icon={HardDrive} color="blue"/><div className="grow"><h3 className="ellipsis" title={d.name}>{d.name} ({d.root.slice(0,2)})</h3><p>{capacity(d.free)} free of {capacity(d.total,0)}</p>
     <div className="usage" aria-hidden="true"><div style={{width:used/d.total*100+'%',background:'var(--accent)'}}/></div></div><Button tone="primary" small disabled={busy} aria-label={'Scan '+d.name+' ('+d.root.slice(0,2)+')'} onClick={()=>void scan(d.root)}>Scan</Button></div>})}
   <div className="storagePlace"><BadgeIcon icon={Folder}/><div className="grow"><h3 className="ellipsis" title={h.folder??undefined}>{h.folder?placeName(h.folder):'One folder'}</h3><p className="ellipsis" title={h.folder??undefined}>{h.folder??'Faster than a whole drive'}</p></div>
    <div className="row"><AsyncButton small disabled={busy} run={async()=>{const folder=await rpc<string|null>('storage.pick');if(folder){host({folder});await scan()}}}>Choose folder</AsyncButton>{h.folder&&<Button tone="primary" small disabled={busy} aria-label={'Scan '+placeName(h.folder)} onClick={()=>void scan()}>Scan</Button>}</div></div></div>
  <p className="hint storageNote">Scanning only reads names and sizes. Nothing is changed, and files that are only in the cloud are not downloaded.</p>
 </section>
}

/** A tile or row. The last one stands for everything too small to show. */
type Entry={key:string;item:Item|null;name:string;bytes:number;files:number;kind:Kind;folder:boolean}
const entry=(i:Item):Entry=>({key:i.id,item:i,name:i.name,bytes:i.bytes,files:i.files,kind:i.kind,folder:i.folder})
const smaller=(bytes:number,files:number):Entry=>({key:'rest',item:null,name:'Smaller items',bytes,files,kind:'other',folder:false})
const iconOf=(e:Entry)=>!e.item?Layers:e.folder?Folder:kinds[e.kind][2]
const about=(e:Entry,all:number)=>[capacity(e.bytes),share(e.bytes,all),e.item?e.folder?count(e.files,'file'):kinds[e.kind][0]:count(e.files,'file')]

const gap=3,head=25
function inset(b:Box):Box{return {x:b.x+gap/2,y:b.y+gap/2,w:Math.max(0,b.w-gap),h:Math.max(0,b.h-gap)}}
function Inside({item,box}:{item:Item;box:Box}){
 const w=box.w-10,h=box.h-head-10
 if(w<56||h<30||item.inside.length<1)return null
 const sizes=item.inside.map(p=>p.bytes),rest=Math.max(0,item.bytes-sizes.reduce((a,b)=>a+b,0)),n=visibleCount(sizes,rest,w*h,260)
 const boxes=squarify([...sizes.slice(0,n),item.bytes-sizes.slice(0,n).reduce((a,b)=>a+b,0)],{x:0,y:0,w,h})
 return <span className="mapInside" aria-hidden="true">{boxes.map((b,i)=>{
   const p=i<n?item.inside[i]:null,Icon=p?p.folder?Folder:kinds[p.kind][2]:Layers
   if(b.w<3||b.h<3)return null
   return <span key={i} className={'mapPart ink-'+(p?kinds[p.kind][1]:'gray')+(p?.kind==='archives'?' striped':'')+(p?'':' rest')} style={{left:b.x,top:b.y,width:Math.max(0,b.w-2),height:Math.max(0,b.h-2)}}>{b.w>78&&b.h>25&&<><Icon size={12}/><span className="ellipsis">{p?p.name:'Smaller items'}</span></>}</span>})}</span>
}

function Map({shown,chosen,choose,enter,up}:{shown:Opened;chosen:string;choose:(key:string)=>void;enter:(e:Entry)=>void;up:()=>void}){
 const ref=useRef<HTMLDivElement>(null)
 const [size,setSize]=useState({w:0,h:0}),[over,setOver]=useState('')
 useLayoutEffect(()=>{
   const element=ref.current!,read=()=>setSize({w:element.clientWidth,h:element.clientHeight})
   read()
   const watch=new ResizeObserver(read);watch.observe(element)
   return ()=>watch.disconnect()
 },[])
 const {entries,boxes}=useMemo(()=>{
   const sizes=shown.items.map(i=>i.bytes),n=visibleCount(sizes,shown.rest,size.w*size.h,900)
   const entries=shown.items.slice(0,n).map(entry),left=shown.items.slice(n)
   const bytes=shown.rest+left.reduce((s,i)=>s+i.bytes,0),files=shown.restFiles+left.reduce((s,i)=>s+i.files,0)
   // Squarify wants the largest first, so "Smaller items" takes its place in the order.
   if(bytes>0){const at=entries.findIndex(e=>e.bytes<bytes);entries.splice(at<0?entries.length:at,0,smaller(bytes,files))}
   return {entries,boxes:squarify(entries.map(e=>e.bytes),{x:0,y:0,w:size.w,h:size.h}).map(inset)}
 },[shown,size])
 const at=Math.max(0,entries.findIndex(e=>e.key===chosen))
 function keys(e:KeyboardEvent){
   const now=entries[at]
   if(e.key==='Backspace'){e.preventDefault();up()}
   else if(e.key==='Enter'&&now?.folder){e.preventDefault();enter(now)}
   else if(e.key.startsWith('Arrow')||e.key==='Home'||e.key==='End'){
     e.preventDefault()
     const next=e.key==='Home'?0:e.key==='End'?entries.length-1:neighbor(boxes,at,e.key)
     choose(entries[next].key);ref.current?.querySelectorAll<HTMLElement>('.mapTile')[next]?.focus()
   }
 }
 const hint=entries.findIndex(e=>e.key===over),box=boxes[hint]
 return <div className="storageMap" ref={ref} role="group" aria-label={'Map of '+shown.name+'. Use the arrow keys to move, Enter to open a folder and Backspace to go up.'} onKeyDown={keys} onPointerLeave={()=>setOver('')}>
  {size.w>0&&entries.map((e,i)=>{const b=boxes[i],Icon=iconOf(e),facts=about(e,shown.bytes)
   return <button type="button" key={e.key} data-key={e.key} tabIndex={i===at?0:-1} aria-pressed={e.key===chosen} aria-label={[e.name,e.folder?'folder':'',...facts].filter(Boolean).join(', ')}
     className={'mapTile ink-'+(e.item?kinds[e.kind][1]:'gray')+(e.kind==='archives'?' striped':'')+(e.item?'':' rest')+(e.folder?' holder':'')} style={{left:b.x,top:b.y,width:b.w,height:b.h}}
     onPointerEnter={()=>setOver(e.key)} onClick={()=>choose(e.key)} onDoubleClick={()=>{if(e.folder)enter(e)}}>
     {b.w>44&&b.h>24&&<span className="mapName"><Icon size={14}/>{b.w>72&&<><span className="ellipsis">{e.name}</span>{b.w>170&&<span className="mapSize">{facts[0]}</span>}</>}</span>}
     {b.w>72&&b.w<=170&&b.h>46&&<span className="mapSize under">{facts[0]}</span>}
     {e.item&&e.folder&&<Inside item={e.item} box={b}/>}</button>})}
  {box&&<div className="mapHint" aria-hidden="true" style={{left:Math.min(Math.max(0,box.x+box.w/2-120),Math.max(0,size.w-240)),...(box.y>74?{bottom:size.h-box.y+4}:{top:Math.min(box.y+box.h+4,size.h-66)})}}><strong className="ellipsis">{entries[hint].name}</strong><span>{about(entries[hint],shown.bytes).join(' · ')}</span></div>}
 </div>
}

function List({shown,chosen,choose,enter}:{shown:Opened;chosen:string;choose:(key:string)=>void;enter:(e:Entry)=>void}){
 const {sort}=useView()
 const [all,setAll]=useState(false)
 const entries=[...shown.items.map(entry),...(shown.restFiles>0?[smaller(shown.rest,shown.restFiles)]:[])]
 // "Smaller items" stays at the end, whatever the order.
 entries.sort((a,b)=>Number(!a.item)-Number(!b.item)||(sort==='name'?a.name.localeCompare(b.name,undefined,{numeric:true}):sort==='files'?b.files-a.files:b.bytes-a.bytes))
 const most=Math.max(1,...entries.map(e=>e.bytes))
 const Head=({id,children}:{id:Sort;children:string})=><th scope="col" aria-sort={sort===id?id==='name'?'ascending':'descending':undefined}><button type="button" onClick={()=>change({sort:id})}>{children}{sort===id&&<ChevronRight size={13} className={id==='name'?'up':'down'}/>}</button></th>
 return <><table className="storageList"><thead><tr><Head id="name">Name</Head><Head id="files">Files</Head><Head id="size">Size</Head></tr></thead>
  <tbody>{(all?entries:entries.slice(0,60)).map(e=>{const Icon=iconOf(e);return <tr key={e.key} className={e.key===chosen?'chosen':''}>
    <td><button type="button" className="storageRow" data-key={e.key} aria-pressed={e.key===chosen} onClick={()=>choose(e.key)} onDoubleClick={()=>{if(e.folder)enter(e)}}><span className={'rowIcon ink-'+(e.item?kinds[e.kind][1]:'gray')}><Icon size={16}/></span><span className="ellipsis" title={e.name}>{e.name}</span></button>
     {e.folder&&<IconButton icon={ChevronRight} label={'Open '+e.name} onClick={()=>enter(e)}/>}</td>
    <td>{e.files.toLocaleString('en-US')}</td>
    <td><span className="rowSize"><i className={'ink-'+(e.item?kinds[e.kind][1]:'gray')} aria-hidden="true"><b style={{width:e.bytes/most*100+'%'}}/></i><span>{capacity(e.bytes)}</span><small>{share(e.bytes,shown.bytes)}</small></span></td></tr>})}</tbody></table>
  {!all&&entries.length>60&&<div className="more"><Button onClick={()=>setAll(true)}>Show all {entries.length}</Button></div>}</>
}

function Details({entry:e,shown,busy,enter,remove}:{entry:Entry|undefined;shown:Opened;busy:boolean;enter:(e:Entry)=>void;remove:(i:Item)=>void}){
 const {state:{settings:{use24Hour}}}=useHub()
 if(!e)return <div className="storageDetails none"><p>Choose something to see details. Double-click a folder to look inside.</p></div>
 const i=e.item,path=i?shown.path.replace(/\\$/,'')+'\\'+i.name:''
 return <div className="storageDetails"><BadgeIcon icon={iconOf(e)} color={i?kinds[e.kind][1]:'gray'}/><div className="grow" role="status"><h3 className="ellipsis" title={path||undefined}>{e.name}</h3>
   <p>{capacity(e.bytes)} · {share(e.bytes,shown.bytes)} of {shown.crumbs.length>1?shown.name:'everything here'} · {i?i.folder?count(i.files,'file')+', mostly '+kinds[i.kind][0].toLowerCase():kinds[i.kind][0]+(i.modified?' · changed '+when(i.modified,use24Hour):''):count(e.files,'file')+' too small to show one by one'}</p>
   {i?.locked&&<p className="storageWhy">{i.locked}</p>}</div>
  {i&&<div className="row">{i.folder&&<Button small tone="primary" onClick={()=>enter(e)}>Open</Button>}<IconButton icon={FolderOpen} label="Show in File Explorer" onClick={()=>act('storage.reveal',{id:i.id})}/><IconButton icon={Copy} label="Copy path" onClick={()=>copy(path)}/>
   <IconButton icon={Trash2} className="dangerHover" label="Move to Recycle Bin" disabled={!!i.locked||busy} onClick={()=>remove(i)}/></div>}</div>
}

function KindsPanel({shown}:{shown:Opened}){
 const list=order.map(k=>[k,shown.kinds[k]??0] as const).filter(([,n])=>n>0)
 return <section className="panel"><PanelTitle title="By kind" icon={Shapes}><span className="amount">{capacity(shown.bytes)}</span></PanelTitle>
  <div className="kindBar" aria-hidden="true">{list.map(([k,n])=><i key={k} className={'ink-'+kinds[k][1]+(k==='archives'?' striped':'')+(k==='other'?' plain':'')} style={{flexGrow:n}}/>)}</div>
  <ul className="kindList">{[...list].sort((a,b)=>b[1]-a[1]).map(([k,n])=>{const [name,color,Icon]=kinds[k];return <li key={k}><span className={'rowIcon ink-'+color}><Icon size={16}/></span><span className="grow">{name}</span><small>{share(n,shown.bytes)}</small><span className="amount">{capacity(n)}</span></li>})}</ul>
  {!list.length&&<p>Nothing here takes up space.</p>}</section>
}
function GrowthPanel({shown}:{shown:Shown}){
 const {state:{settings:{use24Hour}}}=useHub()
 const g=shown.growth
 const forget=()=>confirmAction('Forget the remembered sizes?','Deskori keeps the names and sizes of the top level of each place you scanned, only on this PC. The next scan then starts fresh.','Forget',async()=>{await rpc('storage.forget');host({shown:view.host!.shown&&{...view.host!.shown,growth:null}});toast('Sizes forgotten')})
 const diff=g?g.after-g.before:0
 const row=(c:Change)=><li key={c.name}><span className="ellipsis grow" title={c.name}>{c.name}</span><small>{c.before?capacity(c.before):'New'} → {c.after?capacity(c.after):'gone'}</small><span className="amount">{c.after>c.before?'+':'−'}{capacity(Math.abs(c.after-c.before))}</span></li>
 return <section className="panel"><PanelTitle title="Since the last scan" icon={TrendingUp}>{g&&<Button small tone="quiet" onClick={forget}>Forget</Button>}</PanelTitle>
  {!g?<p>Scan {placeName(shown.path)} again another day to see what grew. Deskori remembers only the sizes of its top level, on this PC.</p>:<>
   <p>{Math.abs(diff)<1048576?'About the same as':capacity(Math.abs(diff))+(diff>0?' more than':' less than')} on {when(g.at,use24Hour)}.</p>
   {g.grew.length>0&&<><h3 className="growHead">Grew the most</h3><ul className="growList">{g.grew.map(row)}</ul></>}{g.shrank.length>0&&<><h3 className="growHead">Got smaller</h3><ul className="growList">{g.shrank.map(row)}</ul></>}</>}</section>
}

function Result({shown,busy}:{shown:Shown;busy:boolean}){
 const {look}=useView(),{state:{settings:{use24Hour}}}=useHub()
 const [chosen,choose]=useState(''),[moving,setMoving]=useState(false),focus=useRef('')
 const area=useRef<HTMLDivElement>(null)
 const v=shown.view,parent=v.crumbs.at(-2)
 const list=v.items.map(entry),picked=list.find(e=>e.key===chosen)??(chosen==='rest'?smaller(v.rest,v.restFiles):undefined)
 // After opening or leaving a folder the keyboard stays in the map or list.
 async function visit(id:string,select=''){
   const inside=!!area.current?.contains(document.activeElement)
   focus.current=inside?select||'first':'' // before the new content is drawn
   if(await open(id))choose(select);else focus.current=''
 }
 useLayoutEffect(()=>{
   if(!focus.current)return
   const target=[...area.current!.querySelectorAll<HTMLElement>('.mapTile,.storageRow')]
   ;(target.find(t=>t.dataset.key===focus.current)??target[0]??area.current!.querySelector<HTMLElement>('button:not(:disabled)'))?.focus()
   focus.current=''
 },[v])
 const enter=(e:Entry)=>{if(e.item?.folder)void visit(e.item.id)}
 const up=()=>{if(parent)void visit(parent.id,v.id)}
 const remove=(i:Item)=>confirmAction('Move to the Recycle Bin?',`${i.name} (${capacity(i.bytes)}${i.folder?', '+count(i.files,'file'):''}). Only remove things you recognize. Apps and games can stop working without theirs. In a synced folder it is also removed from your other devices.`,'Move to Recycle Bin',async()=>{
   setMoving(true)
   try{const next=await rpc<Shown>('storage.recycle',{id:i.id});++turn;host({shown:next});choose('');toast('Moved to the Recycle Bin','The space is free once you empty the bin in PC care.')}
   finally{setMoving(false)}
 },true)
 const skipped=[shown.denied&&count(shown.denied,'folder')+' that Windows keeps closed',shown.links&&count(shown.links,'link')+' to other places',shown.online&&count(shown.online,'item')+' only in the cloud'].filter(Boolean)
 const unseen=shown.used!==null?shown.used-v.bytes:0
 return <>
  <section className="panel storageResult"><div className="storageHead"><div role="navigation" aria-label="Folders above" className="crumbs"><IconButton icon={CornerLeftUp} label="Go up one folder" disabled={!parent} onClick={up}/><ol>{v.crumbs.map((c,i)=>i>0&&i<v.crumbs.length-2?i===1?<li key={c.id}><span>…</span><ChevronRight size={14}/></li>:null:
     <li key={c.id}>{i===v.crumbs.length-1?<strong aria-current="location" className="ellipsis" title={v.path}>{i?c.name:placeName(shown.path)}</strong>:<><button type="button" className="ellipsis" title={c.name} onClick={()=>void visit(c.id,v.crumbs[i+1].id)}>{i?c.name:placeName(shown.path)}</button><ChevronRight size={14}/></>}</li>)}</ol></div>
    <span className="amount total">{capacity(v.bytes)}</span><Segments label="Show as" value={look} set={look=>change({look})} items={[['map','Map'],['list','List']]}/></div>
   <div ref={area}>{!v.items.length&&!v.rest?<Empty compact icon={FolderOpen} title="Nothing takes up space here" sub={v.restFiles?count(v.restFiles,'file')+' without content on this PC.':undefined}/>:look==='map'?<Map shown={v} chosen={chosen} choose={choose} enter={enter} up={up}/>:<List key={v.id} shown={v} chosen={chosen} choose={choose} enter={enter}/>}</div>
   <Details entry={picked} shown={v} busy={busy||moving} enter={enter} remove={remove}/>
  </section>
  <div className="twoColumns"><KindsPanel shown={v}/><GrowthPanel shown={shown}/></div>
  <p className="hint storageNote">{count(shown.folders,'folder')} scanned {when(shown.at,use24Hour).replace('Today','today')}.{skipped.length?' Left out: '+skipped.join(', ')+'.':''}{v.crumbs.length===1&&unseen>1e9?` Windows counts ${capacity(unseen)} more as used, for example in closed folders and restore points.`:''}{v.crumbs.length===1&&unseen<-1e9?' Some Windows files have two names and are counted twice.':''}</p>
 </>
}

export function StoragePage(){
 const {tab,host:h,failed,problem,choosing}=useView()
 useEffect(()=>{void load()},[])
 const shown=h?.shown,busy=h?.busy,places=h&&(choosing||!shown&&!busy)
 const root=shown?.path??''
 return <>
  <PageTitle title="Storage map" sub="See what fills a drive or folder, and decide what can go.">{tab==='map'&&shown&&!busy&&!choosing&&<><Button onClick={()=>change({choosing:true})}>Look elsewhere</Button><Button icon={RefreshCw} onClick={()=>{if(h!.drives.some(d=>d.root===root))void scan(root);else if(root===h!.folder)void scan();else change({choosing:true})}}>Scan again</Button></>}</PageTitle>
  <div className="toolbar"><Segments label="Storage section" value={tab} set={tab=>change({tab})} items={[['map','Map'],['apps','Apps']]}/>{tab==='apps'&&<Button small tone="quiet" onClick={()=>go('care')}>Free up space in PC care<ChevronRight size={14}/></Button>}</div>
  <div className="stack">{tab==='apps'?<Installed/>:failed&&!h?<section className="panel"><Failed error={failed} retry={load}/></section>:!h?<section className="panel"><Loading/></section>:<>
   {problem&&<div className="callout storageProblem" role="alert"><CircleAlert size={18}/><span className="grow">{problem}</span></div>}
   {busy&&<Scanning key={busy} busy={busy} progress={h.progress} drives={h.drives}/>}
   {places&&<Places h={h} back={!!shown}/>}
   {shown&&!choosing&&<Result shown={shown} busy={!!busy} key={shown.at}/>}</>}</div>
 </>
}
