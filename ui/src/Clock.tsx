import {useEffect,useRef,useState,type CSSProperties} from 'react'
import {CalendarClock,Copy,Flag,Globe2,Moon,Pause,Play,Plus,Repeat,RotateCcw,Search,Sun,Timer,Trash2,ChevronUp,Watch,X} from 'lucide-react'
import {act,close,confirmAction,copy,go,pop,rpc,useHub} from './bridge'
import {aheadText,cities as allCities,compare,findCities} from './cities'
import {dateKey,lapList,lapTime,pad,time,when} from './format'
import {Button,Empty,IconButton,Modal,PageTitle,PanelTitle,Segments,Switch,useNow} from './shared'
import {lengthText,readLength} from './smart'
import type {Countdown,StopClock} from './types'
import './clock.css'

type Tab='timers'|'stopwatch'|'world'
let lastTab:Tab='timers' // kept while the app is open
/** Draws again often enough for a running clock, and not at all when nothing runs. */
function useTicking(every:number,on:boolean){
 const [,draw]=useState(0)
 useEffect(()=>{if(!on)return;const timer=window.setInterval(()=>draw(Date.now()),every);return ()=>clearInterval(timer)},[every,on])
 return Date.now() // never a remembered time, which would be old when a paused timer goes on
}

const left=(t:Countdown,now:number)=>t.end?Math.max(0,Math.ceil((Date.parse(t.end)-now)/1000)):t.finished?0:t.remaining
const digits=(s:number)=>(s>=3600?Math.floor(s/3600)+':'+pad(Math.floor(s%3600/60)):String(Math.floor(s/60)))+':'+pad(s%60)
const titleOf=(t:Countdown)=>t.name||lengthText(t.seconds)+' timer'
function TimerCard({timer:t}:{timer:Countdown}){
 const {settings}=useHub().state,now=useTicking(200,!!t.end),seconds=left(t,now),name=titleOf(t),running=!!t.end
 const share=t.finished?1:Math.min(1,seconds/Math.max(1,t.seconds))
 const send=(command:string,data:object={})=>act(command,{id:t.id,...data})
 const remove=()=>running||!t.finished&&t.remaining<t.seconds?confirmAction('Delete timer?','“'+name+'” has not finished yet.','Delete',()=>rpc('clock.delete',{id:t.id}),true):void send('clock.delete')
 const clock=(v:string)=>dateKey(new Date(v))===dateKey(new Date())?time(v,settings.use24Hour):when(v,settings.use24Hour)
 return <section className={'panel timerCard'+(t.finished?' finished':running?'':' paused')} aria-label={name}>
  <div className="timerHead"><h2 className="ellipsis" title={name}>{name}</h2>
   <IconButton icon={Repeat} size={16} aria-pressed={t.repeat} label={t.repeat?'Stop repeating '+name:'Repeat '+name} disabled={!t.repeat&&t.seconds<60} onClick={()=>send('clock.repeat',{value:!t.repeat})}/>
   <IconButton icon={Trash2} size={16} className="dangerHover" label={'Delete '+name} onClick={remove}/></div>
  <div className="timerRing"><svg viewBox="0 0 120 120" aria-hidden="true"><circle cx="60" cy="60" r="55"/><circle cx="60" cy="60" r="55" pathLength="1" className="timerLeft" style={{strokeDasharray:share+' 1'}}/></svg>
   <div><strong role="timer" aria-label={name+', time left'} className={seconds>=3600?'long':''}>{digits(seconds)}</strong><small>{t.finished?'Done at '+clock(t.finished):running?'Until '+clock(t.end!):t.remaining===t.seconds?'Ready':'Paused'}</small></div></div>
  <div className="row timerButtons">
   <Button small onClick={()=>send('clock.minute')} aria-label={'Add a minute to '+name}>+1 min</Button>
   {running?<Button small icon={Pause} aria-label={'Pause '+name} onClick={()=>send('clock.pause')}>Pause</Button>:<Button small tone="primary" icon={t.finished?RotateCcw:Play} aria-label={(t.finished?'Start again: ':'Resume ')+name} onClick={()=>send('clock.resume')}>{t.finished?'Start again':'Resume'}</Button>}
  </div>
 </section>
}
/** One line per timer that runs or just finished, for the tray panel. */
export function TimerRow({timer:t}:{timer:Countdown}){
 const now=useTicking(250,!!t.end),name=titleOf(t),running=!!t.end
 return <div className="glanceRow"><Timer size={15}/><button className="ellipsis grow" title={name} onClick={()=>go('clock')}>{name}</button><strong role="timer" aria-label={name+', time left'}>{t.finished?'Done':digits(left(t,now))}</strong>
  <IconButton icon={running?Pause:t.finished?RotateCcw:Play} size={15} label={(running?'Pause ':t.finished?'Start again: ':'Resume ')+name} onClick={()=>act(running?'clock.pause':'clock.resume',{id:t.id})}/></div>
}
const presets=[1,3,5,10,15,20,30,45,60]
function Timers(){
 const {timers}=useHub().state.clocks
 const [name,setName]=useState(''),[text,setText]=useState(''),[repeat,setRepeat]=useState(false),[error,setError]=useState(''),[busy,setBusy]=useState(false)
 const field=useRef<HTMLInputElement>(null)
 const seconds=readLength(text)
 async function start(length:number|null){
   if(busy)return
   if(!length){setError('Type a time such as 10 min, 1:30 or 1 h 20 min, up to 24 hours.');field.current?.focus();return}
   setBusy(true);setError('')
   try{await rpc('clock.start',{name,seconds:length,repeat});setName('');setText('');setRepeat(false)}
   catch(e){setError(e instanceof Error?e.message:'Could not start the timer.')}
   finally{setBusy(false)}
 }
 return <div className="stack">
  <section className="panel"><PanelTitle title="New timer" icon={Timer}/>
   <form className="timerForm" noValidate onSubmit={e=>{e.preventDefault();void start(seconds)}}>
    <label className="field grow">Name<input maxLength={60} placeholder="Optional, for example Tea" value={name} onChange={e=>setName(e.target.value)}/></label>
    <label className="field timerLength">Time<input ref={field} maxLength={40} autoComplete="off" placeholder="10 min" aria-invalid={!!error||undefined} aria-describedby="timerHelp" value={text} onChange={e=>{setText(e.target.value);setError('')}}/></label>
    <div className="timerRepeat"><Switch label="Repeat" value={repeat} onChange={setRepeat}/><span aria-hidden="true">Repeat</span></div>
    <Button type="submit" tone="primary" icon={Play} disabled={busy}>Start</Button>
   </form>
   <p id="timerHelp" className={'timerHelp'+(error?' errorText':'')} role={error?'alert':undefined}>{error||(seconds?'Runs for '+lengthText(seconds)+'.':'Or start one right away:')}</p>
   <div className="wrap" role="group" aria-label="Quick timers">{presets.map(n=><Button small key={n} disabled={busy} onClick={()=>start(n*60)}>{lengthText(n*60)}</Button>)}</div>
  </section>
  {timers.length?<div className="timerGrid">{timers.map(t=><TimerCard key={t.id} timer={t}/>)}</div>:
   <section className="panel"><Empty compact icon={Timer} title="No timers yet" sub="Timers keep running while Deskori is in the tray. In search you can also type “timer 10 min tea”."/></section>}
 </div>
}

const total=(w:StopClock,now:number)=>w.before+(w.since?Math.max(0,now-Date.parse(w.since)):0)
function Stopwatch(){
 const {watch}=useHub().state.clocks,running=!!watch.since,now=useTicking(40,running),ms=total(watch,now)
 const ends=watch.laps??[],laps=lapList(ends)
 const send=(action:string)=>act('clock.watch',{action})
 return <div className="stack">
  <section className="panel stopwatch"><div className="stopDigits" role="timer" aria-label="Stopwatch">{lapTime(ms)}</div>
   <div className="row">
    {running?<Button icon={Flag} onClick={()=>send('lap')} disabled={ends.length>=200}>Lap</Button>:<Button icon={RotateCcw} disabled={!ms&&!ends.length} onClick={()=>send('reset')}>Reset</Button>}
    <Button tone="primary" icon={running?Pause:Play} onClick={()=>send(running?'stop':'start')}>{running?'Stop':ms?'Continue':'Start'}</Button>
   </div></section>
  <section className="panel"><PanelTitle title="Laps" icon={Flag}>{!!ends.length&&<Button small tone="quiet" icon={Copy} onClick={()=>copy(['Lap\tTime\tTotal',...laps.map(l=>[l.n,lapTime(l.ms),lapTime(l.end)].join('\t'))].join('\n'))}>Copy laps</Button>}</PanelTitle>
   {ends.length?<table className="laps"><thead><tr><th>Lap</th><th/><th>Time</th><th>Total</th></tr></thead><tbody>
     {running&&<tr className="current"><td>{ends.length+1}</td><td>Now</td><td>{lapTime(Math.max(0,ms-ends.at(-1)!))}</td><td>{lapTime(ms)}</td></tr>}
     {[...laps].reverse().map(l=><tr key={l.n} className={l.mark.toLowerCase()}><td>{l.n}</td><td>{l.mark}</td><td>{lapTime(l.ms)}</td><td>{lapTime(l.end)}</td></tr>)}</tbody></table>:
    <Empty compact icon={Watch} title="No laps yet" sub="Press Lap while the stopwatch runs. It keeps counting when you leave this page."/>}
  </section></div>
}

const clockIn=(at:number,zone:string,use24Hour:boolean)=>new Date(at).toLocaleTimeString('en-US',{timeZone:zone,hour:use24Hour?'2-digit':'numeric',minute:'2-digit',hourCycle:use24Hour?'h23':'h12'})
const setCities=(cities:string[])=>act('clock.cities',{cities})
function World(){
 const {settings:{use24Hour},clocks}=useHub().state,now=useNow()
 const [plan,setPlan]=useState<{day:string;quarter:number}|null>(null)
 const today=new Date(now)
 const day=plan?.day??dateKey(today),quarter=plan?.quarter??today.getHours()*4+Math.floor(today.getMinutes()/15)
 let at=now
 if(plan){const [y,m,d]=plan.day.split('-').map(Number);at=new Date(y,m-1,d,0,plan.quarter*15).getTime()}
 const chosen=clocks.cities.flatMap(name=>allCities.find(c=>c.name===name)??[])
 const here=time(at,use24Hour),zone=Intl.DateTimeFormat().resolvedOptions().timeZone
 const known=allCities.length&&zone.includes('/')?zone.split('/').at(-1)!.replaceAll('_',' '):'This PC'
 const dayName=(n:number)=>n===0?plan?'Same day':'Today':n>0?plan?'Next day':'Tomorrow':plan?'Day before':'Yesterday'
 return <div className="stack">
  <section className="panel worldHere"><div className="worldTop"><div className="grow"><small>{plan?'When it is this time here':'Right now, here'}</small><div className="worldTime">{here}</div><p>{known} · {new Date(at).toLocaleDateString('en-US',{weekday:'long',month:'long',day:'numeric'})}</p></div>
    <label className="field worldDate">Date<input type="date" min="2000-01-01" max="2099-12-31" value={day} onChange={e=>{if(/^20\d\d-/.test(e.target.value))setPlan({day:e.target.value,quarter})}}/></label>
    <Button icon={CalendarClock} disabled={!plan} onClick={()=>setPlan(null)}>Now</Button></div>
   <input type="range" className="range" min={0} max={95} step={1} value={quarter} style={{'--value':quarter/95*100+'%'} as CSSProperties} aria-label="Time here" aria-valuetext={here} onChange={e=>setPlan({day,quarter:e.currentTarget.valueAsNumber})}/>
   <div className="worldScale" aria-hidden="true">{[0,6,12,18,24].map(h=><small key={h}>{use24Hour?pad(h%24)+':00':(h%12||12)+(h%24<12?' AM':' PM')}</small>)}</div>
   <p className="hint">Move the slider to plan a call. Every city below follows.</p></section>
  <section className="panel"><PanelTitle title="Cities" icon={Globe2}>{chosen.length>0&&<Button small icon={Plus} onClick={()=>pop({kind:'city'})}>Add city</Button>}</PanelTitle>
   {chosen.map((c,i)=>{const {ahead,days,hour}=compare(at,c.zone),light=hour>=7&&hour<19
    return <div className="listRow cityRow" key={c.name}><span className={'badgeIcon ink-'+(light?'peach':'iris')} role="img" aria-label={light?'Daytime':'Night'} title={light?'Daytime':'Night'}>{light?<Sun size={19}/>:<Moon size={19}/>}</span>
     <div className="grow"><h3>{c.name}</h3><p>{dayName(days)}, {aheadText(ahead).replace(/^S/,'s')}</p></div>
     <strong className="cityTime">{clockIn(at,c.zone,use24Hour)}</strong>
     <IconButton icon={ChevronUp} size={16} disabled={!i} label={'Move '+c.name+' up'} onClick={()=>{const next=chosen.map(x=>x.name);[next[i-1],next[i]]=[next[i],next[i-1]];void setCities(next)}}/>
     <IconButton icon={X} size={16} label={'Remove '+c.name} onClick={()=>setCities(chosen.filter(x=>x!==c).map(x=>x.name))}/></div>})}
   {!chosen.length&&<Empty compact icon={Globe2} title="No cities yet" sub="Add the places where your family, friends or colleagues are."><Button icon={Plus} onClick={()=>pop({kind:'city'})}>Add a city</Button></Empty>}
  </section></div>
}
export function CityDialog(){
 const {settings:{use24Hour},clocks:{cities}}=useHub().state,now=useNow()
 const [query,setQuery]=useState(''),[error,setError]=useState('')
 const found=findCities(query)
 async function choose(name:string){
   try{await rpc('clock.cities',{cities:[...cities.filter(c=>allCities.some(a=>a.name===c)),name]});close()}
   catch(e){setError(e instanceof Error?e.message:'Could not add this city.')}
 }
 return <Modal title="Add a city" wide>
  <div className="commandInput"><Search size={18}/><input data-focus aria-label="Search cities" placeholder="Search a city or country" value={query} onChange={e=>setQuery(e.target.value)} onKeyDown={e=>{if(e.key==='Enter'){e.preventDefault();const first=query.trim()&&found.find(c=>!cities.includes(c.name));if(first)void choose(first.name)}}}/></div>
  {error&&<p className="errorText cityError" role="alert">{error}</p>}
  <div className="commandList cityList">{found.map(c=><button type="button" key={c.name} disabled={cities.includes(c.name)} onClick={()=>choose(c.name)}><Globe2 size={18}/><span className="grow ellipsis">{c.name} <small>{c.country}</small></span><small>{cities.includes(c.name)?'Added':clockIn(now,c.zone,use24Hour)}</small></button>)}
   {!found.length&&<p>No city found. Try a larger city in the same time zone.</p>}</div>
 </Modal>
}
export function ClockPage(){
 const [tab,setTab]=useState<Tab>(lastTab)
 return <>
  <PageTitle title="Clock" sub="Timers, a stopwatch and the time in other places."/>
  <div className="toolbar"><Segments label="Clock view" value={tab} set={v=>{lastTab=v;setTab(v)}} items={[['timers','Timers'],['stopwatch','Stopwatch'],['world','World clock']]}/></div>
  {tab==='timers'?<Timers/>:tab==='stopwatch'?<Stopwatch/>:<World/>}
 </>
}
