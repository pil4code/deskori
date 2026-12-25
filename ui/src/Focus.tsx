import {useState} from 'react'
import {ChevronRight,Coffee,Goal,History,Pause,Play,RotateCcw,Timer} from 'lucide-react'
import {act,confirmAction,go,rpc,useHub} from './bridge'
import {countdown,dateKey,duration,remaining,when} from './format'
import {BadgeIcon,Button,Empty,IconButton,PageTitle,PanelTitle,Segments,useNow} from './shared'
import {Silk} from './Silk'
import {SoundsPanel} from './Sounds'

export function FocusCard({home=false}:{home?:boolean}){
 const {state:{clock,settings}}=useHub()
 const now=useNow()
 const [selected,setMode]=useState<'focus'|'break'>('focus')
 const [custom,setCustom]=useState<number|null>(null)
 const mode=clock?.mode??selected
 const minutes=custom??(mode==='focus'?settings.focusMinutes:settings.breakMinutes)
 const total=clock?.seconds??minutes*60
 const left=remaining(clock,minutes,now)
 const playing=Boolean(clock?.end)
 function start(){
   if(clock)void act('timer',{action:playing?'pause':'resume'})
   else void act('timer',{action:'start',mode,minutes})
 }
 function reset(){
   confirmAction('End this timer?', 'This session will stop without being counted in your history.', 'End timer',()=>rpc('timer',{action:'stop'}))
 }
 return <section className={'panel focusCard'+(home?' smallFocus':' fullFocus')}>
   <Silk variant={mode==='break'?'ocean':'violet'}/>
   <div className="focusTop">
     {home?<button className="heading" onClick={()=>go('focus')}><h2>{mode==='break'?'Break timer':'Focus timer'}</h2><ChevronRight size={16}/></button>:
       clock?<h2>{mode==='focus'?'Focus session':'Break'}</h2>:
       <Segments label="Timer mode" items={[[ 'focus','Focus'],['break','Break']]}
       value={mode} set={v=>{setMode(v);setCustom(null)}}/>}
     {clock&&<span className="liveLabel"><i/>{playing?'Running':'Paused'}</span>}
   </div>
   <div className="focusMain">
     <div className="digits" role="timer" aria-label="Time remaining">{countdown(left)}</div>
     {!home&&!clock&&<div className="minuteChoices">
       {(mode==='focus'?[15,25,45,60]:[5,10,15]).map(n=><button type="button" className={n===minutes?'picked':''} key={n} onClick={()=>setCustom(n)}>{n}m</button>)}
       <label className="customMinutes"><input type="number" aria-label="Custom timer minutes" min="1" max="240" value={minutes||''} onChange={e=>setCustom(Math.max(0,Math.min(240,Math.trunc(+e.target.value))))}/>min</label>
     </div>}
     <div className="row">
       <Button tone="white" disabled={!minutes&&!clock} onClick={start}>{playing?<Pause size={15} fill="currentColor"/>:<Play size={15} fill="currentColor"/>}
         {playing?'Pause':clock?'Resume':mode==='focus'?'Start focus':'Start break'}</Button>
       {clock&&<IconButton className="glass reset" label="End timer" icon={RotateCcw} onClick={reset}/>}
     </div>
   </div>
   {clock&&<div className="focusProgress"><div style={{width:100*(1-left/total)+'%'}}/></div>}
 </section>
}

export function FocusPage(){
 const {state:{sessions,settings}}=useHub()
 const today=sessions.filter(s=>s.mode==='focus'&&dateKey(new Date(s.at))===dateKey(new Date()))
 const total=today.reduce((sum,s)=>sum+s.seconds,0)
 const week=Array.from({length:7},(_,i)=>{
   const d=new Date();d.setDate(d.getDate()-6+i)
   const seconds=sessions.filter(s=>s.mode==='focus'&&dateKey(new Date(s.at))===dateKey(d)).reduce((a,s)=>a+s.seconds,0)
   return {d,seconds}
 })
 const max=Math.max(...week.map(w=>w.seconds),1800)
 return <>
   <PageTitle title="Focus timer" sub="Set time aside for one task, then take a break."><Button icon={Timer} onClick={()=>{go('settings');requestAnimationFrame(()=>{const at=document.getElementById('timerDefaults');at?.scrollIntoView({block:'center'});at?.querySelector('input')?.focus({preventScroll:true})})}}>Timer defaults</Button></PageTitle>
   <div className="stack">
    <div className="twoColumns focusColumns">
      <FocusCard/>
      <section className="panel week"><PanelTitle title="Last 7 days" icon={Goal}/>
       <div className="bigNumber">{duration(total)}</div><p>Today · {today.length} {today.length===1?'session':'sessions'}</p>
       <div className="bars">{week.map(({d,seconds},i)=><div className="day" key={i} title={duration(seconds)}><div className="track"><span style={{height:Math.max(3,seconds/max*100)+'%'}}/></div><span>{d.toLocaleDateString('en-US',{weekday:'short'})}</span></div>)}</div>
      </section>
    </div>
    <SoundsPanel/>
    <section className="panel">
      <PanelTitle title="Recent sessions" icon={History}/>
      {!sessions.length?<Empty icon={Timer} title="No completed sessions yet" sub="Finish a focus session or break to log it here."/>:
       sessions.slice(0,14).map(s=><div key={s.at} className="listRow"><BadgeIcon icon={s.mode==='break'?Coffee:Goal} color={s.mode==='break'?'peach':'iris'}/><div className="grow"><h3>{s.mode==='focus'?'Focus session':'Break'}</h3><p>{when(s.at,settings.use24Hour)}</p></div><strong>{duration(s.seconds)}</strong></div>)}
    </section>
   </div>
 </>
}
