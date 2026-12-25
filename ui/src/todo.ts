import {dateKey} from './format'
import {months,parseReminder} from './smart'
import {shift,weekday} from './streaks'
import type {Interval,Todo} from './types'

export const intervals:Record<Interval,string>={none:'Does not repeat',daily:'Every day',weekdays:'Weekdays',weekly:'Every week',monthly:'Every month'}
const names=['sunday','monday','tuesday','wednesday','thursday','friday','saturday']
const cap=(text:string)=>text&&text[0].toUpperCase()+text.slice(1)
/** "#side-project" finds the list "Side project". */
const plain=(text:string)=>text.toLowerCase().replace(/[\s_-]+/g,'')
export const listsOf=(items:Todo[])=>[...new Set(items.filter(t=>!t.done&&t.list).map(t=>t.list))].sort((a,b)=>a.localeCompare(b))
/** Weekdays only begin on a weekday. */
export const workday=(day:string)=>{while([0,6].includes(weekday(day)))day=shift(day,1);return day}
const date=(day:string,style:Intl.DateTimeFormatOptions)=>new Date(day+'T12:00:00Z').toLocaleDateString('en-US',{...style,timeZone:'UTC'})
export function dayName(day:string,today:string){
 if(day===today)return 'Today'
 if(day===shift(today,1))return 'Tomorrow'
 if(day===shift(today,-1))return 'Yesterday'
 if(day>today&&day<shift(today,7))return date(day,{weekday:'long'})
 return date(day,{month:'short',day:'numeric',year:day.slice(0,4)===today.slice(0,4)?undefined:'numeric'})
}
/** For headings: "Friday, Sep 11". */
export const fullDay=(day:string,today:string)=>{
 const text=date(day,{weekday:'long',month:'short',day:'numeric',year:day.slice(0,4)===today.slice(0,4)?undefined:'numeric'})
 return day===shift(today,1)?'Tomorrow, '+text.split(', ').slice(1).join(', '):text
}
export const isLate=(t:Todo,today:string)=>!t.done&&!!t.due&&t.due<today
/** Overdue, due today, or chosen by hand. A choice stays until the task is done. */
export const forToday=(t:Todo,today:string)=>!t.done&&(!!t.due&&t.due<=today||!!t.planned&&t.planned<=today)

export type TypedTask={title:string;due:string;important:boolean;list:string;repeat:Interval;timed:{title:string;due:Date}|null}
const real=(y:number,m:number,d:number)=>{const t=new Date(Date.UTC(y,m,d));return t.getUTCMonth()===m&&t.getUTCDate()===d?t.toISOString().slice(0,10):''}
const monthAt=(name:string)=>['jan','feb','mar','apr','may','jun','jul','aug','sep','oct','nov','dec'].indexOf(name.slice(0,3).toLowerCase())
/** Reads "5 March", "Mar 5 2027", "2026-03-05" and "the 31st", which the reminder words do not cover. */
function namedDate(rest:string,today:string):{day:string;rest:string}|null{
 const year=+today.slice(0,4),on='\\s(?:on |by |due )*(?:the )?'
 const cut=(m:RegExpExecArray,day:string)=>day?{day,rest:rest.slice(0,m.index)+' '+rest.slice(m.index+m[0].length)}:null
 const iso=new RegExp(on+'(\\d{4})-(\\d\\d)-(\\d\\d)(?=\\s)','i').exec(rest)
 if(iso)return cut(iso,real(+iso[1],+iso[2]-1,+iso[3]))
 const first=new RegExp(on+`(\\d{1,2})(?:st|nd|rd|th)?(?: of)? (${months})(?: (\\d{4}))?(?=\\s)`,'i').exec(rest)
 const second=first?null:new RegExp(on+`(${months}) (\\d{1,2})(?:st|nd|rd|th)?(?: (\\d{4}))?(?=\\s)`,'i').exec(rest)
 const m=first??second
 if(m){
   const month=monthAt(first?m[2]:m[1]),d=+(first?m[1]:m[2])
   if(m[3])return cut(m,real(+m[3],month,d))
   // A day that has passed is meant for next year. 29 February waits for its year.
   for(let y=year;y<year+9;y++){const day=real(y,month,d);if(day>=today)return cut(m,day)}
   return null
 }
 const only=/\s(?:on |by |due )*the (\d{1,2})(?:st|nd|rd|th)(?=\s)/i.exec(rest)
 // Months without that day are skipped.
 if(only)for(let i=+today.slice(5,7)-1,end=i+12;i<end;i++){const day=real(year+Math.floor(i/12),i%12,+only[1]);if(day>=today)return cut(only,day)}
 return null
}
/** Understands "pay rent friday ! #home every month". What it cannot read stays in the title. Null while there is no title. */
export function parseTask(text:string,lists:string[]=[],now=new Date()):TypedTask|null{
 const today=dateKey(now)
 let rest=' '+text.trim().replace(/\s+/g,' ')+' ',repeat:Interval='none',due='',timed:TypedTask['timed']=null
 const take=(pattern:RegExp)=>{const m=pattern.exec(rest);if(m)rest=rest.slice(0,m.index)+' '+rest.slice(m.index+m[0].length).trimStart();return m}
 const important=!!(take(/\s!{1,3}(?=\s)/)??take(/^\s!{1,3}(?=[^\s!])/))
 const tag=take(/\s#(\p{L}[\p{L}\p{M}\p{N}_-]{0,39})(?=[\s,.;:!?])/u)?.[1]
 const list=tag?lists.find(l=>plain(l)===plain(tag))??cap(tag):''
 const every=(take(/\severy (day|weekday|week|month|sunday|monday|tuesday|wednesday|thursday|friday|saturday)(?=\s)/i)??take(/\s(daily|weekly|monthly)(?=\s*$)/i))?.[1].toLowerCase()
 if(every){
   repeat=every==='day'||every==='daily'?'daily':every==='weekday'?'weekdays':every.startsWith('month')?'monthly':'weekly'
   if(names.includes(every))due=shift(today,(names.indexOf(every)-weekday(today)+7)%7)
 }
 const named=due?null:namedDate(rest,today)
 if(named){due=named.day;rest=named.rest}
 if(!due){
   const spoken=rest.replace(/\s(?:due |by |until )+(?=(?:today|tonight|tomorrow|next|this|sunday|monday|tuesday|wednesday|thursday|friday|saturday)\s)/i,' ')
   // Counted from midnight, so "today" is still today in the evening.
   const day=parseReminder(spoken,new Date(now.getFullYear(),now.getMonth(),now.getDate()))
   if(day){
     const exact=day.exact?parseReminder(spoken,now):null
     due=dateKey(exact?.due??day.due);timed=exact&&{title:exact.title,due:exact.due}
     // Tasks have no time, so it stays readable in the title.
     const phrase=day.exact?/\s(?:at )?(\d{1,2}(?::\d\d)?\s?[ap]\.?m\.?|\d{1,2}:\d\d|noon|(?<=at )\d{1,2})(?=[\s,.!?])/i.exec(spoken)?.[1]:''
     rest=day.title+(phrase?' at '+phrase:'')
   }
 }
 if(repeat!=='none')due=repeat==='weekdays'?workday(due||today):due||today
 const title=cap(rest.replace(/\s+/g,' ').trim().replace(/[,;:]+$/,''))
 return title?{title,due,important,list,repeat,timed}:null
}
