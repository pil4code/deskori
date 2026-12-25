import {memo,useCallback,useEffect,useRef,useState,type CSSProperties} from 'react'
import {AppWindow,CircleAlert,CloudDownload,Copy,Crop,FilmIcon,FolderOpen,HardDrive,Lock,Mic,Monitor,MousePointer2,Pause,Pencil,Play,RefreshCw,Scissors,Square,Trash2,Video,Volume2} from 'lucide-react'
import {act,confirmAction,report,rpc,toast,useHub} from './bridge'
import {capacity,when} from './format'
import type {RecorderChoices,Tape} from './types'
import {AsyncButton,Button,Empty,Failed,IconButton,Loading,Modal,PageTitle,PanelTitle,Segments,Toggle} from './shared'
import './recorder.css'

type Item={name:string;at:string;size:number;online:boolean;video:boolean;seconds:number|null;width:number;height:number;sound:boolean}
type List={items:Item[];total:number;leftovers:number}
type Sources={supported:boolean;screens:{id:string;name:string;primary:boolean;width:number;height:number}[];windows:{id:string;name:string;title:string}[]}
type What='screen'|'window'|'area'

/** 1:02:03 or 2:03. */
const length=(seconds:number)=>{
 const s=Math.max(0,Math.floor(seconds)),h=Math.floor(s/3600),two=(n:number)=>String(n).padStart(2,'0')
 return (h?h+':'+two(Math.floor(s%3600/60)):String(Math.floor(s/60)))+':'+two(s%60)
}
const spoken=(seconds:number)=>{const s=Math.round(seconds),m=Math.floor(s/60);return (m?m+' min ':'')+s%60+' sec'}
const stem=(name:string)=>name.replace(/\.[^.]+$/,'')
const address=(kind:'file'|'thumb',item:Item)=>'recordings/'+kind+'/'+encodeURIComponent(item.name)+'?v='+Date.parse(item.at)
/** Files named by Deskori only carry the date, which is shown anyway. */
const title=(item:Item)=>/^(Recording|Voice memo) \d{4}-\d\d-\d\d \d\d-\d\d-\d\d( trimmed)?$/.exec(stem(item.name))?.slice(1).join('')||stem(item.name)
function useEvent<T>(name:string,run:(data:T)=>void){
 const latest=useRef(run)
 useEffect(()=>{latest.current=run})
 useEffect(()=>{const heard=(e:Event)=>latest.current((e as CustomEvent<T>).detail);window.addEventListener(name,heard);return ()=>window.removeEventListener(name,heard)},[name])
}
function useLength(tape:Tape){
 const [,tick]=useState(0)
 useEffect(()=>{if(tape.since===null)return;const timer=window.setInterval(()=>tick(n=>n+1),250);return ()=>clearInterval(timer)},[tape.since])
 return (tape.before+(tape.since===null?0:Math.max(0,Date.now()-tape.since)))/1000
}
const pause=(tape:Tape)=>act(tape.phase==='paused'?'recorder.resume':'recorder.pause')
const active=(tape:Tape|null):tape is Tape=>!!tape&&tape.phase!=='idle'

/** In the tray panel, only while something is recorded. */
export function TapeRow(){const {tape}=useHub();return active(tape)?<Row tape={tape}/>:null}
function Row({tape}:{tape:Tape}){
 const time=useLength(tape),busy=tape.phase==='starting'||tape.phase==='saving'
 return <section className="panel tapeRow" aria-label="Recording">
  <i className={'tapeDot '+tape.phase}/><span className="grow ellipsis">{tape.phase==='starting'?'Starting':tape.phase==='saving'?'Saving':(tape.phase==='paused'?'Paused ':'Recording ')+length(time)}</span>{tape.mic&&!busy&&<Mic size={15} role="img" aria-label="The microphone is recorded"/>}
  {!busy&&<><IconButton icon={tape.phase==='paused'?Play:Pause} label={tape.phase==='paused'?'Continue recording':'Pause recording'} onClick={()=>pause(tape)}/><IconButton icon={Square} label="Stop recording" onClick={()=>act('recorder.stop')}/></>}
 </section>
}

function Level(){
 const bar=useRef<HTMLElement>(null)
 // Ten times a second, so past React.
 useEvent<number>('recorderLevel',level=>{if(bar.current)bar.current.style.transform='scaleX('+level/100+')'})
 return <div className="tapeLevel" aria-hidden="true"><i ref={bar}/></div>
}
function Now({tape}:{tape:Tape}){
 const time=useLength(tape),[name,setName]=useState('')
 const starting=tape.phase==='starting',saving=tape.phase==='saving',paused=tape.phase==='paused'
 return <section className="panel tapeNow">
  <div className="tapeState" role="status"><i className={'tapeDot '+tape.phase}/>{starting?'Starting in a moment':saving?'Saving':paused?'Paused':'Recording'}{tape.title&&<span className="muted ellipsis">{tape.title}</span>}</div>
  <div className="tapeTime" role="timer" aria-label="Length of the recording">{length(time)}</div>
  {(tape.sound||tape.mic)&&<Level/>}
  <div className="tapeFacts">
   {tape.sound&&<span><Volume2 size={14}/>PC sound</span>}{tape.mic&&<span><Mic size={14}/>Microphone</span>}{!tape.sound&&!tape.mic&&!starting&&<span>No sound</span>}
  </div>
  {tape.locked&&<p className="tapeNote"><Lock size={15}/>The lock screen cannot be recorded. The recording goes on when you unlock the PC.</p>}
  {tape.low&&<p className="tapeNote warning"><HardDrive size={15}/>The disk is getting full. Deskori saves the recording before no space is left.</p>}
  {tape.voice&&!starting&&!saving&&<label className="field tapeName">Name<input value={name} maxLength={120} placeholder="Optional" autoComplete="off" onChange={e=>{setName(e.target.value);void rpc('recorder.name',{title:e.target.value.trim()}).catch(()=>{/* stopping sends it again */})}}/></label>}
  <div className="tapeKeys">
   {starting&&!tape.voice?<Button onClick={()=>act('recorder.cancel')}>Cancel</Button>:<>
    <Button icon={paused?Play:Pause} disabled={starting||saving} onClick={()=>pause(tape)}>{paused?'Continue':'Pause'}</Button>
    <Button tone="danger" icon={Square} disabled={starting||saving} onClick={()=>act('recorder.stop',{title:name.trim()})}>Stop and save</Button></>}
  </div>
 </section>
}

const places=[['screen','Whole screen'],['window','Window'],['area','Area']] as const
const qualities=[['small','Small file'],['normal','Normal'],['high','Best']] as const
const speeds=[['30','30'],['60','60']] as const
function Screen({choices}:{choices:RecorderChoices}){
 const {audio}=useHub(),input=audio?.devices.find(d=>d.input&&d.primary)
 const [what,setWhat]=useState<What>('screen'),[id,setId]=useState(''),[sources,setSources]=useState<Sources|null>(null),[error,setError]=useState('')
 const alive=useRef(true)
 const load=useCallback(async()=>{
   try{const next=await rpc<Sources>('recorder.sources');if(alive.current){setSources(next);setError('')}}catch(e){if(alive.current)setError(e instanceof Error?e.message:'Try again.')}
 },[])
 useEffect(()=>{alive.current=true;void load();return ()=>{alive.current=false}},[load])
 const set=(change:Partial<RecorderChoices>)=>act('recorder.choices',change)
 const list=what==='screen'?sources?.screens.map(s=>({id:s.id,text:s.name+(s.primary?' (main)':'')+', '+s.width+' × '+s.height}))??[]:sources?.windows.map(w=>({id:w.id,text:w.title===w.name?w.name:w.name+': '+w.title}))??[]
 const chosen=list.find(x=>x.id===id)?.id??(what==='screen'?sources?.screens.find(s=>s.primary)?.id:'')??list[0]?.id??''
 if(sources&&!sources.supported)return <section className="panel"><PanelTitle title="Screen" icon={Video}/><Empty compact icon={Video} title="Not possible on this PC" sub="This version of Windows does not let apps record the screen. Voice memos still work."/></section>
 return <section className="panel tapeNew">
  <PanelTitle title="Screen" icon={Video}/>
  {error?<Failed error={error} retry={load}/>:<>
   <Segments label="What to record" items={places} value={what} set={next=>{setWhat(next);setId('');if(next==='window')void load()}}/>
   <div className="tapePick">
    {what==='area'?<p className="hint"><Crop size={16}/>You choose the area with the mouse right after you start.</p>:
     <><span className="tapeIcon">{what==='screen'?<Monitor size={17}/>:<AppWindow size={17}/>}</span>
      <select aria-label={what==='screen'?'Screen to record':'Window to record'} value={chosen} disabled={!list.length} onChange={e=>setId(e.target.value)}>
       {what==='window'&&<option value="">{list.length?'Choose a window':'No open windows'}</option>}{list.map(x=><option key={x.id} value={x.id}>{x.text}</option>)}
      </select>{what==='window'&&<IconButton icon={RefreshCw} label="Look for windows again" onClick={load}/>}</>}
   </div>
   <div className="tapeOptions">
    <Toggle icon={Volume2} label="PC sound" sub="Everything you hear" value={choices.sound} onChange={sound=>set({sound})}/>
    <Toggle icon={Mic} label="Microphone" sub={choices.mic&&input?.muted?input.name+' is muted, so your voice is not heard':choices.mic?'Your voice is recorded too':'Off, nothing you say is recorded'} value={choices.mic} onChange={mic=>set({mic})}/>
    <Toggle icon={MousePointer2} label="Mouse pointer" value={choices.pointer} onChange={pointer=>set({pointer})}/>
    <div className="setting"><div className="grow"><h3>Quality</h3></div><Segments label="Quality" items={qualities} value={choices.quality} set={quality=>set({quality})}/></div>
    <div className="setting"><div className="grow"><h3>Pictures per second</h3></div><Segments label="Pictures per second" items={speeds} value={choices.fps===60?'60':'30'} set={fps=>set({fps:fps==='60'?60:30})}/></div>
   </div>
   <div className="tapeStart"><AsyncButton tone="primary" icon={Video} disabled={!sources||what!=='area'&&!chosen} run={()=>rpc('recorder.start',{what,id:what==='area'?'':chosen})}>Start recording</AsyncButton><small>{what==='area'?'Starts 3 seconds after you chose the area.':'Starts after 3 seconds.'}</small></div>
  </>}
 </section>
}
function Voice(){
 const {audio}=useHub(),mic=audio?.devices.find(d=>d.input&&d.primary)
 return <section className="panel tapeVoice">
  <PanelTitle title="Voice memo" icon={Mic}/>
  <div className="tapeMemo">
   <AsyncButton className="tapeRecord" aria-label="Record a voice memo" disabled={!!audio&&!audio.error&&!mic} run={()=>rpc('recorder.start',{what:'voice'})}><Mic size={30}/></AsyncButton>
   <h3>{audio&&!audio.error&&!mic?'No microphone found':'Record a voice memo'}</h3>
   <p className="hint">{audio&&!audio.error&&!mic?'Connect one and it appears here.':mic?.muted?mic.name+' is muted. Turn it on first, or the memo stays silent.':mic?'Uses '+mic.name+'. It starts right away.':'It starts right away.'}</p>
  </div>
 </section>
}

const Bars=({wave,done=0}:{wave:number[];done?:number})=><span className="tapeWave" aria-hidden="true">{wave.map((v,i)=><i key={i} className={(i+.5)/wave.length<done?'on':''} style={{height:Math.max(6,v)+'%'}}/>)}</span>
/** Only one memo plays at a time. */
let playing:HTMLAudioElement|null=null
type RowProps={item:Item;use24Hour:boolean;fresh:boolean;open:(item:Item)=>void;removed:(name:string)=>void}
const copyFile=(item:Item)=>act('recorder.copy',{name:item.name},'File copied. Paste it in a folder or a chat.')
const recycle=(item:Item,removed:(name:string)=>void)=>confirmAction('Move to Recycle Bin?','“'+item.name+'” is moved to the Recycle Bin. You can get it back from there.','Move to Recycle Bin',async()=>{await rpc('recorder.recycle',{name:item.name});removed(item.name);toast('Moved to Recycle Bin')},true)
function Actions({item,open,removed}:Pick<RowProps,'item'|'open'|'removed'>){
 const label=stem(item.name)
 return <>
  {!item.online&&item.seconds!==null&&<IconButton icon={Pencil} size={16} label={'Rename or trim '+label} onClick={()=>open(item)}/>}
  <IconButton icon={Copy} size={16} label={'Copy file '+label} onClick={()=>copyFile(item)}/>
  <IconButton icon={FolderOpen} size={16} label={'Show in folder '+label} onClick={()=>act('recorder.reveal',{name:item.name})}/>
  <IconButton icon={Trash2} size={16} className="dangerHover" label={'Move to Recycle Bin '+label} onClick={()=>recycle(item,removed)}/>
 </>
}
const Film=memo(function Film({item,use24Hour,fresh,open,removed}:RowProps){
 const [broken,setBroken]=useState(false),damaged=!item.online&&item.seconds===null
 return <li className={'tapeCard'+(fresh?' fresh':'')}>
  <button type="button" className="tapeFrame" disabled={item.online||damaged} aria-label={'Play '+stem(item.name)} onClick={()=>open(item)}>
   {item.online?<span className="tapeNone"><CloudDownload size={23}/>Online only</span>:damaged?<span className="tapeNone"><CircleAlert size={23}/>Cannot be played</span>:<>
    {broken?<span className="tapeNone"><FilmIcon size={23}/></span>:<img src={address('thumb',item)} alt="" loading="lazy" decoding="async" draggable={false} onError={()=>setBroken(true)}/>}
    <span className="tapePlay"><Play size={19}/></span><span className="tapeLength">{length(item.seconds!)}</span></>}
  </button>
  <div className="tapeInfo"><h3 className="ellipsis" title={item.name+(item.height?", "+item.width+" × "+item.height:"")}>{title(item)}</h3><p className="ellipsis">{when(item.at,use24Hour)} · {capacity(item.size)}</p>
   <div className="tapeActions"><Actions item={item} open={open} removed={removed}/></div></div>
 </li>
})
const Memo=memo(function Memo({item,use24Hour,fresh,open,removed}:RowProps){
 const [wave,setWave]=useState<number[]>([]),[at,setAt]=useState(0),[on,setOn]=useState(false)
 const sound=useRef<HTMLAudioElement>(null),damaged=item.online||item.seconds===null,total=item.seconds??0
 useEffect(()=>{
   let mine=true
   if(!damaged)rpc<number[]|null>('recorder.wave',{name:item.name}).then(w=>{if(mine&&w)setWave(w)}).catch(()=>{/* it still plays */})
   return ()=>{mine=false}
 },[item.name,item.at,damaged])
 async function toggle(){
   const s=sound.current!
   if(!s.paused){s.pause();return}
   if(playing!==s)playing?.pause()
   playing=s
   try{await s.play()}catch(e){if((e as Error).name!=='AbortError')report(new Error('This memo could not be played.'))}
 }
 return <li className={'tapeMemoRow'+(fresh?' fresh':'')}>
  <IconButton className="tapeToggle" icon={on?Pause:Play} label={(on?'Pause ':'Play ')+stem(item.name)} disabled={damaged} onClick={toggle}/>
  <div className="tapeMemoText"><h3 className="ellipsis" title={item.name}>{title(item)}</h3><p className="ellipsis">{when(item.at,use24Hour)} · {capacity(item.size)}</p></div>
  {damaged?<p className="grow hint">{item.online?'Online only':'Cannot be played'}</p>:<div className="tapeSeek"><Bars wave={wave.length?wave:Array(64).fill(6)} done={total?at/total:0}/>
   <input type="range" min={0} max={total} step={.1} value={Math.min(at,total)} aria-label={'Position in '+stem(item.name)} aria-valuetext={spoken(at)} onChange={e=>{const t=Number(e.target.value);setAt(t);if(sound.current)sound.current.currentTime=t}}/></div>}
  <span className="tapeClock">{damaged?'':length(on||at?at:total)}</span>
  <div className="row tapeActions"><Actions item={item} open={open} removed={removed}/></div>
  {!damaged&&<audio ref={sound} preload="none" src={address('file',item)} onPlay={()=>setOn(true)} onPause={()=>setOn(false)} onEnded={()=>{setOn(false);setAt(0)}} onTimeUpdate={e=>{const t=e.currentTarget;if(!t.ended)setAt(t.currentTime)}}/>}
 </li>
})

/** Plays one recording, and renames or shortens it. */
function Player({item,close}:{item:Item;close:(next?:string)=>void}){
 const {tape}=useHub()
 const [name,setName]=useState(stem(item.name)),[error,setError]=useState(''),[broken,setBroken]=useState(false),[cutting,setCutting]=useState(false),[range,setRange]=useState([0,item.seconds??0]),[wave,setWave]=useState<number[]>([])
 const media=useRef<HTMLVideoElement&HTMLAudioElement>(null),total=item.seconds??0,[from,to]=range
 useEffect(()=>{playing?.pause();if(!item.video)rpc<number[]|null>('recorder.wave',{name:item.name}).then(w=>setWave(w??[])).catch(()=>{})},[item])
 const move=(next:number[],seek:number)=>{setRange(next);if(media.current){media.current.pause();media.current.currentTime=seek}}
 const whole=from<.05&&to>total-.05,changed=name.trim()!==stem(item.name)
 async function rename(){
   setError('')
   try{const next=await rpc<string>('recorder.rename',{name:item.name,title:name});toast('Renamed');close(next)}catch(e){setError(e instanceof Error?e.message:'Could not rename it.')}
 }
 async function trim(){
   setError('')
   try{await rpc('recorder.trim',{name:item.name,from,to});close()}catch(e){setError(e instanceof Error?e.message:'Could not trim it.')}
 }
 // Plays only the chosen part while it is being chosen.
 const watch=()=>{const m=media.current;if(cutting&&m&&!m.paused&&m.currentTime>=to)m.pause()}
 const player={ref:media,src:address('file',item),controls:true,controlsList:'nodownload noplaybackrate noremoteplayback',onError:()=>setBroken(true),onTimeUpdate:watch}
 return <Modal wide title={title(item)} onClose={()=>close()}>
  <div className="tapePlayer">
   {broken?<Empty compact icon={CircleAlert} title="Cannot be played here" sub="The file may have moved, or it uses a format that this page does not know. Show it in its folder to open it with another app."/>:
    item.video?<video {...player} disablePictureInPicture preload="metadata" aria-label={stem(item.name)}/>:<div className="tapeListen"><Bars wave={wave.length?wave:Array(64).fill(6)}/><audio {...player} preload="metadata" aria-label={stem(item.name)}/></div>}
   {cutting?<div className="tapeCut">
     <div className="tapeStrip" style={{'--from':from/total*100+'%','--to':100-to/total*100+'%'} as CSSProperties}><i/></div>
     <label>Start<input type="range" min={0} max={total} step={.1} value={from} aria-valuetext={spoken(from)} onChange={e=>{const v=Math.max(0,Math.min(Number(e.target.value),to-.5));move([v,to],v)}}/><output>{length(from)}</output></label>
     <label>End<input type="range" min={0} max={total} step={.1} value={to} aria-valuetext={spoken(to)} onChange={e=>{const v=Math.min(total,Math.max(Number(e.target.value),from+.5));move([from,v],Math.max(0,v-.1))}}/><output>{length(to)}</output></label>
     <p className="hint">Keeps {spoken(to-from)} and saves it as a new file. The original stays as it is.</p>
    </div>:<form className="tapeRename" onSubmit={e=>{e.preventDefault();if(changed)void rename()}}><label className="field grow">Name<input value={name} maxLength={120} required autoComplete="off" onChange={e=>setName(e.target.value)}/></label><Button type="submit" disabled={!changed||!name.trim()}>Rename</Button></form>}
   {error&&<div className="formError" role="alert">{error}</div>}
  </div>
  <div className="formFoot">{cutting?<><span className="grow"/><Button onClick={()=>{setCutting(false);setRange([0,total])}}>Back</Button><Button tone="primary" icon={Scissors} disabled={whole||!!tape?.trim} onClick={trim}>Save as new file</Button></>:
   <><Button icon={Scissors} disabled={total<1||!!tape?.trim||active(tape)} title={active(tape)?'Finish the current recording first':undefined} onClick={()=>setCutting(true)}>Trim</Button><span className="grow"/><Button icon={Copy} onClick={()=>copyFile(item)}>Copy file</Button><Button icon={FolderOpen} onClick={()=>act('recorder.reveal',{name:item.name})}>Show in folder</Button></>}</div>
 </Modal>
}

function Library(){
 const {tape,state:{settings:{use24Hour}}}=useHub()
 const [list,setList]=useState<List|null>(null),[error,setError]=useState(''),[show,setShow]=useState<Item|null>(null),[fresh,setFresh]=useState('')
 const turn=useRef(0)
 const load=useCallback(async()=>{
   const mine=++turn.current
   try{const next=await rpc<List>('recorder.list');if(mine===turn.current){setList(next);setError('')}}catch(e){if(mine===turn.current)setError(e instanceof Error?e.message:'Try again.')}
 },[])
 useEffect(()=>{void load();return ()=>{turn.current++;playing=null}},[load])
 useEvent('recordings',load)
 useEvent<{name:string;trimmed:boolean}>('recorderDone',({name,trimmed})=>{setFresh(name);toast(trimmed?'Shorter copy saved':'Recording saved',name)})
 const removed=useCallback((name:string)=>setList(old=>old&&{...old,items:old.items.filter(i=>i.name!==name)}),[])
 if(error)return <section className="panel"><Failed error={error} retry={load}/></section>
 if(!list)return <Loading label="Looking for your recordings"/>
 const films=list.items.filter(i=>i.video),memos=list.items.filter(i=>!i.video),row=(item:Item)=>({item,use24Hour,fresh:item.name===fresh,open:setShow,removed})
 return <>
  {tape?.trim&&<section className="panel tapeBusy" role="status"><Scissors size={17}/><span className="grow ellipsis">Saving a shorter copy of {stem(tape.trim.name)}</span><progress max={100} value={tape.trim.percent} aria-label="Progress"/><span className="tapeClock">{tape.trim.percent}%</span><Button small onClick={()=>act('recorder.trim.cancel')}>Cancel</Button></section>}
  {list.leftovers>0&&!active(tape)&&<section className="panel tapeBusy"><CircleAlert size={17}/><p className="grow">{list.leftovers===1?'A recording was':list.leftovers+' recordings were'} cut off before {list.leftovers===1?'it':'they'} could be saved, for example by a power cut. {list.leftovers===1?'It':'They'} cannot be played.</p><Button small onClick={()=>confirmAction('Move to Recycle Bin?','The incomplete files are moved to the Recycle Bin.','Move to Recycle Bin',()=>rpc('recorder.leftovers'),true)}>Remove</Button></section>}
  {!list.items.length?active(tape)?null:<section className="panel"><Empty icon={Video} title="No recordings yet" sub="Videos are saved in Videos and voice memos in Music, each in a folder named Deskori."/></section>:<>
   {films.length>0&&<section className="tapeGroup" aria-label="Videos"><div className="tapeHead"><h2>Videos</h2><Button small tone="quiet" icon={FolderOpen} onClick={()=>act('recorder.folder',{voice:false})}>Open folder</Button></div><ul className="tapeGrid">{films.map(i=><Film key={i.name} {...row(i)}/>)}</ul></section>}
   {memos.length>0&&<section className="tapeGroup" aria-label="Voice memos"><div className="tapeHead"><h2>Voice memos</h2><Button small tone="quiet" icon={FolderOpen} onClick={()=>act('recorder.folder',{voice:true})}>Open folder</Button></div><ul className="panel tapeMemos">{memos.map(i=><Memo key={i.name} {...row(i)}/>)}</ul></section>}
   {list.total>list.items.length&&<p className="hint">The newest {list.items.length} of {list.total.toLocaleString('en-US')} recordings are shown. Open the folder to see all.</p>}
  </>}
  {show&&<Player key={show.name} item={show} close={next=>{setShow(null);if(next)setFresh(next)}}/>}
 </>
}

export function RecorderPage(){
 const {tape,state}=useHub()
 const choices:RecorderChoices=state.recorder
 return <>
  <PageTitle title="Recorder" sub="Record your screen or your voice. Everything stays on this PC."/>
  <div className="stack">
   {active(tape)?<Now tape={tape}/>:<div className="tapeColumns"><Screen choices={choices}/><Voice/></div>}
   <Library/>
  </div>
 </>
}
