import {useLayoutEffect,useMemo,useRef,useState} from 'react'
import {ChevronLeft,ChevronRight,CalendarDays,Plus,Repeat2} from 'lucide-react'
import {pop,useHub} from './bridge'
import {dateKey,time} from './format'
import {monthDays,occurrences} from './schedule'
import {Button,Empty,IconButton,PanelTitle} from './shared'
import type {Reminder} from './types'
import './calendar.css'

const names=['Mon','Tue','Wed','Thu','Fri','Sat','Sun']
export function CalendarView(){
 const {state:{reminders,settings:{use24Hour}}}=useHub()
 const [chosen,choose]=useState(()=>{const n=new Date();return new Date(n.getFullYear(),n.getMonth(),n.getDate())})
 const grid=useRef<HTMLDivElement>(null)
 const month=chosen.getMonth(),year=chosen.getFullYear(),today=dateKey(new Date())
 // New PC readings redraw the page every few seconds. The month is only worked out again when it or a reminder changes.
 const {days,byDay}=useMemo(()=>{
   const days=monthDays(year,month),byDay=new Map<string,{item:Reminder;at:Date}[]>()
   for(const item of reminders)for(const at of occurrences(item,days[0],days.at(-1)!)){const k=dateKey(at),list=byDay.get(k);if(list)list.push({item,at});else byDay.set(k,[{item,at}])}
   for(const list of byDay.values())list.sort((a,b)=>+a.at-+b.at)
   return {days,byDay}
 },[reminders,year,month])
 const key=dateKey(chosen),list=byDay.get(key)??[]
 // The same day in another month, or its last day when that month is shorter.
 const inMonth=(by:number)=>new Date(year,month+by,Math.min(chosen.getDate(),new Date(year,month+by+1,0).getDate()))
 const turn=(by:number)=>choose(inMonth(by))
 // Focus moves together with the redraw, so quick key presses are not lost.
 const follow=useRef(false)
 useLayoutEffect(()=>{if(follow.current){follow.current=false;grid.current?.querySelector<HTMLElement>('[tabindex="0"]')?.focus()}},[chosen])
 function move(d:Date){follow.current=true;choose(d)}
 function add(){
   const now=new Date(),d=new Date(year,month,chosen.getDate(),9)
   if(d<=now){d.setHours(now.getHours()+1,0,0,0);if(d.getDate()!==chosen.getDate())d.setHours(-1,59)} // late in the evening, still today
   pop({kind:'reminder',due:d>now?d:undefined})
 }
 return <div className="calendarColumns">
  <section className="panel">
   <PanelTitle title={chosen.toLocaleDateString('en-US',{month:'long',year:'numeric'})} icon={CalendarDays}>
    {key!==today&&<Button small tone="quiet" onClick={()=>choose(new Date(new Date().setHours(0,0,0,0)))}>Today</Button>}
    <IconButton icon={ChevronLeft} label="Previous month" onClick={()=>turn(-1)}/><IconButton icon={ChevronRight} label="Next month" onClick={()=>turn(1)}/></PanelTitle>
   <div className="monthGrid" ref={grid} role="group" aria-label="Days" onKeyDown={e=>{
     const step={ArrowLeft:-1,ArrowRight:1,ArrowUp:-7,ArrowDown:7}[e.key]
     // Page keys change the month, Home and End go to Monday and Sunday of the week.
     const weekday=(chosen.getDay()+6)%7,by=step??(e.key==='Home'?-weekday:e.key==='End'?6-weekday:null)
     if(by!==null){e.preventDefault();move(new Date(year,month,chosen.getDate()+by))}
     else if(e.key==='PageUp'||e.key==='PageDown'){e.preventDefault();move(inMonth(e.key==='PageUp'?-1:1))}}}>
    {names.map(n=><span className="weekday" key={n} aria-hidden="true">{n}</span>)}
    {days.map(d=>{const k=dateKey(d),items=byDay.get(k)??[]
      return <button type="button" key={k} tabIndex={k===key?0:-1} aria-pressed={k===key} aria-current={k===today?'date':undefined} className={d.getMonth()===month?'':'outside'}
        aria-label={d.toLocaleDateString('en-US',{weekday:'long',month:'long',day:'numeric'})+(items.length?', '+items.length+(items.length===1?' reminder':' reminders'):'')} onClick={()=>choose(d)}>
        <span className="dayNumber">{d.getDate()}</span><span className="dayItems">{items.slice(0,2).map(({item},i)=><small className="ellipsis" key={i}>{item.title}</small>)}{items.length>2&&<em>+{items.length-2}</em>}</span></button>})}
   </div>
  </section>
  <section className="panel dayPanel">
   <PanelTitle title={key===today?'Today':chosen.toLocaleDateString('en-US',{weekday:'long',month:'short',day:'numeric'})}><IconButton icon={Plus} label="Add reminder on this day" className="plus" disabled={key<today} onClick={add}/></PanelTitle>
   {list.length?list.map(({item,at},i)=><div className="listRow" key={item.id+i}><button className="itemTitle grow" title={item.title} onClick={()=>pop({kind:'reminder',item})}><h3 className="ellipsis">{item.title}</h3><p>{time(at,use24Hour)}{item.repeat!=='none'&&<Repeat2 size={13}/>}</p></button></div>):
    <Empty compact icon={CalendarDays} title={key<today?'Nothing here':'A free day'}/>}
  </section>
 </div>
}
