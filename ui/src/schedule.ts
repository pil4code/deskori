import type {Reminder} from './types'
import {due} from './format'

/** When a reminder comes up from one day to another, both included. Repeats keep their time of day, also when clocks change. */
export function occurrences(r:Reminder,from:Date,to:Date):Date[]{
 if(r.done)return []
 const next=new Date(due(r)),end=new Date(to.getFullYear(),to.getMonth(),to.getDate()+1),list:Date[]=[]
 if(next>=from&&next<end)list.push(next)
 if(r.repeat==='none')return list
 // A snooze moves only the next one. The routine itself goes on from its own time.
 const base=new Date(r.due),after=Math.max(+next,+base)
 const first=new Date(Math.max(+from,+base))
 for(let d=new Date(first.getFullYear(),first.getMonth(),first.getDate(),base.getHours(),base.getMinutes());d<end;d=new Date(d.getFullYear(),d.getMonth(),d.getDate()+1,base.getHours(),base.getMinutes())){
   if(+d<=after||d<from)continue
   const day=d.getDay()
   if(r.repeat==='daily'||r.repeat==='weekdays'&&day>0&&day<6||r.repeat==='weekly'&&day===base.getDay())list.push(d)
 }
 return list
}
/** Whole weeks that cover a month, Monday first. */
export function monthDays(year:number,month:number):Date[]{
 const lead=(new Date(year,month,1).getDay()+6)%7,count=new Date(year,month+1,0).getDate()
 return Array.from({length:Math.ceil((lead+count)/7)*7},(_,i)=>new Date(year,month,i-lead+1))
}
