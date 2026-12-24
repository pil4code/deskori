/** Random passwords, ids and numbers from the browser's secure random source. Nothing here is saved. */
import {words} from './words'

/** A fair whole number from 0 up to, but not including, the limit. Numbers that would favor some results are thrown away. */
export function below(limit:number){
 if(!Number.isSafeInteger(limit)||limit<1)throw new Error('Choose a smaller range.')
 const n=BigInt(limit),fair=(1n<<64n)/n*n,box=new BigUint64Array(1)
 do crypto.getRandomValues(box);while(box[0]>=fair)
 return Number(box[0]%n)
}
export type Kind='lower'|'upper'|'digits'|'symbols'
export const kinds:Kind[]=['lower','upper','digits','symbols']
const sets:Record<Kind,string>={lower:'abcdefghijklmnopqrstuvwxyz',upper:'ABCDEFGHIJKLMNOPQRSTUVWXYZ',digits:'0123456789',symbols:'!@#$%&*-_=+?.:'}
export const letters=(kind:Kind,clear:boolean)=>clear?sets[kind].replace(/[0Oo1lI]/g,''):sets[kind]

export type PasswordOptions={length:number;use:Kind[];clear:boolean}
/** Holds at least one of every chosen kind. Tries whole passwords until one fits, so none is more likely than another. */
export function password({length,use,clear}:PasswordOptions){
 const groups=use.map(k=>letters(k,clear)),every=groups.join('')
 if(!groups.length||length<groups.length)throw new Error('Choose at least one kind of character.')
 for(;;){
   const text=Array.from({length},()=>every[below(every.length)]).join('')
   if(groups.every(g=>[...text].some(c=>g.includes(c))))return text
 }
}
const log2=(n:bigint)=>{const s=n.toString(2);return s.length-1+Math.log2(parseInt(s.slice(0,40),2)/2**(Math.min(40,s.length)-1))}
/** Counts exactly how many passwords are possible with these choices. */
export function passwordBits({length,use,clear}:PasswordOptions){
 const sizes=use.map(k=>letters(k,clear).length),total=sizes.reduce((a,b)=>a+b,0)
 let possible=0n
 for(let missing=0;missing<1<<sizes.length;missing++){
   const left=sizes.reduce((sum,n,i)=>missing>>i&1?sum-n:sum,total),odd=sizes.filter((_,i)=>missing>>i&1).length%2
   possible+=(odd?-1n:1n)*BigInt(left)**BigInt(length)
 }
 return possible>0n?log2(possible):0
}
export type PhraseOptions={count:number;separator:string;capitals:boolean;number:boolean}
export function phrase({count,separator,capitals,number}:PhraseOptions){
 const picked=Array.from({length:count},()=>words[below(words.length)]).map(w=>capitals?w[0].toUpperCase()+w.slice(1):w)
 return [...picked,...(number?[String(below(90)+10)]:[])].join(separator)
}
/** Capitals add nothing, because everyone could guess that. */
export const phraseBits=({count,number}:PhraseOptions)=>count*Math.log2(words.length)+(number?Math.log2(90):0)

/** In plain words, for someone who stole a list of passwords and tries a trillion a second. */
export function strength(bits:number){
 const seconds=2**(bits-1)/1e12,year=31557600
 const time=seconds<1?'less than a second':seconds<120?'about a minute':seconds<7200?Math.round(seconds/60)+' minutes':seconds<172800?Math.round(seconds/3600)+' hours':
   seconds<year*2?Math.round(seconds/86400)+' days':seconds<year*1e6?'about '+Number((seconds/year).toPrecision(2)).toLocaleString('en-US')+' years':seconds<year*1.4e10?'millions of years':'longer than the universe has existed'
 const [level,label]=bits<50?[1,'Weak']:bits<70?[2,'Fair']:bits<90?[3,'Strong']:[4,'Very strong']
 return {level:level as number,label:label as string,time}
}
export function uuid(){
 const b=crypto.getRandomValues(new Uint8Array(16))
 b[6]=b[6]&15|64;b[8]=b[8]&63|128
 return [...b].map(v=>v.toString(16).padStart(2,'0')).join('').replace(/^(.{8})(.{4})(.{4})(.{4})/,'$1-$2-$3-$4-')
}
export function numberBetween(from:number,to:number){
 if(!Number.isSafeInteger(from)||!Number.isSafeInteger(to))throw new Error('Enter two whole numbers.')
 if(from>to)[from,to]=[to,from]
 return from+below(to-from+1)
}
