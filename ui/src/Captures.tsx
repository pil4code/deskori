import {memo,useCallback,useEffect,useMemo,useRef,useState} from 'react'
import {CloudDownload,Copy,Crop,FolderOpen,ImageOff,Images,Monitor,Pencil,Pin,PinOff,RefreshCw,ScanText,Trash2} from 'lucide-react'
import {act,confirmAction,pop,report,rpc,toast,useHub} from './bridge'
import {capacity,dateKey,time} from './format'
import {AsyncButton,Button,Empty,Failed,IconButton,Loading,PageTitle,PanelTitle,Segments} from './shared'
import {tellSaved,type Saved} from './Tools'
import './captures.css'

type Shot={name:string;at:string;size:number;online:boolean;width:number;height:number}
type List={items:Shot[];total:number;pins:number}
const step=60
const byAge=(a:Shot,b:Shot)=>Date.parse(b.at)-Date.parse(a.at)

export async function pinArea(){await rpc('shots.pin.area')}
const plural=(n:number,one:string,many:string)=>n.toLocaleString('en-US')+' '+(n===1?one:many)
function dayName(key:string){
 const [y,m,d]=key.split('-').map(Number),now=new Date(),before=new Date(now)
 before.setDate(now.getDate()-1)
 if(key===dateKey(now))return 'Today'
 if(key===dateKey(before))return 'Yesterday'
 return new Date(y,m-1,d).toLocaleDateString('en-US',{weekday:'long',month:'long',day:'numeric',year:y===now.getFullYear()?undefined:'numeric'})
}
function title(shot:Shot,use24Hour:boolean){
 const own=/^Capture \d{4}-[\d -]+( edited( \d+)?)?\.png$/.exec(shot.name)
 return own?time(shot.at,use24Hour)+(own[1]?' · Edited':''):shot.name.replace(/\.[^.]+$/,'')
}

/** Hundreds can be listed, so a card is only drawn again when its own picture changes. */
const Card=memo(function Card({shot,day,use24Hour,removed}:{shot:Shot;day:string;use24Hour:boolean;removed:(name:string)=>void}){
 const [broken,setBroken]=useState(false)
 const name=title(shot,use24Hour),label=name+', '+day
 const url='shots/thumb/'+encodeURIComponent(shot.name)+'?v='+Date.parse(shot.at)
 useEffect(()=>setBroken(false),[url])
 async function readText(){
   const text=await rpc<string>('shots.text',{name:shot.name})
   if(text)toast('Text copied',text.length>90?text.slice(0,90)+'…':text);else toast('No text found','This picture has no text that Windows can read.')
 }
 const recycle=()=>confirmAction('Move to Recycle Bin?','“'+shot.name+'” is moved to the Recycle Bin. You can get it back from there.','Move to Recycle Bin',async()=>{await rpc('shots.recycle',{name:shot.name});removed(shot.name);toast('Moved to Recycle Bin')},true)
 return <li className="shotCard">
  <div className="shotFrame">
   <button type="button" className={'shotOpen'+(shot.width&&shot.width<360&&shot.height<230?' little':'')} title={shot.name} aria-label={'Edit '+label} onClick={()=>pop({kind:'shot',name:shot.name})}>
    {shot.online?<span className="shotNone"><CloudDownload size={24}/>Online only</span>:broken?<span className="shotNone"><ImageOff size={24}/>No preview</span>:
     <img src={url} alt="" loading="lazy" decoding="async" draggable={false} onError={()=>setBroken(true)}/>}
   </button>
   <div className="shotActions">
    <IconButton icon={Copy} size={16} label={'Copy '+label} onClick={()=>act('shots.copy',{name:shot.name},'Picture copied')}/>
    <IconButton icon={Pin} size={16} label={'Pin to screen '+label} onClick={()=>act('shots.pin',{name:shot.name},'Pinned. Press Esc on it to close it.')}/>
    <IconButton icon={ScanText} size={16} label={'Copy text from '+label} onClick={()=>readText().catch(report)}/>
    <IconButton icon={FolderOpen} size={16} label={'Show in folder '+label} onClick={()=>act('shots.reveal',{name:shot.name})}/>
    <IconButton icon={Trash2} size={16} className="dangerHover" label={'Move to Recycle Bin '+label} onClick={recycle}/>
   </div>
  </div>
  <div className="shotInfo"><div className="grow"><h3 className="ellipsis" title={shot.name}>{name}</h3><p className="ellipsis">{shot.width?shot.width+' × '+shot.height+' · ':''}{capacity(shot.size)}</p></div><Pencil size={14} className="muted" aria-hidden="true"/></div>
 </li>
})

const delays=[['0','Now'],['3','3 sec'],['5','5 sec'],['10','10 sec']] as const
function NewShot({pins}:{pins:number}){
 const [delay,setDelay]=useState<'0'|'3'|'5'|'10'>('0'),[waiting,setWaiting]=useState(false)
 async function take(whole:boolean){
   setWaiting(delay!=='0')
   try{tellSaved(await rpc<Saved>('shots.take',{whole,delay:Number(delay)}))}finally{setWaiting(false)}
 }
 return <section className="panel">
  <PanelTitle title="New screenshot" icon={Crop}>{pins>0&&<Button small icon={PinOff} onClick={()=>act('shots.pins.close')}>Close {plural(pins,'pinned picture','pinned pictures')}</Button>}</PanelTitle>
  <div className="wrap shotNew">
   {waiting?<><p className="grow" role="status">Your screenshot is taken in a moment. Open what you want in the picture.</p><Button onClick={()=>act('shots.take.cancel')}>Cancel</Button></>:<>
    <AsyncButton tone="primary" icon={Crop} run={()=>take(false)}>Select an area</AsyncButton>
    <AsyncButton icon={Monitor} run={()=>take(true)}>Whole screen</AsyncButton>
    <AsyncButton icon={Pin} title="Keeps part of the screen in front of other windows" run={pinArea}>Pin an area</AsyncButton>
    <span className="grow"/>
    <span className="row"><small>Take it</small><Segments label="When to take the screenshot" items={delays} value={delay} set={setDelay}/></span></>}
  </div>
 </section>
}

export function CapturesPage(){
 const {shotsRevision,state:{settings:{use24Hour}}}=useHub()
 const [list,setList]=useState<List|null>(null),[error,setError]=useState(''),[busy,setBusy]=useState(false)
 const turn=useRef(0)
 const removed=useCallback((name:string)=>setList(old=>old&&{...old,items:old.items.filter(o=>o.name!==name)}),[])
 /** The first page again, keeping older pictures that were already loaded. */
 async function load(fresh=false){
   const mine=++turn.current
   try{
     const next=await rpc<List>('shots.list',{skip:0,take:step})
     if(mine!==turn.current)return
     setError('')
     setList(old=>{
       if(fresh||!old||next.items.length>=next.total)return next
       const known=new Set(next.items.map(s=>s.name)),oldest=Date.parse(next.items[next.items.length-1].at)
       return {...next,items:[...next.items,...old.items.filter(s=>!known.has(s.name)&&Date.parse(s.at)<=oldest)]}
     })
   }catch(e){if(mine===turn.current)setError(e instanceof Error?e.message:'Try again.')}
 }
 useEffect(()=>{void load()},[shotsRevision])
 useEffect(()=>()=>{turn.current++},[])
 async function more(){
   setBusy(true)
   const mine=turn.current
   try{
     const next=await rpc<List>('shots.list',{skip:list!.items.length,take:step})
     if(mine===turn.current)setList(old=>{const known=new Set(old!.items.map(s=>s.name));return {...next,items:[...old!.items,...next.items.filter(s=>!known.has(s.name))].sort(byAge)}})
   }catch(e){report(e)}finally{setBusy(false)}
 }
 const days=useMemo(()=>{const all=new Map<string,Shot[]>();for(const shot of list?.items??[]){const key=dateKey(new Date(shot.at));all.set(key,[...all.get(key)??[],shot])}return all},[list])
 return <>
  <PageTitle title="Captures" sub="Your screenshots, ready to edit, copy or pin."><IconButton icon={RefreshCw} label="Refresh pictures" onClick={()=>load(true)}/><Button icon={FolderOpen} onClick={()=>act('capture.folder')}>Open folder</Button></PageTitle>
  <div className="stack">
   <NewShot pins={list?.pins??0}/>
   {error?<section className="panel"><Failed error={error} retry={()=>load(true)}/></section>:!list?<Loading label="Looking for your pictures"/>:!list.items.length?
    <section className="panel"><Empty icon={Images} title="No captures yet" sub="Screenshots you take with Deskori appear here. They are saved in Pictures, in the Deskori folder."/></section>:<>
    {[...days].map(([key,shots])=>{const day=dayName(key);return <section key={key} className="shotDay" aria-label={day}><h2>{day}</h2>
      <ul className="shotGrid">{shots.map(s=><Card key={s.name} shot={s} day={day} use24Hour={use24Hour} removed={removed}/>)}</ul></section>})}
    {list.items.length<list.total&&<div className="more shotMore"><p>{list.items.length.toLocaleString('en-US')} of {plural(list.total,'picture','pictures')}</p><Button disabled={busy} aria-busy={busy||undefined} onClick={more}>Show more</Button></div>}
   </>}
  </div>
 </>
}
