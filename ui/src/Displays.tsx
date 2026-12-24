import {useEffect,useRef,useState} from 'react'
import {Monitor,MonitorCog,Moon,Sun} from 'lucide-react'
import {act,close,pop,report,rpc,toast,useHub} from './bridge'
import {Button,Empty,Failed,Loading,Modal,PageTitle,PanelTitle,Tool} from './shared'
import {Range} from './Sound'
import type {Display,DisplayMode} from './types'

export function useDisplays(){
 const {displayRevision}=useHub()
 const [list,set]=useState<Display[]|null>(null)
 const [error,setError]=useState('')
 const load=()=>rpc<Display[]>('display.list').then(v=>{setError('');set(v)}).catch(e=>setError(e instanceof Error?e.message:'Windows did not answer.'))
 useEffect(()=>{void load()},[displayRevision])
 return {list,load,error}
}
export function Brightness({display:d}:{display:Display}){
 const [level,setLevel]=useState(d.brightness??0)
 const queued=useRef<number|null>(null),busy=useRef(false),last=useRef(d.brightness??0)
 useEffect(()=>{last.current=d.brightness??0;if(!busy.current)setLevel(last.current)},[d.brightness])
 // Monitors answer slowly over DDC/CI, so send only the newest value once the last one lands.
 async function change(value:number){
   setLevel(value);queued.current=value
   if(busy.current)return
   busy.current=true
   try{while(queued.current!==null){const next=queued.current;queued.current=null;await rpc('display.brightness',{id:d.id,level:next});last.current=next}}
   catch(e){queued.current=null;setLevel(last.current);report(e)}
   finally{busy.current=false}
 }
 return <div className="sliderRow brightness"><Sun size={19} className="muted"/><Range value={level} set={v=>void change(v)} label={d.name+' brightness'}/><span className="levelValue">{level}%</span></div>
}
export function KeepModeDialog({seconds}:{seconds:number}){
 const [left,setLeft]=useState(seconds)
 useEffect(()=>{
   const end=Date.now()+seconds*1000
   const timer=window.setInterval(()=>{const next=Math.ceil((end-Date.now())/1000);setLeft(Math.max(0,next));if(next<=0)close()},250)
   return ()=>clearInterval(timer)
 },[seconds])
 const undo=()=>{close();void act('display.revert')}
 return <Modal title="Keep this display mode?" onClose={undo}>
   <div className="formBody"><p className="description">Your previous mode comes back in {left} {left===1?'second':'seconds'} unless you keep this one.</p></div>
   <div className="formFoot"><span className="grow"/><Button onClick={undo}>Go back</Button><Button data-focus tone="primary" onClick={async()=>{if(await act('display.keep',{},'Display mode saved'))close()}}>Keep changes</Button></div>
 </Modal>
}
const same=(a:DisplayMode,b:DisplayMode)=>a.width===b.width&&a.height===b.height
function DisplayPanel({display:d,load}:{display:Display;load:()=>Promise<unknown>}){
 const sizes=d.modes.filter((m,i)=>d.modes.findIndex(x=>same(x,m))===i)
 const rates=d.modes.filter(m=>same(m,d.current))
 async function choose(mode:DisplayMode){
   try{const seconds=await rpc<number|null>('display.mode',{id:d.id,mode});if(seconds)pop({kind:'keepMode',seconds});void load()}
   catch(e){report(e)}
 }
 return <section className="panel">
   <PanelTitle title={d.name} icon={Monitor}>{d.primary&&<span className="count">Main display</span>}</PanelTitle>
   {d.brightness===null?<p>This display does not share its brightness. Turn on DDC/CI in the monitor’s own menu, then reopen this page.</p>:<Brightness display={d}/>}
   <div className="fields modeFields">
     <label className="field">Resolution<select value={d.current.width+'x'+d.current.height} onChange={e=>{
       const size=sizes.find(m=>m.width+'x'+m.height===e.target.value)!
       void choose(d.modes.filter(m=>same(m,size)).find(m=>m.hz===d.current.hz)??size)
     }}>{sizes.map(m=><option key={m.width+'x'+m.height} value={m.width+'x'+m.height}>{m.width} × {m.height}</option>)}</select></label>
     <label className="field">Refresh rate<select value={d.current.hz} onChange={e=>void choose({...d.current,hz:+e.target.value})}>{rates.map(m=><option key={m.hz} value={m.hz}>{m.hz} Hz</option>)}</select></label>
   </div>
 </section>
}
export function DisplaysPage(){
 const {list,load,error}=useDisplays()
 return <>
  <PageTitle title="Displays" sub="Brightness, resolution and refresh rate for each screen."><Tool tool="night" icon={Moon}>Night light</Tool><Tool tool="display" icon={MonitorCog}>Display settings</Tool></PageTitle>
  <div className="stack">
   {error?<section className="panel"><Failed error={error} retry={load}/></section>:!list?<section className="panel"><Loading label="Reading displays"/></section>:list.length?list.map(d=><DisplayPanel key={d.id} display={d} load={load}/>):
     <section className="panel"><Empty icon={Monitor} title="No displays found"><Button onClick={()=>{void load();toast('Checking again')}}>Try again</Button></Empty></section>}
  </div>
 </>
}
