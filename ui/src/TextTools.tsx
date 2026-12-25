import {useDeferredValue,useEffect,useId,useMemo,useRef,useState,type ReactNode} from 'react'
import {ArrowUp,CircleAlert,Copy,Eraser,Hash,ImageDown,KeyRound,Pencil,Pin,PinOff,Plus,QrCode,Redo2,RefreshCw,ShieldCheck,TextQuote,Trash2,Type,Undo2,Wifi as WifiIcon} from 'lucide-react'
import {act,confirmAction,go,pop,rpc,toast,useHub} from './bridge'
import {AsyncButton,Button,Empty,Form,IconButton,Modal,PageTitle,PanelTitle,SearchBox,Segments,Toggle} from './shared'
import {encode,outline,wifiText,type Level,type Wifi} from './qr'
import {kinds,numberBetween,password,passwordBits,phrase,phraseBits,strength,uuid,type Kind} from './secrets'
import {count,looksTurkish,readingTime,whole,work,works} from './textwork'
import type {Snippet} from './types'
import './texttools.css'

type Tab='snippets'|'work'|'secrets'|'qr'
let last:Tab='snippets',show:((tab:Tab)=>void)|null=null
/** Opens one of the text tools from anywhere. */
export function openText(tab:Tab){last=tab;go('text');show?.(tab)}

/** Sent in pieces, because one message has a size limit. */
async function copyLong(text:string,message:string){
 text=whole(text)
 for(let at=0;at<text.length;){
   let end=Math.min(text.length,at+30000)
   if(end<text.length&&/[\ud800-\udbff]/.test(text[end-1]))end-- // never cut an emoji in half
   await rpc('text.copy',{text:text.slice(at,end),first:!at,last:end===text.length})
   at=end
 }
 toast(message)
}

/* Snippets */
const blank=/(\{(?:date|time|clipboard)\})/i
export async function copySnippet(s:Snippet){const hidden=await rpc<boolean|null>('text.snippet',{id:s.id});toast('Snippet copied',hidden?'It holds private text, so it leaves the clipboard after 60 seconds.':s.name)}
function Marked({text}:{text:string}){return <>{text.split(blank).map((part,i)=>i%2?<mark key={i}>{part.slice(1,-1).toLowerCase()}</mark>:part)}</>}
export function SnippetDialog({item}:{item?:Snippet}){
 const {state:{snippets}}=useHub(),groups=useId()
 const [name,setName]=useState(item?.name??''),[text,setText]=useState(item?.text??''),[group,setGroup]=useState(item?.group??''),[pinned,setPinned]=useState(item?.pinned??false)
 const area=useRef<HTMLTextAreaElement>(null)
 /** Types into the field like a person would, so Ctrl+Z still works. */
 function insert(what:string){if(text.length+what.length>20000)return;area.current!.focus();document.execCommand('insertText',false,what)}
 return <Modal title={item?'Edit snippet':'New snippet'} wide><Form submit="Save snippet" onSave={async()=>{await rpc('text.save',{id:item?.id,name,text:whole(text),group,pinned});toast('Snippet saved')}}>
   <label className="field">Name<input data-focus required maxLength={80} value={name} placeholder="For example, Support reply" onChange={e=>setName(e.target.value)}/></label>
   <label className="field">Text<textarea ref={area} aria-label="Text" required maxLength={20000} rows={7} value={text} placeholder="The text you use again and again" onChange={e=>setText(e.target.value)}/></label>
   <div className="snippetBlanks"><p className="hint">Add something that is filled in each time you copy:</p><div className="wrap">{[['Today’s date','{date}'],['Current time','{time}'],['Text you copied last','{clipboard}']].map(([label,value])=><Button small key={value} icon={Plus} onClick={()=>insert(value)}>{label}</Button>)}</div></div>
   <label className="field">Group (optional)<input maxLength={40} list={groups} value={group} placeholder="For example, Work" onChange={e=>setGroup(e.target.value)}/></label>
   <datalist id={groups}>{[...new Set(snippets.map(s=>s.group).filter(Boolean))].map(g=><option key={g} value={g}/>)}</datalist>
   <Toggle label="Pin to top" value={pinned} onChange={setPinned} icon={Pin}/>
 </Form></Modal>
}
function SnippetsView(){
 const {state:{snippets}}=useHub()
 const [query,setQuery]=useState(''),[group,setGroup]=useState<string|null>(null)
 const groups=[...new Set(snippets.map(s=>s.group).filter(Boolean))].sort((a,b)=>a.localeCompare(b)),chosen=group&&groups.includes(group)?group:null
 const words=query.toLowerCase().trim().split(/\s+/)
 const list=snippets.filter(s=>(!chosen||s.group===chosen)&&words.every(w=>(s.name+' '+s.group+' '+s.text).toLowerCase().includes(w))).sort((a,b)=>Number(b.pinned)-Number(a.pinned))
 if(!snippets.length)return <section className="panel"><Empty icon={TextQuote} title="Text you use often, one click away" sub="Save a reply, an address or a signature. Copy it here or find it with Ctrl K."><Button icon={Plus} onClick={()=>pop({kind:'snippet'})}>Create a snippet</Button></Empty></section>
 return <>
  <div className="toolbar"><div className="wrap"><SearchBox placeholder="Search snippets" value={query} set={setQuery}/>
    {groups.length>0&&<div className="wrap snippetGroups" role="group" aria-label="Groups">{[null,...groups].map(g=><button type="button" key={g??''} aria-pressed={chosen===g} className={'filter'+(chosen===g?' selected':'')} onClick={()=>setGroup(g)}><span className="ellipsis">{g??'All'}</span></button>)}</div>}</div>
    <span className="meta">{list.length} {list.length===1?'snippet':'snippets'}</span></div>
  {list.length?<div className="noteGrid snippetGrid">{list.map(s=><section key={s.id} className={'panel noteCard'+(s.pinned?' pinned':'')}>
    <button className="noteContent" title="Copy" aria-label={'Copy '+s.name} onClick={()=>copySnippet(s).catch(e=>toast(e.message,undefined,true))}><h2 className="ellipsis">{s.name}</h2><p><Marked text={s.text.length>600?s.text.slice(0,600)+'…':s.text}/></p></button>
    <div className="row noteActions">
      <IconButton icon={s.pinned?PinOff:Pin} label={(s.pinned?'Unpin ':'Pin ')+s.name} onClick={()=>act('text.pin',{id:s.id})}/>
      <IconButton icon={Pencil} label={'Edit '+s.name} onClick={()=>pop({kind:'snippet',item:s})}/>
      <span className="grow ellipsis snippetGroup">{s.group}</span>
      <IconButton icon={Trash2} className="dangerHover" label={'Delete '+s.name} onClick={()=>confirmAction('Delete this snippet?',s.name,'Delete',()=>rpc('text.delete',{id:s.id}),true)}/>
    </div></section>)}</div>:
   <section className="panel"><Empty icon={TextQuote} title="No matching snippets" sub="Try another search or group."/></section>}
 </>
}

/* Text workshop */
type Step={input:string;action:string|null}
const longestInput=100000
/** Kept while Deskori runs, so looking at another page loses nothing. */
let bench:{now:Step;past:Step[];future:Step[]}={now:{input:'',action:null},past:[],future:[]}
function WorkView(){
 const [{now,past,future},setBench]=useState(bench),[turkish,setTurkish]=useState<boolean|null>(null)
 const set=(next:typeof bench)=>{bench=next;setBench(next)}
 const step=(change:Partial<Step>)=>set({now:{...now,...change},past:[...past.slice(-39),now],future:[]})
 const {input,action}=now,later=useDeferredValue(input)
 const stats=useMemo(()=>count(later),[later]),special=turkish??looksTurkish(later)
 const [output,problem]=useMemo(()=>{
   if(!action||!later)return ['','']
   try{return [work(action,later,special),'']}catch(e){return ['',e instanceof Error?e.message:'This did not work.']}
 },[later,action,special])
 const facts:[string,string][]=[['Characters',stats.characters.toLocaleString('en-US')],['Words',stats.words.toLocaleString('en-US')],['Lines',stats.lines.toLocaleString('en-US')],['Reading time',readingTime(stats.seconds)]]
 return <div className="stack">
  <div className="twoColumns workColumns">
   <section className="panel workPane"><PanelTitle title="Your text">
     <IconButton icon={Undo2} label="Undo" disabled={!past.length} onClick={()=>set({now:past.at(-1)!,past:past.slice(0,-1),future:[now,...future]})}/>
     <IconButton icon={Redo2} label="Redo" disabled={!future.length} onClick={()=>set({now:future[0],past:[...past,now],future:future.slice(1)})}/>
     <IconButton icon={Eraser} label="Clear text" disabled={!input} onClick={()=>step({input:'',action:null})}/></PanelTitle>
    <textarea aria-label="Your text" placeholder="Type or paste text here…" spellCheck={false} maxLength={longestInput} value={input} onChange={e=>set({now:{...now,input:e.target.value},past,future})}/>
    {input.length>=longestInput&&<p className="hint warning"><CircleAlert size={15}/>This holds up to 100,000 characters. The end may be missing.</p>}
   </section>
   <section className="panel workPane"><PanelTitle title="Result">
     <Button small tone="quiet" icon={ArrowUp} disabled={!output||output.length>longestInput} onClick={()=>step({input:output,action:null})}>Use as text</Button>
     <AsyncButton small icon={Copy} disabled={!output} run={()=>copyLong(output,'Result copied')}>Copy</AsyncButton></PanelTitle>
    {problem?<div className="workProblem" role="alert"><CircleAlert size={18}/><p>{problem}</p></div>:
     <textarea aria-label="Result" readOnly spellCheck={false} value={output} placeholder={input?'Choose below what to do with your text.':'The result shows up here.'}/>}
   </section>
  </div>
  <section className="panel workFacts"><dl>{facts.map(([name,value])=><div key={name}><dt>{name}</dt><dd>{value}</dd></div>)}</dl></section>
  <section className="panel workActions">
   {works.map(g=><div key={g.name} role="group" aria-label={g.name}><h3>{g.name}</h3><div className="wrap">{g.items.map(w=><button type="button" key={w.id} className={'filter'+(action===w.id?' selected':'')} aria-pressed={action===w.id} onClick={()=>step({action:action===w.id?null:w.id})}>{w.label}</button>)}</div></div>)}
   <Toggle label="Turkish letters" sub="Treats i and ı as two letters: i becomes İ, and ı becomes I." icon={Type} value={special} onChange={setTurkish}/>
  </section>
 </div>
}

/* Passwords and ids */
const kindNames:Record<Kind,[string,string]>={lower:['Small letters','a to z'],upper:['Capital letters','A to Z'],digits:['Numbers','0 to 9'],symbols:['Symbols','! ? # and others']}
function Range({label,value,set,min,max}:{label:string;value:number;set:(n:number)=>void;min:number;max:number}){
 return <div className="setting"><div className="grow"><h3>{label}</h3></div><input type="range" className="range secretRange" aria-label={label} min={min} max={max} value={value} style={{'--value':(value-min)/(max-min)*100+'%'} as React.CSSProperties} onChange={e=>set(Number(e.target.value))}/><strong className="secretNumber">{value}</strong></div>
}
const copySecret=(text:string)=>rpc('text.secret',{text}).then(()=>toast('Password copied','It is not kept in any history and leaves the clipboard after 60 seconds.'))
function Made({label,value,again,children}:{label:string;value:string;again:()=>void;children:ReactNode}){
 return <div className="madeRow"><div className="grow"><h3>{label}</h3><output aria-label={label} className="selectable">{value}</output></div>{children}
  <IconButton icon={RefreshCw} label={'New '+label.toLowerCase()} onClick={again}/><IconButton icon={Copy} label={'Copy '+label.toLowerCase()} onClick={()=>act('copy',{text:value},'Copied to clipboard')}/></div>
}
function SecretsView(){
 const [mode,setMode]=useState<'password'|'phrase'>('password')
 const [length,setLength]=useState(18),[use,setUse]=useState<Kind[]>(kinds),[clear,setClear]=useState(true)
 const [words,setWords]=useState(7),[separator,setSeparator]=useState('-'),[capitals,setCapitals]=useState(false),[number,setNumber]=useState(false)
 const [again,setAgain]=useState(0)
 // Lives only on this page. Leaving the page forgets it.
 const secret=useMemo(()=>mode==='password'?password({length,use,clear}):phrase({count:words,separator,capitals,number}),[mode,length,use,clear,words,separator,capitals,number,again])
 const bits=mode==='password'?passwordBits({length,use,clear}):phraseBits({count:words,separator,capitals,number}),{level,label,time}=strength(bits)
 const [id,setId]=useState(uuid),[from,setFrom]=useState('1'),[to,setTo]=useState('100'),[picked,setPicked]=useState(()=>numberBetween(1,100)),[problem,setProblem]=useState('')
 function draw(){try{if(!from.trim()||!to.trim())throw new Error('Enter two whole numbers.');setPicked(numberBetween(Number(from),Number(to)));setProblem('')}catch(e){setProblem((e as Error).message)}}
 return <div className="stack">
  <section className="panel secretPanel">
   <PanelTitle title="Password maker" icon={KeyRound}><Segments label="Kind of password" items={[['password','Characters'],['phrase','Words']]} value={mode} set={setMode}/></PanelTitle>
   <output className="secretText" aria-label="New password" onCopy={e=>{e.preventDefault();copySecret(secret).catch(x=>toast(x.message,undefined,true))}}>{mode==='phrase'?secret:[...secret].map((c,i)=><span key={i} className={/\d/.test(c)?'digit':/[a-z]/i.test(c)?undefined:'symbol'}>{c}</span>)}</output>
   <div className="secretMeter" data-level={level} aria-hidden="true">{[1,2,3,4].map(n=><i key={n}/>)}</div>
   <p className="secretStrength"><strong>{label}.</strong> Trying a trillion guesses a second, finding it would take {time} on average.</p>
   <div className="wrap"><AsyncButton tone="primary" icon={Copy} run={()=>copySecret(secret)}>Copy password</AsyncButton><Button icon={RefreshCw} onClick={()=>setAgain(n=>n+1)}>Make another</Button></div>
   <div className="secretOptions">{mode==='password'?<>
     <Range label="Length" value={length} set={setLength} min={4} max={64}/>
     {kinds.map(k=><Toggle key={k} label={kindNames[k][0]} sub={kindNames[k][1]} value={use.includes(k)} disabled={use.length===1&&use[0]===k} onChange={on=>setUse(on?kinds.filter(x=>x===k||use.includes(x)):use.filter(x=>x!==k))}/>)}
     <Toggle label="Skip look-alikes" sub="Leaves out 0, O, o, 1, l and I" value={clear} onChange={setClear}/></>:<>
     <Range label="Number of words" value={words} set={setWords} min={3} max={12}/>
     <div className="setting"><div className="grow"><h3>Between the words</h3></div><Segments label="Between the words" items={[['-','Dash'],['.','Dot'],[' ','Space']]} value={separator} set={setSeparator}/></div>
     <Toggle label="Capital first letters" sub="Only for sites that ask for it. It adds no strength." value={capitals} onChange={setCapitals}/>
     <Toggle label="Add a number" sub="Two digits at the end" value={number} onChange={setNumber}/></>}</div>
   <p className="hint secretNote"><ShieldCheck size={16}/>Made on this PC and never saved. Keep it in your password manager.</p>
  </section>
  <section className="panel madePanel"><PanelTitle title="IDs and numbers" icon={Hash}/>
   <Made label="Unique ID" value={id} again={()=>setId(uuid())}>{null}</Made>
   <Made label="Random number" value={String(picked)} again={draw}><div className="row numberRange">{([['From',from,setFrom],['To',to,setTo]] as const).map(([name,value,set])=><label key={name}>{name}<input inputMode="numeric" maxLength={16} value={value} onChange={e=>set(e.target.value)} onKeyDown={e=>{if(e.key==='Enter')draw()}}/></label>)}</div></Made>
   {problem&&<p className="formError" role="alert">{problem}</p>}
  </section>
 </div>
}

/* QR codes */
const levelNames:[Level,string,string][]=[['L','Low','Survives about 7% damage'],['M','Normal','Survives about 15% damage'],['Q','High','Survives about 25% damage'],['H','Highest','Survives about 30% damage']]
const size=(text:string)=>new TextEncoder().encode(text).length
function QrView(){
 const [kind,setKind]=useState<'text'|'wifi'>('text'),[text,setText]=useState(''),[level,setLevel]=useState<Level>('M')
 const [wifi,setWifi]=useState<Wifi>({name:'',password:'',security:'WPA',hidden:false}),[seen,setSeen]=useState(false)
 const change=(part:Partial<Wifi>)=>setWifi({...wifi,...part})
 const open=wifi.security==='nopass'
 const missing=kind==='text'?(text.trim()?'':'Type some text or a link to see its code.'):
   !wifi.name?'Enter the name of your Wi-Fi network.':size(wifi.name)>32?'A Wi-Fi name has at most 32 characters. Check the name.':
   open?'':!wifi.password?'Enter the Wi-Fi password.':wifi.security==='WPA'&&(size(wifi.password)<8||size(wifi.password)>63&&!/^[\da-f]{64}$/i.test(wifi.password))?'A Wi-Fi password has 8 to 63 characters. Check the password.':''
 const content=useDeferredValue(whole(kind==='text'?text:wifiText(wifi)))
 const [code,problem]=useMemo(()=>{if(missing)return [null,''] as const;try{return [encode(content,level),''] as const}catch(e){return [null,(e as Error).message] as const}},[content,level,missing])
 async function save(){const name=await rpc<string|null>('text.qr.save',{rows:code!.rows});if(name)toast('QR code saved',name)}
 return <div className="twoColumns qrColumns">
  <section className="panel qrForm"><PanelTitle title="What it holds" icon={kind==='text'?Type:WifiIcon}><Segments label="What the code holds" items={[['text','Text or link'],['wifi','Wi-Fi']]} value={kind} set={setKind}/></PanelTitle>
   {kind==='text'?<label className="field">Text or link<textarea aria-label="Text or link" maxLength={3000} rows={5} value={text} placeholder="https://example.com" spellCheck={false} onChange={e=>setText(e.target.value)}/></label>:<>
    <label className="field">Network name<input maxLength={64} value={wifi.name} autoComplete="off" spellCheck={false} onChange={e=>change({name:e.target.value})}/></label>
    <div className="field"><span>Security</span><Segments label="Security" items={[['WPA','WPA (most)'],['WEP','WEP (old)'],['nopass','None']]} value={wifi.security} set={security=>change({security})}/></div>
    {!open&&<div className="field"><label htmlFor="wifiPassword">Password</label><div className="row"><input id="wifiPassword" className="grow" type={seen?'text':'password'} maxLength={64} autoComplete="off" spellCheck={false} value={wifi.password} onChange={e=>change({password:e.target.value})}/><Button aria-pressed={seen} onClick={()=>setSeen(!seen)}>{seen?'Hide':'Show'}</Button></div></div>}
    <Toggle label="Hidden network" sub="The name does not show up in the list of networks" value={wifi.hidden} onChange={hidden=>change({hidden})}/>
    <p className="hint">Anyone who scans this code can join. Deskori does not save the password.</p></>}
   <div className="field"><span>Protection against dirt and scratches</span><Segments label="Protection" items={levelNames.map(([id,name])=>[id,name] as const)} value={level} set={setLevel}/><span className="hint">{levelNames.find(l=>l[0]===(code?.level??level))![2]}. More protection makes a finer pattern.</span></div>
  </section>
  <section className="panel qrResult"><PanelTitle title="Your QR code" icon={QrCode}/>
   {code?<><svg className="qrCode" role="img" aria-label="QR code" viewBox={`-4 -4 ${code.size+8} ${code.size+8}`} shapeRendering="crispEdges"><rect x="-4" y="-4" width="100%" height="100%" fill="#fff"/><path d={outline(code.rows)} fill="#000"/></svg>
     {code.version>20&&<p className="hint">This code is very fine. Shorter text is easier to scan.</p>}
     <div className="wrap qrButtons"><AsyncButton tone="primary" icon={Copy} run={()=>rpc('text.qr.copy',{rows:code.rows,hidden:kind==='wifi'}).then(()=>toast('Picture copied'))}>Copy picture</AsyncButton><AsyncButton icon={ImageDown} run={save}>Save as PNG</AsyncButton></div></>:
    problem?<Empty compact icon={CircleAlert} title="No code yet" sub={problem}/>:<Empty icon={QrCode} title="No code yet" sub={missing}/>}
  </section>
 </div>
}

const tabs:[Tab,string][]=[['snippets','Snippets'],['work','Text workshop'],['secrets','Passwords'],['qr','QR codes']]
const views={snippets:SnippetsView,work:WorkView,secrets:SecretsView,qr:QrView}
export function TextPage(){
 const [tab,setTab]=useState(last),View=views[tab]
 useEffect(()=>{show=setTab;return ()=>{show=null}},[])
 return <>
  <PageTitle title="Text tools" sub="Everything here happens on this PC.">{tab==='snippets'&&<Button icon={Plus} tone="primary" onClick={()=>pop({kind:'snippet'})}>New snippet</Button>}</PageTitle>
  <div className="toolbar"><Segments label="Text tools" items={tabs} value={tab} set={next=>{last=next;setTab(next)}}/></div>
  <View/>
 </>
}
