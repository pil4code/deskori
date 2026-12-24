import type {Habit} from './types'
/** Dates here are plain yyyy-MM-dd texts, so clock changes and time zones cannot shift a day. */
export const shift=(day:string,by:number)=>{const [y,m,d]=day.split('-').map(Number);return new Date(Date.UTC(y,m-1,d+by)).toISOString().slice(0,10)}
export const weekday=(day:string)=>{const [y,m,d]=day.split('-').map(Number);return new Date(Date.UTC(y,m-1,d)).getUTCDay()}
export const planOn=(h:Habit,day:string)=>{for(let i=h.plans.length-1;i>0;i--)if(h.plans[i].from<=day)return h.plans[i];return h.plans[0]}
export const countOn=(h:Habit,day:string)=>h.log[day]??0
export const doneOn=(h:Habit,day:string)=>countOn(h,day)>=planOn(h,day).target
export const plannedOn=(h:Habit,day:string)=>planOn(h,day).days.includes(weekday(day))
/** The first day that counts. Days filled in before the habit was made count too. */
export const firstDay=(h:Habit)=>Object.keys(h.log).reduce((a,b)=>a<b?a:b,h.plans[0].from)

export type HabitStats={streak:number;best:number;rate:number|null}
/** Days off never break a streak, and neither does today while it is still open. "rate" covers the last 30 days. */
export function stats(h:Habit,today:string):HabitStats{
 let run=0,best=0,done=0,planned=0
 const recent=shift(today,-29)
 for(let day=firstDay(h);day<=today;day=shift(day,1)){
   const ok=doneOn(h,day),due=plannedOn(h,day)
   if(ok)best=Math.max(best,++run)
   else if(due&&day!==today)run=0
   if(due&&day>=recent&&(ok||day!==today)){planned++;if(ok)done++}
 }
 return {streak:run,best,rate:planned?Math.round(done/planned*100):null}
}
export type Cell={day:string;state:'before'|'off'|'open'|'part'|'done';share:number}
/** Whole weeks from Monday to Sunday, the last one holding today. Days still to come are left out. */
export function heatmap(h:Habit,today:string,weeks=17):Cell[][]{
 const first=firstDay(h),monday=shift(today,-(weekday(today)+6)%7)
 return Array.from({length:weeks},(_,w)=>Array.from({length:7},(_,d)=>shift(monday,(w-weeks+1)*7+d)).filter(day=>day<=today).map(day=>{
   const share=Math.min(1,countOn(h,day)/planOn(h,day).target)
   return {day,share,state:share===1?'done':share?'part':day<first?'before':plannedOn(h,day)?'open':'off'}
 }))
}
