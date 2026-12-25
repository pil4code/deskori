/** Small text helpers for search: sums and typed reminders. No code is ever evaluated. */
export function calculate(text:string):number|null{
 const trimmed=text.trim()
 // Dates and phone numbers look like subtraction or division but are not.
 if(/^\d{4}-\d{1,2}-\d{1,2}$|^\d{1,2}[/-]\d{1,2}[/-]\d{2,4}$|^\d{3}-\d{4}$|^0\d+[-/]\d|^\d+(-\d+){2,}$/.test(trimmed)||trimmed.includes('@'))return null
 // "@" stands for "% of", which belongs together before any other operator.
 const source=trimmed.toLowerCase().replace(/%\s*of\s*/g,'@').replace(/[×x]/g,'*').replace(/÷/g,'/').replace(/,(?=\d{3}(?:\D|$))/g,'').replace(/\s+/g,'')
 if(source.length>80||!/^[-\d.()+*/^%@]+$/.test(source)||!/\d.*[-+*/^%@].*\d|\d%/.test(source))return null
 let i=0,depth=0
 const fail=():never=>{throw new Error('Not a sum')}
 function atom():number{
   if(source[i]==='('){
     if(++depth>20)fail()
     i++;const v=sum();if(source[i++]!==')')fail();depth--;return percent(v)
   }
   const m=/^(?:\d+\.?\d*|\.\d+)/.exec(source.slice(i))??fail()
   i+=m[0].length
   if(source[i]==='@'){i++;return +m[0]/100*signed()}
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
   for(;;){
     const op=source[i];if(op!=='+'&&op!=='-')return v
     i++
     // Like a pocket calculator: 200 - 15% takes 15% off 200.
     const share=/^(\d+\.?\d*|\.\d+)%(?=[-+)]|$)/.exec(source.slice(i))
     let next:number
     if(share){i+=share[0].length;next=v*+share[1]/100}else next=product()
     v=op==='+'?v+next:v-next
   }
 }
 try{
   const v=sum()
   if(i!==source.length||!Number.isFinite(v)||Math.abs(v)>Number.MAX_SAFE_INTEGER)return null
   return +v.toPrecision(15)
 }catch{return null}
}

const weekdays=['sunday','monday','tuesday','wednesday','thursday','friday','saturday']
export const months='jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?'
// A time phrase that was not understood. Better no reminder than one at the wrong time.
const unclear=new RegExp(`\\b(every|each|daily|weekly|monthly|midnight|noon|morning|tmrw|tmr|tmw|(sun|mon|tues?|wed(nes)?|thu(rs?)?|fri|sat(ur)?)(day)?s?|\\d{1,2}(st|nd|rd|th)|o'?clock|half past|quarter)\\b|\\bnext (week|month|year)\\b|\\b(\\d{1,2}(st|nd|rd|th)?( of)? (${months})|(${months}) \\d{1,2})\\b|\\b\\d{1,2}[/.]\\d{1,2}\\b|\\b\\d{4}-\\d|\\b\\d{1,2}:\\d\\d\\b|\\b(an?|\\d+) (minutes?|mins?|hours?|hrs?|days?|weeks?|months?|years?)\\b|\\b(one|two|three|four|five|six|seven|eight|nine|ten|twelve|fifteen|twenty|thirty|few|couple of) (minutes?|mins?|hours?|hrs?|days?|weeks?|months?)\\b|\\bin the (afternoon|evening)\\b|\\bat night\\b|\\b(and a half|today|tonight|tomorrow|am|pm)\\b|\\bat \\d`,'i')
export type TypedReminder={title:string;due:Date;exact:boolean}
/** Finds a time in text such as "call Sam tomorrow at 5pm". "exact" is false when only a day was named. */
export function parseReminder(text:string,now=new Date()):TypedReminder|null{
 let rest=' '+text.trim().replace(/^remind me(?: to)?\s+/i,'').replace(/\b([ap])\.m\.?(?=[\s,!?;]|$)/gi,'$1m').replace(/([,.!?;:]+)(?=\s|$)/g,' $1')+' '
 let due:Date|null=null,day=false,exact=false,part=''
 const take=(pattern:RegExp)=>{const m=pattern.exec(rest);if(m)rest=rest.replace(m[0],' ');return m}
 const half=take(/\sin half an hour(?=\s)/i)
 const long=half?null:take(/\sin (\d{1,4}(?:\.5)?|an?) (minutes?|mins?|hours?|hrs?|days?|weeks?)( and a half)?(?:(?: and)? (\d{1,2}) (minutes?|mins?))?(?=\s)/i)
 if(half||long){
   const unit=long?.[2][0].toLowerCase()??'m'
   const n=half?30:(/^an?$/i.test(long![1])?1:+long![1])+(long![3]?.5:0)
   if(!n||(unit==='d'||unit==='w')&&(n%1||long?.[4]))return null
   due=new Date(now)
   if(unit==='d'||unit==='w'){due.setDate(due.getDate()+n*(unit==='w'?7:1));day=true}
   else{due=new Date(+now+(unit==='h'?n*60:n)*60000+(+(long?.[4]??0))*60000);exact=true}
   due.setSeconds(0,0)
 }else{
   const named=take(/\s(?:on |next |this )?(the day after tomorrow|day after tomorrow|today|tonight|tomorrow|sunday|monday|tuesday|wednesday|thursday|friday|saturday)(?=\s)/i)?.[1].toLowerCase()
   if(named){
     due=new Date(now);day=true
     if(named.endsWith('after tomorrow'))due.setDate(due.getDate()+2)
     else if(named==='tomorrow')due.setDate(due.getDate()+1)
     else if(weekdays.includes(named))due.setDate(due.getDate()+((weekdays.indexOf(named)-now.getDay()+7)%7||7))
     if(named==='tonight')part='night'
     due.setHours(named==='tonight'?20:9,0,0,0)
     const spoken=take(/\s(?:in the )?(morning|afternoon|evening|night)(?=\s)/i)
     if(spoken){part=spoken[1].toLowerCase();due.setHours({morning:9,afternoon:15,evening:19,night:20}[part]!,0,0,0)}
   }
 }
 if(!exact){
   // "At 6 in the morning" or "at 9 at night", with or without a day.
   const spoken=part?null:take(/\s(?:in the (morning|afternoon|evening)|at (night))(?=\s)/i)
   if(spoken)part=(spoken[1]??spoken[2]).toLowerCase()
   const m=take(/\s(?:at )?(noon)()()(?=\s)/i)??take(/\s(?:at )?(\d{1,2})(?::(\d\d))?\s?(am|pm)(?=\s)/i)??take(/\s(?:at )?(\d{1,2}):(\d\d)()(?=\s)/i)??take(/\sat (\d{1,2})()()(?=\s)/i)
   if(m){
     let hour=/noon/i.test(m[1])?12:+m[1]
     const minute=+(m[2]||0),suffix=m[3]?.toLowerCase()
     if(hour>(suffix?12:23)||minute>59||suffix&&!hour)return null
     // Nobody agrees which day "tonight at 1" is.
     if(part==='night'&&(hour<6||hour===12||suffix==='am'))return null
     if(suffix)hour=hour%12+(suffix==='pm'?12:0)
     else if(part&&part!=='morning'&&hour===12&&part!=='afternoon')return null
     // "At 5" means the afternoon to nearly everyone. "05:00" stays early.
     else if(part!=='morning'&&!m[1].startsWith('0')&&(hour>=1&&hour<=7||part&&hour<12))hour+=12
     due??=new Date(now);due.setHours(hour,minute,0,0);exact=true
     if(due<=now&&!suffix&&part!=='morning'&&!m[1].startsWith('0')&&hour<12&&due.toDateString()===now.toDateString())due.setHours(hour+12)
     if(!day&&due<=now)due.setDate(due.getDate()+1)
   }
 }
 const title=rest.replace(/\s+/g,' ').replace(/ (?=[,.!?;:])/g,'').replace(/([,;:])[,.;:]+/g,'$1').replace(/^[\s,.;:]+|[\s,.;:]+$/g,'')
 if(!due||!title||title.length>160||due<=now||!day&&!exact||unclear.test(title))return null
 return {title:title[0].toUpperCase()+title.slice(1),due,exact}
}

const units:Record<string,[kind:string,size:number,label:string]>={}
// Sizes are in metres, kilograms, litres, metres per second and seconds.
for(const [kind,size,label,names] of [
 ['length',.001,'mm','mm millimeter millimeters millimetre millimetres'],['length',.01,'cm','cm centimeter centimeters centimetre centimetres'],['length',1,'m','m meter meters metre metres'],['length',1000,'km','km kilometer kilometers kilometre kilometres'],
 ['length',.0254,'in','in inch inches "'],['length',.3048,'ft','ft foot feet'],['length',.9144,'yd','yd yard yards'],['length',1609.344,'mi','mi mile miles'],
 ['weight',.001,'g','g gram grams'],['weight',1,'kg','kg kilo kilos kilogram kilograms'],['weight',.028349523125,'oz','oz ounce ounces'],['weight',.45359237,'lb','lb lbs pound pounds'],
 ['volume',.001,'ml','ml milliliter milliliters millilitre millilitres'],['volume',1,'l','l liter liters litre litres'],['volume',3.785411784,'US gal','gal gallon gallons'],['volume',.2365882365,'US cups','cup cups'],
 ['speed',1/3.6,'km/h','km/h kmh kph'],['speed',.44704,'mph','mph'],['speed',1,'m/s','m/s'],
 ['time',1,'s','s sec second seconds'],['time',60,'min','min mins minute minutes'],['time',3600,'h','h hr hrs hour hours'],['time',86400,'days','day days'],['time',604800,'weeks','week weeks'],
 ['heat',0,'°C','c °c celsius'],['heat',1,'°F','f °f fahrenheit']
] as [string,number,string,string][])for(const name of names.split(' '))units[name]=[kind,size,label]
/** "10 km in miles". Returns null when the text is anything else. */
export function convert(text:string):{value:number;label:string}|null{
 const m=/^(-?(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?|-?\.\d+)\s*([a-z°/"]+)\s+(?:in|to|as)\s+([a-z°/"]+)$/i.exec(text.trim())
 if(!m)return null
 const from=Object.hasOwn(units,m[2].toLowerCase())?units[m[2].toLowerCase()]:null,to=Object.hasOwn(units,m[3].toLowerCase())?units[m[3].toLowerCase()]:null,n=+m[1].replace(/,/g,'')
 if(!from||!to||from[0]!==to[0]||n<0&&from[0]!=='heat')return null
 const value=from[0]==='heat'?from[1]===to[1]?n:to[1]?n*9/5+32:(n-32)*5/9:n*from[1]/to[1]
 return Number.isFinite(value)?{value:+value.toPrecision(12),label:Math.abs(value)===1?to[2].replace(/(day|week|cup)s$/,'$1'):to[2]}:null
}

const hms=/(half an hour|(?:\d{1,5}(?:\.\d{1,2})?\s*|an?\s+)(?:hours?|hrs?|h|minutes?|mins?|m|seconds?|secs?|s)(?![a-z])(?: and a half(?![a-z]))?(?:\s*(?:,|and\s)?\s*\d{1,5}\s*(?:hours?|hrs?|h|minutes?|mins?|m|seconds?|secs?|s)(?![a-z])){0,2})/i
/** Reads "10", "1:30", "90 sec" or "1 h 20 min" and returns seconds, or null. A number alone means minutes. */
export function readLength(text:string):number|null{
 const t=text.trim().toLowerCase()
 let total=0
 const parts=/^(?:(\d{1,2}):)?(\d{1,3}):(\d\d)$/.exec(t)
 if(parts){if(+parts[3]>59||parts[1]&&+parts[2]>59)return null;total=+(parts[1]??0)*3600+ +parts[2]*60+ +parts[3]}
 else if(/^\d{1,4}(\.\d{1,2})?$/.test(t))total=+t*60
 else if(hms.exec(t)?.[0]!==t)return null
 else if(t==='half an hour')total=1800
 else{
   let smallest=Infinity
   for(const [,n,unit,half] of t.matchAll(/(\d+(?:\.\d+)?|an?(?=\s))\s*([hms])[a-z]*( and a half)?/g)){
     const size=unit==='h'?3600:unit==='m'?60:1
     if(size>=smallest)return null // "5 min 2 h" is more likely a typing mistake
     smallest=size;total+=((+n||(n[0]==='a'?1:0))+(half?.5:0))*size
   }
 }
 total=Math.round(total)
 return total>=1&&total<=86400?total:null
}
export const lengthText=(seconds:number)=>[[Math.floor(seconds/3600),'h'],[Math.floor(seconds%3600/60),'min'],[seconds%60,'sec']].filter(([n])=>n).map(p=>p.join(' ')).join(' ')
/** "timer 10 min tea", "tea timer 5 min" or "set a timer for an hour". Null when it is about something else. */
export function parseTimer(text:string):{name:string;seconds:number}|null{
 const word=/\btimer\b/i,trimmed=text.trim()
 if(!word.test(trimmed)||trimmed.length>120)return null
 const rest=trimmed.replace(/^(?:please )?(?:start|set|create|add|new)\s+(?:an?\s+|the\s+)?/i,'').replace(word,' ').replace(/\s+/g,' ').trim()
 // "In 10 min" is a reminder, and a time of day is not a length.
 if(/\b(in|at) (\d|an?\b|half)/i.test(rest))return null
 const m=hms.exec(rest)??/(?<![\d:.])(\d{1,2}:\d\d|\d{1,4})$/.exec(rest)
 if(!m||m.index&&!/\s$/.test(rest.slice(0,m.index)))return null
 const seconds=readLength(m[0])
 const name=(rest.slice(0,m.index).replace(/\bfor\s*$/i,'')+' '+rest.slice(m.index+m[0].length)).replace(/\s+/g,' ').replace(/^[\s,:-]+|[\s,:-]+$/g,'').replace(/^(?:(?:for|called|named|an?|my|the)\s+)+/i,'')
 // The sleep and focus timers have their own pages.
 if(!seconds||name.length>60||/^(sleep|focus|break|shut ?down)$/i.test(name)||/\b(tomorrow|today|tonight|every|daily|weekly|am|pm|at \d)\b/i.test(name)||hms.test(name))return null
 return {name:name&&name[0].toUpperCase()+name.slice(1),seconds}
}
