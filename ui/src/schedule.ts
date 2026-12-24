import type {Reminder} from './types'
import {due} from './format'

/** A time on a day, or the first minute after it when clocks skip it in spring, as Windows does it. */
function on(day:Date,hour:number,minute:number){
 for(let extra=0;;extra++){
   const wall=hour*60+minute+extra,d=new Date(day.getFullYear(),day.getMonth(),day.getDate(),0,wall)
   if(extra>180||d.getHours()*60+d.getMinutes()===wall%1440)return d
 }
}
/** When a reminder comes up from one day to another, both included. Repeats keep their time of day, also when clocks change. */
export function occurrences(r:Reminder,from:Date,to:Date):Date[]{
 if(r.done)return []
 const next=new Date(due(r)),end=new Date(to.getFullYear(),to.getMonth(),to.getDate()+1),list:Date[]=[]
 const put=(d:Date)=>{if(d>=from&&d<end)list.push(d)}
 put(next)
 if(r.repeat==='none')return list
 // A snooze comes on top. The routine itself goes on from its own time.
 const base=new Date(r.due),own=/^(\d\d):(\d\d)/.exec(r.at??''),hour=own?+own[1]:base.getHours(),minute=own?+own[2]:base.getMinutes()
 if(!r.fired&&base>next)put(base)
 const first=new Date(Math.max(+from,+new Date(base.getFullYear(),base.getMonth(),base.getDate()+1)))
 for(let day=new Date(first.getFullYear(),first.getMonth(),first.getDate());day<end;day=new Date(day.getFullYear(),day.getMonth(),day.getDate()+1)){
   const week=day.getDay()
   if(r.repeat==='daily'||r.repeat==='weekdays'&&week>0&&week<6||r.repeat==='weekly'&&week===base.getDay())put(on(day,hour,minute))
 }
 return list
}
/** Whole weeks that cover a month, Monday first. */
export function monthDays(year:number,month:number):Date[]{
 const lead=(new Date(year,month,1).getDay()+6)%7,count=new Date(year,month+1,0).getDate()
 return Array.from({length:Math.ceil((lead+count)/7)*7},(_,i)=>new Date(year,month,i-lead+1))
}
