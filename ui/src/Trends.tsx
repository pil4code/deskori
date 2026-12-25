import {useEffect,useState} from 'react'
import {ArrowDownUp,ChartLine} from 'lucide-react'
import {confirmAction,rpc,useHub} from './bridge'
import {capacity,dateKey,time} from './format'
import {Button,Empty,Failed,Loading,PanelTitle,Segments} from './shared'
import './trends.css'

type Point={at:string;cpu:number|null;gpu:number|null;ram:number;samples:number}
type DataDay={day:string;down:number;up:number}
type Trends={points:Point[];days:DataDay[]}
type Range='day'|'week'

function useTrends(range:Range){
 const [data,set]=useState<Trends|null>(null),[error,setError]=useState(''),[turn,again]=useState(0)
 useEffect(()=>{
   let live=true
   const load=()=>rpc<Trends>('trends.get',{range}).then(d=>{if(live){set(d);setError('')}},e=>{if(live)setError(e.message)})
   void load()
   const timer=setInterval(load,60000)
   return ()=>{live=false;clearInterval(timer)}
 },[range,turn])
 return {data,error,reload:()=>again(n=>n+1)}
}
const W=600,H=96
/** One measure over time. Gaps stay empty, because the PC was off or Deskori was not running. */
function Line({name,color,points,get,range,from,to,at,setAt}:{name:string;color:string;points:Point[];get:(p:Point)=>number|null;range:Range;from:number;to:number;at:number|null;setAt:(i:number|null)=>void}){
 const {state:{settings:{use24Hour}}}=useHub()
 const x=(p:Point)=>(Date.parse(p.at)-from)/(to-from)*W,y=(v:number)=>H-2-v/100*(H-4)
 const gap=range==='day'?12*60000:2.5*3600000
 const runs:Point[][]=[]
 let before:Point|null=null
 for(const p of points){
   if(get(p)===null)continue
   if(before&&Date.parse(p.at)-Date.parse(before.at)<=gap)runs.at(-1)!.push(p);else runs.push([p])
   before=p
 }
 const values=points.map(get).filter(v=>v!==null)
 if(!values.length)return null
 const mean=values.reduce((a,b)=>a+b,0)/values.length,peak=Math.max(...values)
 const chosen=at===null?null:points[at],value=chosen?get(chosen):null
 const stamp=(p:Point)=>(range==='week'?new Date(p.at).toLocaleDateString('en-US',{weekday:'short'})+' ':'')+time(p.at,use24Hour)
 const move=(clientX:number,el:Element)=>{
   const r=el.getBoundingClientRect(),t=from+(clientX-r.left)/r.width*(to-from)
   let best=0
   points.forEach((p,i)=>{if(Math.abs(Date.parse(p.at)-t)<Math.abs(Date.parse(points[best].at)-t))best=i})
   setAt(best)
 }
 return <div className="trend">
  <div className="trendHead"><i style={{background:color}}/><h3>{name}</h3><span>{chosen&&value!==null?<><strong>{Math.round(value)}%</strong> at {stamp(chosen)}</>:<>Average {Math.round(mean)}% · Peak {Math.round(peak)}%</>}</span></div>
  <div className="trendPlot" role="slider" tabIndex={0} aria-label={name+' history'} aria-valuemin={0} aria-valuemax={points.length-1} aria-valuenow={at??points.length-1}
    aria-valuetext={chosen&&value!==null?Math.round(value)+'% at '+stamp(chosen):'Average '+Math.round(mean)+'%, peak '+Math.round(peak)+'%'}
    onPointerMove={e=>move(e.clientX,e.currentTarget)} onPointerLeave={()=>setAt(null)} onBlur={()=>setAt(null)}
    onKeyDown={e=>{const step=e.key==='ArrowLeft'?-1:e.key==='ArrowRight'?1:0;if(!step)return;e.preventDefault();setAt(Math.max(0,Math.min(points.length-1,(at??points.length)+step)))}}>
   <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" aria-hidden="true">
    {[0,50,100].map(v=><line key={v} x1="0" x2={W} y1={y(v)} y2={y(v)} className="gridLine"/>)}
    {runs.map((run,i)=>{
      const line=run.length>1?'M'+run.map(p=>x(p).toFixed(1)+' '+y(get(p)!).toFixed(1)).join(' L'):`M${x(run[0]).toFixed(1)} ${y(get(run[0])!).toFixed(1)} h2`
      return <g key={i}>{run.length>1&&<path d={line+` L${x(run.at(-1)!).toFixed(1)} ${H} L${x(run[0]).toFixed(1)} ${H} Z`} fill={color} opacity=".12"/>}<path d={line} fill="none" stroke={color} strokeWidth="2" strokeLinejoin="round" strokeLinecap="round" vectorEffect="non-scaling-stroke"/></g>})}
   </svg>
   <span className="scale top">100%</span><span className="scale">50%</span>
   {chosen&&value!==null&&<><span className="crosshair" style={{left:x(chosen)/W*100+'%'}}/><span className="trendDot" style={{left:x(chosen)/W*100+'%',top:y(value)/H*100+'%',background:color}}/></>}
  </div>
 </div>
}
export function HistoryPanel(){
 const {state:{settings:{use24Hour}}}=useHub()
 const [range,setRange]=useState<Range>('day'),[at,setAt]=useState<number|null>(null)
 const {data,error,reload}=useTrends(range)
 const to=Date.now(),from=to-(range==='day'?1:7)*86400000,points=(data?.points??[]).filter(p=>Date.parse(p.at)>=from)
 const marks=Array.from({length:range==='day'?5:7},(_,i)=>range==='day'?time(from+i*6*3600000,use24Hour):new Date(from+(i+.5)*86400000).toLocaleDateString('en-US',{weekday:'short'}))
 const share={points,range,from,to,at:at!==null&&at<points.length?at:null,setAt}
 return <section className="panel">
  <PanelTitle title="History" icon={ChartLine}><Segments label="History range" items={[['day','24 hours'],['week','7 days']]} value={range} set={r=>{setRange(r);setAt(null)}}/></PanelTitle>
  {error?<Failed error={error} retry={reload}/>:!data?<Loading label="Reading history"/>:points.length<2?<Empty compact icon={ChartLine} title="History starts now" sub="Deskori notes how busy your PC is once a minute, also from the tray. Come back in a while."/>:<>
   <Line name="CPU" color="var(--iris)" get={p=>p.cpu} {...share}/>
   <Line name="Memory" color="var(--blue)" get={p=>p.ram} {...share}/>
   <Line name="GPU" color="var(--aqua)" get={p=>p.gpu} {...share}/>
   <div className={'trendAxis'+(range==='week'?' perDay':'')} aria-hidden="true">{marks.map((m,i)=><span key={i}>{m}</span>)}</div>
   <div className="row trendFoot"><p className="hint grow">Kept on this PC for 7 days. Empty stretches mean the PC was off or Deskori was not running.</p>
    <Button small tone="quiet" onClick={()=>confirmAction('Clear history?','Performance history and data use so far will be removed from this PC.','Clear history',async()=>{await rpc('trends.clear');reload()},true)}>Clear</Button></div></>}
 </section>
}
export function DataUsePanel(){
 const {data,error,reload}=useTrends('day')
 const now=new Date()
 const days=Array.from({length:14},(_,i)=>{const d=new Date(now.getFullYear(),now.getMonth(),now.getDate()-13+i),found=data?.days.find(x=>x.day===dateKey(d));return {d,down:found?.down??0,up:found?.up??0}})
 const max=Math.max(1,...days.map(d=>d.down+d.up)),month=(data?.days??[]).reduce((a,d)=>a+d.down+d.up,0),today=days[13]
 return <section className="panel">
  <PanelTitle title="Data used" icon={ArrowDownUp}/>
  {error?<Failed error={error} retry={reload}/>:!data?<Loading label="Reading data use"/>:!data.days.length?<Empty compact icon={ArrowDownUp} title="Counting starts now" sub="Come back in a while to see how much data this PC uses each day."/>:<>
   <div className="dataUse"><div><div className="bigNumber">{capacity(today.down+today.up)}</div><p>Today · {capacity(today.down)} down, {capacity(today.up)} up</p><p>{capacity(month)} in the last {data.days.length===1?'day':data.days.length+' days with Deskori running'}</p></div>
    <div className="bars" role="list" aria-label="Data used per day">{days.map(({d,down,up})=>{
      const text=d.toLocaleDateString('en-US',{month:'short',day:'numeric'})+': '+capacity(down+up)+' ('+capacity(down)+' down, '+capacity(up)+' up)'
      return <div className="day" role="listitem" aria-label={text} title={text} key={+d}><div className="track"><span style={{height:down+up?Math.max(3,(down+up)/max*100)+'%':0}}/></div><span>{d.getDate()}</span></div>})}</div></div>
   <p className="hint">Counted while Deskori runs. With a VPN, the same traffic can count twice.</p></>}
 </section>
}
