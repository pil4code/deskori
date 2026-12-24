import type {Clock,Reminder,Sample} from './types'
export function bytes(n:number, decimals=1, base=1024){
  const level=n<=0?0:Math.min(Math.floor(Math.log(n)/Math.log(base)),4)
  return [Number((Math.max(0,n)/base**level).toFixed(level?decimals:0)).toString(), ['B','KB','MB','GB','TB'][level]]
}
export const capacity=(n:number,d=1)=>bytes(n,d).join(' ')
export const rate=(n:number)=>bytes(n,1,1000).join(' ')+'/s'
export const pct=(s:Sample)=>s.ram?100*(s.ram-s.available)/s.ram:0
export const pad=(n:number)=>String(n).padStart(2,'0')
export const duration=(seconds:number)=>{
 const h=Math.floor(seconds/3600),m=Math.floor((seconds%3600)/60)
 return h ? h+'h '+m+'m' : m+' min'
}
export const uptime=(seconds:number)=>seconds>=86400 ? Math.floor(seconds/86400)+'d '+Math.floor(seconds%86400/3600)+'h' : duration(seconds)
export const countdown=(s:number)=>pad(Math.floor(s/60))+':'+pad(s%60)
export function remaining(clock:Clock|null,minutes:number,now:number) {
  if(!clock)return minutes*60
  return clock.end?Math.max(0,Math.ceil((Date.parse(clock.end)-now)/1000)):clock.remaining
}
export const dateKey=(t:Date)=>[t.getFullYear(),pad(t.getMonth()+1),pad(t.getDate())].join('-')
export const timeKey=(t:Date)=>pad(t.getHours())+':'+pad(t.getMinutes())
export const time=(v:string|number|Date,use24Hour:boolean)=>new Date(v).toLocaleTimeString('en-US',{hour:use24Hour?'2-digit':'numeric',minute:'2-digit',hour12:!use24Hour})
export function when(value:string|number,use24Hour:boolean) {
 const d=new Date(value),today=new Date(),tomorrow=new Date()
 tomorrow.setDate(today.getDate()+1)
 const day=dateKey(d)===dateKey(today)?'Today':dateKey(d)===dateKey(tomorrow)?'Tomorrow':
   d.toLocaleDateString('en-US',{month:'short',day:'numeric',year:d.getFullYear()!==today.getFullYear()?'numeric':undefined})
 return day+' · '+time(d,use24Hour)
}
export const due=(r:Reminder)=>r.snoozeUntil && (r.fired||Date.parse(r.snoozeUntil)<Date.parse(r.due))?r.snoozeUntil:r.due
export const sorted=(items:Reminder[])=>[...items].sort((a,b)=>Number(a.done)-Number(b.done)||Date.parse(due(a))-Date.parse(due(b)))
export const trimModel=(name:string)=>name.replace(/\(R\)|\(TM\)|®|™/ig,'').replace(/\s+/g,' ').replace(/( Processor| with Radeon Graphics| \d+-Core| @ .*)/ig,'').trim()

/** Reads "17:30", "5:30 pm", "5pm" or "0930" and returns HH:mm, or null. */
export function readTime(text:string,use24Hour=true):string|null{
 const m=/^\s*(\d{1,2})(?:[:.]?(\d\d))?\s*(?:([ap])\.?m?\.?)?\s*$/i.exec(text)
 if(!m||!m[2]&&!m[3])return null
 let hour=+m[1]
 const minute=+(m[2]??0),half=m[3]?.toLowerCase()
 if(minute>59||hour>(half?12:23)||half&&!hour)return null
 if(!use24Hour&&!half&&hour>=1&&hour<=12)return null // morning or evening? Ask instead of guessing.
 if(half)hour=hour%12+(half==='p'?12:0)
 return String(hour).padStart(2,'0')+':'+String(minute).padStart(2,'0')
}
/** 1:02:03.45 for people. The hundredths are cut, never rounded up. */
export function lapTime(ms:number){
 const s=Math.floor(ms/1000),h=Math.floor(s/3600)
 return (h?h+':'+pad(Math.floor(s%3600/60)):String(Math.floor(s/60)).padStart(2,'0'))+':'+pad(s%60)+'.'+pad(Math.floor(ms%1000/10))
}
/** Time of each lap, and which were the fastest and slowest. Nothing is marked while all are equal. */
export function lapList(ends:number[]){
 const times=ends.map((end,i)=>end-(ends[i-1]??0)),fast=Math.min(...times),slow=Math.max(...times)
 return times.map((ms,i)=>({n:i+1,ms,end:ends[i],mark:fast===slow?'':ms===fast?'Fastest':ms===slow?'Slowest':''}))
}
