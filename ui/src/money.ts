const formats=new Map<string,Intl.NumberFormat>()
const format=(currency:string)=>{let f=formats.get(currency);if(!f)formats.set(currency,f=new Intl.NumberFormat('en-US',{style:'currency',currency}));return f}
export const money=(amount:number,currency:string)=>format(currency).format(amount)
/** Kept in step with Bills.Digits, which checks what is saved. */
export const digits=(currency:string)=>/^(BIF|CLP|DJF|GNF|ISK|JPY|KMF|KRW|PYG|RWF|UGX|VND|VUV|XAF|XOF|XPF)$/.test(currency)?0:/^(BHD|IQD|JOD|KWD|LYD|OMR|TND)$/.test(currency)?3:2
/** Reads "9.99", "9,99", "1,234.50" and "1.234,50" and returns plain digits with a point, or null. No floating point numbers are involved. */
export function readAmount(text:string,places:number):string|null{
 const t=text.replace(/[\s'’\u00a0\u202f]/g,'')
 if(!/^\d[\d.,]*$|^[.,]\d+$/.test(t))return null
 const marks=[...t.matchAll(/[.,]/g)],last=marks.at(-1)
 let whole=t,part=''
 if(last){
   const after=t.length-last.index-1,mixed=new Set(marks.map(m=>m[0])).size>1
   // One mark with three digits after it is a thousands mark, unless the currency has three decimals.
   if(mixed||marks.length===1&&(after!==3||places===3||/^0?[.,]/.test(t))){whole=t.slice(0,last.index);part=t.slice(last.index+1)}
   const groups=whole.split(/[.,]/),kinds=new Set(whole.match(/[.,]/g)??[])
   if(kinds.size>1||mixed&&kinds.has(last[0])||groups.length>1&&(!/^\d{1,3}$/.test(groups[0])||groups.slice(1).some(g=>g.length!==3)))return null
   whole=groups.join('')
 }
 part=part.replace(/0+$/,'')
 if(part.length>places)return null
 whole=whole.replace(/^0+(?=\d)/,'')||'0'
 return whole.length>9||!Number(whole+part)?null:whole+(part?'.'+part:'')
}
const noon=(day:string)=>Date.parse(day+'T12:00:00Z')
/** Whole days between two local dates, also when the clocks change. */
export const daysUntil=(day:string,today:string)=>Math.round((noon(day)-noon(today))/86400000)
export const dayName=(day:string,today:string)=>new Date(noon(day)).toLocaleDateString('en-US',{weekday:'short',month:'short',day:'numeric',year:day.slice(0,4)===today.slice(0,4)?undefined:'numeric',timeZone:'UTC'})
export function inDays(day:string,today:string){
 const n=daysUntil(day,today)
 return n===0?'today':n===1?'tomorrow':n<0?-n+(n===-1?' day late':' days late'):'in '+n+' days'
}
export const nth=(n:number)=>n+(n%100>10&&n%100<14?'th':['th','st','nd','rd'][n%10]??'th')
