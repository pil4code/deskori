/** Small text helpers for search: sums and typed reminders. No code is ever evaluated. */
export function calculate(text:string):number|null{
 const source=text.toLowerCase().replace(/(\d+(?:\.\d+)?)\s*% of\s*/g,'($1/100)*').replace(/[×x]/g,'*').replace(/÷/g,'/').replace(/,(?=\d{3}(?:\D|$))/g,'').replace(/\s+/g,'')
 if(source.length>80||!/^[-\d.()+*/^%]+$/.test(source)||!/\d.*[-+*/^%].*\d|\d%/.test(source))return null
 let i=0,depth=0
 const fail=()=>{throw new Error('Not a sum')}
 function atom():number{
   if(source[i]==='('){
     if(++depth>20)fail()
     i++;const v=sum();if(source[i++]!==')')fail();depth--;return percent(v)
   }
   const m=/^(?:\d+\.?\d*|\.\d+)/.exec(source.slice(i))
   if(!m)return fail() as never
   i+=m[0].length
   return percent(+m[0])
 }
 function percent(v:number){if(source[i]==='%'&&!/[\d(.]/.test(source[i+1]??'')){i++;return v/100}return v}
 function power():number{const base=atom();if(source[i]==='^'){i++;return Math.pow(base,signed())}return base}
 function signed():number{if(source[i]==='-'){i++;return -signed()}if(source[i]==='+'){i++;return signed()}return power()}
 function product():number{
   let v=signed()
   for(;;){const op=source[i];if(op==='*'){i++;v*=signed()}else if(op==='/'){i++;v/=signed()}else if(op==='%'){i++;v%=signed()}else return v}
 }
 function sum():number{
   let v=product()
   for(;;){const op=source[i];if(op==='+'){i++;v+=product()}else if(op==='-'){i++;v-=product()}else return v}
 }
 try{const v=sum();return i===source.length&&Number.isFinite(v)?+v.toPrecision(12):null}catch{return null}
}

const weekdays=['sunday','monday','tuesday','wednesday','thursday','friday','saturday']
/** Finds a time in text such as "call Sam tomorrow at 5pm". Returns null without both a time and a title. */
export function parseReminder(text:string,now=new Date()):{title:string;due:Date}|null{
 let rest=' '+text.trim().replace(/^remind me(?: to)?\s+/i,'')+' '
 let due:Date|null=null,day=false,clock=false
 const take=(pattern:RegExp)=>{const m=pattern.exec(rest);if(m)rest=rest.replace(m[0],' ');return m}
 const relative=take(/\sin (\d{1,4}|an?) (minutes?|mins?|hours?|hrs?|days?|weeks?)(?=\s)/i)
 if(relative){
   const n=/^an?$/i.test(relative[1])?1:+relative[1],unit=relative[2].toLowerCase()
   if(!n)return null
   due=new Date(now)
   if(unit[0]==='m')due.setMinutes(due.getMinutes()+n)
   else if(unit[0]==='h')due.setHours(due.getHours()+n)
   else {due.setDate(due.getDate()+n*(unit[0]==='w'?7:1));day=true}
   due.setSeconds(0,0)
 }else{
   const named=take(/\s(?:on |next )?(today|tonight|tomorrow|sunday|monday|tuesday|wednesday|thursday|friday|saturday)(?=\s)/i)?.[1].toLowerCase()
   if(named){
     due=new Date(now);day=true
     if(named==='tomorrow')due.setDate(due.getDate()+1)
     else if(weekdays.includes(named))due.setDate(due.getDate()+((weekdays.indexOf(named)-now.getDay()+7)%7||7))
     due.setHours(named==='tonight'?20:9,0,0,0)
   }
 }
 if(!relative||day){
   const m=take(/\s(?:at )?(\d{1,2})(?::(\d\d))?\s?(am|pm)(?=\s)/i)??take(/\s(?:at )?(\d{1,2}):(\d\d)()(?=\s)/i)??take(/\sat (\d{1,2})()()(?=\s)/i)
   if(m){
     let hour=+m[1];const minute=+(m[2]||0),half=m[3]?.toLowerCase()
     if(hour>(half?12:23)||minute>59||half&&!hour)return null
     if(half)hour=hour%12+(half==='pm'?12:0)
     due??=new Date(now);due.setHours(hour,minute,0,0);clock=true
     if(!day&&due<=now)due.setDate(due.getDate()+1)
   }
 }
 const title=rest.replace(/\s+/g,' ').trim()
 if(!due||!title||title.length>160||due<=now||!(relative||day||clock))return null
 return {title:title[0].toUpperCase()+title.slice(1),due}
}
