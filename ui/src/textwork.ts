/** Everything the text workshop can do. No page code here, so all of it is easy to test. */

/** Half of an emoji cannot be saved or sent. Replace it before anything else sees it. */
export const whole=(text:string)=>text.replace(/\p{Surrogate}/gu,'\ufffd')
/** Letters found only in Turkish and Azerbaijani, where i and ı are two different letters. */
export const looksTurkish=(text:string)=>/[ğĞıİ]/.test(text)
const locale=(turkish:boolean)=>turkish?'tr':'en'
const upper=(text:string,turkish:boolean)=>text.toLocaleUpperCase(locale(turkish))
const lower=(text:string,turkish:boolean)=>text.toLocaleLowerCase(locale(turkish))
/** ß becomes Ss at the start of a word, not SS. */
function capital(letter:string,turkish:boolean){const [first,...rest]=upper(letter,turkish);return first+lower(rest.join(''),turkish)}
const titleCase=(text:string,turkish:boolean)=>lower(text,turkish).replace(/[\p{L}\p{N}][\p{L}\p{M}\p{N}'’]*/gu,word=>{const [first,...rest]=word;return capital(first,turkish)+rest.join('')})
function sentenceCase(text:string,turkish:boolean){
 let start=true,ended=false,result=''
 for(const c of lower(text,turkish)){
   if(c==='\n'||ended&&/\s/.test(c)){start=true;ended=false}
   else if(/[.!?…。！？]/.test(c))ended=true
   else if(!/["'”’»)\]]/.test(c))ended=false
   if(start&&/[\p{L}\p{N}]/u.test(c)){start=false;result+=/\p{L}/u.test(c)?capital(c,turkish):c}
   else result+=c
 }
 return result
}
const eachLine=(text:string,change:(line:string)=>string)=>text.split('\n').map(change).join('\n')
/** "myFileName", "MY_FILE name" and "my-file-name" are all my, file, name. */
function parts(line:string){
 return line.normalize('NFC').replace(/(\p{L})['’](?=\p{L})/gu,'$1').replace(/([\p{Ll}\p{N}])(\p{Lu})/gu,'$1 $2').replace(/(\p{Lu})(\p{Lu}\p{Ll})/gu,'$1 $2').split(/[^\p{L}\p{M}\p{N}]+/u).filter(Boolean)
}
/** A line without any letters or digits stays as it is. */
const joined=(text:string,join:(words:string[])=>string)=>eachLine(text,line=>{const words=parts(line);return words.length?join(words):line})

/** Works on the lines and keeps the line break at the very end where it was. */
function lines(text:string,change:(all:string[])=>string[]){
 const end=text.endsWith('\n')?'\n':''
 return change(text.slice(0,text.length-end.length).split('\n')).join('\n')+end
}

/** Says where a JSON problem is, in words. */
export class JsonProblem extends Error{
 constructor(message:string,readonly at:number,text:string){
   const before=text.slice(0,at).split('\n')
   super(`${message} (line ${before.length}, position ${[...before.at(-1)!].length+1})`)
 }
}
/** Rewrites only the spaces. Numbers and texts stay exactly as typed, so long numbers lose nothing. */
export function formatJson(text:string,indent:number){
 text=text.replace(/^\ufeff/,'')
 let at=0,result=''
 const open:{close:string;empty:boolean}[]=[]
 const stop=(message:string,where=at):never=>{throw new JsonProblem(message,where,text)}
 const space=()=>{while(at<text.length&&' \t\r\n'.includes(text[at]))at++}
 const newLine=()=>{if(indent)result+='\n'+' '.repeat(indent*open.length)}
 function string(){
   const start=at++
   for(;;at++){
     const c=text[at]
     if(c===undefined||c==='\n')stop('This text has no closing quote',start)
     if(c==='"'){at++;break}
     if(c<' ')stop('Use \\t for a tab inside text')
     if(c==='\\'&&!/^\\(?:["\\/bfnrt]|u[\da-fA-F]{4})/.test(text.slice(at,at+6)))stop('After a backslash only " \\ / b f n r t or u and 4 digits can follow')
     if(c==='\\')at++
   }
   result+=text.slice(start,at)
 }
 function unexpected():never{
   const c=text[at]
   if(c===undefined)return stop('Something is missing at the end')
   if(c==="'"||'“”‘’'.includes(c))return stop('Use straight double quotes: "')
   if(c==='/'||c==='#')return stop('JSON cannot contain comments')
   const word=/^[\p{L}_$][\p{L}\p{N}_$]*/u.exec(text.slice(at,at+60))?.[0]
   if(word)return stop(/^(true|false|null|none)$/i.test(word)?`Write ${/^none$/i.test(word)?'null':word.toLowerCase()} in small letters`.replace('null in small letters','null instead of '+word):`Put double quotes around ${word}`)
   return stop(`“${String.fromCodePoint(text.codePointAt(at)!)}” does not belong here`)
 }
 function name(){
   space()
   if(text[at]!=='"')unexpected()
   string();space()
   if(text[at]!==':')stop('A colon is missing after the name')
   at++;result+=indent?': ':':'
 }
 space()
 if(at===text.length)stop('There is no text yet')
 let value=true
 while(value||open.length){
   space()
   if(value){
     const c=text[at],plain=/^(?:-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?|true|false|null)(?![\p{L}\p{N}_.])/u.exec(/[-\dtfn]/.test(c??'')?text.slice(at).match(/^[^\s,\]}]*/)![0]:'')
     if(c==='{'||c==='['){
       at++;result+=c;space()
       const close=c==='{'?'}':']'
       if(text[at]===close){at++;result+=close;value=false}
       else{
         if(open.length>=500)stop('This is nested too deeply')
         open.push({close,empty:false});newLine()
         if(c==='{')name()
       }
     }else if(c==='"'){string();value=false}
     else if(plain){at+=plain[0].length;result+=plain[0];value=false}
     else if(c==='-'||c>='0'&&c<='9')stop('This number is not written the way JSON needs it')
     else unexpected()
     continue
   }
   const c=text[at],{close}=open.at(-1)!
   if(c===','){
     at++;space()
     if(text[at]==='}'||text[at]===']')stop('Remove the comma before '+text[at],text.slice(0,at).trimEnd().length-1)
     result+=',';newLine()
     if(close==='}')name()
     value=true
   }else if(c===close){at++;open.pop();newLine();result+=close}
   else if(c===undefined)stop(`A closing ${close} is missing at the end`)
   else if(c===']'||c==='}')stop(`Expected ${close} but found ${c}`)
   else if(c==='/'||c==='#')unexpected()
   else stop('A comma is missing before this')
 }
 space()
 if(at<text.length)stop('There is extra text after the end')
 return result
}
function toBase64(text:string){
 const bytes=new TextEncoder().encode(text)
 let binary=''
 for(let i=0;i<bytes.length;i+=8192)binary+=String.fromCharCode(...bytes.subarray(i,i+8192))
 return btoa(binary)
}
function fromBase64(text:string){
 const clean=text.replace(/\s+/g,'').replace(/-/g,'+').replace(/_/g,'/').replace(/=+$/,'')
 if(!/^[A-Za-z\d+/]*$/.test(clean)||clean.length%4===1)throw new Error('This is not Base64 text.')
 const bytes=Uint8Array.from(atob(clean),c=>c.charCodeAt(0))
 // The clipboard ends a text at the character 0, so the rest would be lost without a word.
 try{if(!bytes.includes(0))return new TextDecoder('utf-8',{fatal:true,ignoreBOM:true}).decode(bytes)}catch{/* told below */}
 throw new Error('This Base64 holds a file or other data, not text.')
}
function fromUrl(text:string){
 try{return decodeURIComponent(text)}
 catch{throw new Error(/%(?![\da-fA-F]{2})/.test(text)?'A % sign must be followed by two digits or letters from A to F, such as %20.':'The % codes in this text do not form readable letters.')}
}
export type Work={id:string;label:string;run:(text:string,turkish:boolean)=>string}
export const works:{name:string;items:Work[]}[]=[
 {name:'Letters',items:[
  {id:'upper',label:'UPPER',run:upper},
  {id:'lower',label:'lower',run:lower},
  {id:'title',label:'Title Case',run:titleCase},
  {id:'sentence',label:'Sentence case',run:sentenceCase},
  {id:'camel',label:'camelCase',run:(text,tr)=>joined(text,words=>words.map((w,i)=>i?titleCase(w,tr):lower(w,tr)).join(''))},
  {id:'snake',label:'snake_case',run:(text,tr)=>joined(text,words=>words.map(w=>lower(w,tr)).join('_'))},
  {id:'kebab',label:'kebab-case',run:(text,tr)=>joined(text,words=>words.map(w=>lower(w,tr)).join('-'))},
 ]},
 {name:'Lines',items:[
  {id:'trim',label:'Trim spaces',run:text=>eachLine(text,line=>line.trim().replace(/[^\S\n]+/g,' '))},
  {id:'empty',label:'Remove empty lines',run:text=>lines(text,all=>all.filter(l=>l.trim()))},
  {id:'unique',label:'Remove duplicates',run:text=>lines(text,all=>{const seen=new Set<string>();return all.filter(l=>{const key=l.normalize('NFC');return !seen.has(key)&&seen.add(key)})})},
  {id:'sort',label:'Sort A to Z',run:(text,tr)=>lines(text,all=>[...all].sort(new Intl.Collator(tr?'tr':undefined,{numeric:true}).compare))},
  {id:'reverse',label:'Reverse order',run:text=>lines(text,all=>[...all].reverse())},
  {id:'number',label:'Number lines',run:text=>lines(text,all=>all.map((l,i)=>`${i+1}. ${l}`))},
 ]},
 {name:'Code',items:[
  {id:'pretty',label:'Tidy JSON',run:text=>formatJson(text,2)},
  {id:'minify',label:'Shrink JSON',run:text=>formatJson(text,0)},
  {id:'to64',label:'To Base64',run:toBase64},
  {id:'from64',label:'From Base64',run:fromBase64},
  {id:'toUrl',label:'To URL text',run:text=>encodeURIComponent(text)},
  {id:'fromUrl',label:'From URL text',run:fromUrl},
 ]},
]
const all=works.flatMap(g=>g.items)
export function work(id:string,text:string,turkish=looksTurkish(text)){
 return all.find(w=>w.id===id)!.run(whole(text).replace(/\r\n?/g,'\n'),turkish)
}
const graphemes=new Intl.Segmenter(undefined,{granularity:'grapheme'}),wordly=new Intl.Segmenter(undefined,{granularity:'word'})
/** One emoji or accented letter counts as one character, however it is stored. */
export function count(text:string){
 let characters=0,words=0
 for(const _ of graphemes.segment(text))characters++
 for(const part of wordly.segment(text))if(part.isWordLike)words++
 return {characters,words,lines:text?text.split(/\r\n|\r|\n/).length:0,seconds:Math.round(words/230*60)}
}
export const readingTime=(seconds:number)=>seconds<=0?'0 min':seconds<60?'under 1 min':seconds<3570?Math.round(seconds/60)+' min':`${Math.floor(Math.round(seconds/60)/60)} h ${Math.round(seconds/60)%60} min`
