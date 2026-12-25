import {useEffect,useLayoutEffect,useRef,useState,type PointerEvent,type ReactNode} from 'react'
import {AppWindow,ArrowLeft,ChevronLeft,ChevronRight,Coffee,EyeOff,Hourglass,Pause,Play,Shapes,ShieldCheck,Trash2} from 'lucide-react'
import {act,confirmAction,rpc,useHub} from './bridge'
import {dateKey,time,when} from './format'
import {Button,Empty,Failed,IconButton,Loading,Modal,PageTitle,PanelTitle,Segments,Setting,Toggle} from './shared'
import './usage.css'

type Kind='work'|'games'|'social'|'video'|'other'
type Row={id:string;name:string;kind:Kind;limit:number;seconds:number}
type Total={day:string;seconds:number}
type Usage={on:boolean;until:string|null;blocked:boolean;breaks:boolean;every:number;eyes:boolean;first:string|null;today:string;shown:string
 day:{day:string;seconds:number;hours:number[];rows:Row[]}|null;week:{days:Total[];average:number;change:number|null;rows:Row[]}|null;skipped:{id:string;name:string}[]}
type Detail={app:Row;today:number;days:Total[]}
type Range='day'|'week'

const kinds:[Kind,string][]=[['work','Work'],['games','Games'],['social','Social'],['video','Video'],['other','Other']]
const kindName=(kind:Kind)=>kinds.find(k=>k[0]===kind)?.[1]??'Other'
const span=(seconds:number)=>{
 const minutes=Math.floor(seconds/60),h=Math.floor(minutes/60),m=minutes%60
 return seconds&&!minutes?'<1 min':h?h+'h'+(m?' '+m+'m':''):m+' min'
}
const at=(day:string)=>new Date(day+'T12:00:00')
const shift=(day:string,by:number)=>{const d=at(day);d.setDate(d.getDate()+by);return dateKey(d)}
const long=(day:string)=>at(day).toLocaleDateString('en-US',{weekday:'long',month:'long',day:'numeric'})
const short=(day:string)=>at(day).toLocaleDateString('en-US',{month:'short',day:'numeric'})

/** Asks now and every half minute. While another day loads, the last one stays in view. */
function useAnswer<T>(command:'usage.get'|'usage.app',data:object){
 const key=JSON.stringify(data)
 const [answer,set]=useState<{key:string;value:T}|null>(null),[error,setError]=useState(''),[turn,again]=useState(0)
 useEffect(()=>{
   let live=true
   const load=()=>rpc<T>(command,JSON.parse(key)).then(value=>{if(live){set({key,value});setError('')}},e=>{if(live)setError(e.message)})
   void load()
   const timer=setInterval(load,30000)
   return ()=>{live=false;clearInterval(timer)}
 },[command,key,turn])
 return {data:answer?.value??null,stale:answer!==null&&answer.key!==key,error,reload:()=>again(n=>n+1)}
}

const pictures=new Map<string,string|null>()
function usePictures(ids:string[]){
 const [,redraw]=useState(0),key=JSON.stringify([...new Set(ids)].sort())
 useEffect(()=>{
   const missing=(JSON.parse(key) as string[]).filter(i=>!pictures.has(i)).slice(0,100)
   if(!missing.length)return
   let live=true
   rpc<Record<string,string|null>|null>('usage.icons',{ids:missing}).then(found=>{for(const i of missing)pictures.set(i,found?.[i]??null);if(live)redraw(n=>n+1)}).catch(()=>{/* letters are fine */})
   return ()=>{live=false}
 },[key])
}
function AppIcon({id,name}:{id:string;name:string}){
 const src=pictures.get(id)
 return src?<img className="appIcon" src={src} alt=""/>:<span className="appLetter" aria-hidden="true">{([...name][0]??'?').toUpperCase()}</span>
}

type Bar={name:string;label:string;seconds:number;strong?:boolean}
/** Columns with a value on hover and with the arrow keys. The same numbers are in the table below. */
function Columns({bars,label,step,limit=0}:{bars:Bar[];label:string;step:number;limit?:number}){
 const [chosen,choose]=useState<number|null>(null)
 const most=Math.max(...bars.map(b=>b.seconds),limit),top=Math.max(1,Math.ceil(most/step))*step
 const at=chosen!==null&&chosen<bars.length?chosen:null,peak=bars.reduce((a,b)=>b.seconds>a.seconds?b:a,bars[0])
 const point=(e:PointerEvent<HTMLElement>)=>{const r=e.currentTarget.getBoundingClientRect();choose(Math.max(0,Math.min(bars.length-1,Math.floor((e.clientX-r.left)/r.width*bars.length))))}
 const lines=top/step>4?[0,top/2,top]:Array.from({length:Math.round(top/step)+1},(_,i)=>i*step)
 return <div className={'columns'+(limit?' limited':'')}>
  <div className="columnsPlot">
   <div className="columnsGrid" aria-hidden="true">{lines.map(v=><div key={v} style={{bottom:v/top*100+'%'}}>{(!limit||Math.abs(v-limit)>top*.1)&&<span>{v?span(v):'0'}</span>}</div>)}</div>
   {limit>0&&<div className="columnsLimit" style={{bottom:limit/top*100+'%'}} aria-hidden="true"><span>Limit {span(limit)}</span></div>}
   <div className="columnsBars" role="slider" tabIndex={0} aria-label={label} aria-valuemin={1} aria-valuemax={bars.length} aria-valuenow={(at??bars.indexOf(peak))+1}
     aria-valuetext={at===null?'Most: '+peak.name+', '+span(peak.seconds):bars[at].name+', '+span(bars[at].seconds)}
     onPointerMove={point} onPointerDown={point} onPointerLeave={()=>choose(null)} onBlur={()=>choose(null)}
     onKeyDown={e=>{
       const to=({ArrowLeft:(at??bars.length)-1,ArrowRight:(at??-1)+1,Home:0,End:bars.length-1} as Record<string,number>)[e.key]
       if(to===undefined)return
       e.preventDefault();choose(Math.max(0,Math.min(bars.length-1,to)))}}>
    {bars.map((b,i)=><span key={i} className={i===at?'on':at===null?'':'off'}><i style={{height:b.seconds?`max(2px,${b.seconds/top*100}%)`:0}}/></span>)}
    {at!==null&&<div className="columnsTip" aria-hidden="true" style={{left:`clamp(56px,${(at+.5)/bars.length*100}%,calc(100% - 56px))`,bottom:`calc(${Math.min(bars[at].seconds/top*100,72)}% + 8px)`}}><strong>{span(bars[at].seconds)}</strong><small>{bars[at].name}</small></div>}
   </div>
  </div>
  <div className="columnsAxis" aria-hidden="true">{bars.map((b,i)=><span key={i} className={b.strong?'strong':''}>{b.label}</span>)}</div>
  <details className="columnsTable"><summary>Show as a table</summary><table><thead><tr><th scope="col">When</th><th scope="col">Time</th></tr></thead><tbody>{bars.filter(b=>b.seconds).map(b=><tr key={b.name}><th scope="row">{b.name}</th><td>{span(b.seconds)}</td></tr>)}</tbody></table></details>
 </div>
}
/** A calm step for days: half hours for little use, more hours for a lot. */
const dayStep=(most:number)=>most<=3600?1800:most<=4*3600?3600:most<=8*3600?7200:4*3600

function DayChart({day}:{day:NonNullable<Usage['day']>}){
 const {state:{settings:{use24Hour}}}=useHub()
 const hour=(h:number)=>time(new Date(2026,0,1,h%24),use24Hour).replace(use24Hour?'':':00','')
 if(!day.hours.length)return <p className="hint usageNote">Hours are kept for 90 days. This day only has its totals.</p>
 return <Columns label="Time in each hour" step={1800} bars={day.hours.map((seconds,h)=>({name:hour(h)+' to '+hour(h+1),label:h%6?'':hour(h),seconds}))}/>
}

const pauses:[string,string][]=[['quarter','For 15 minutes'],['hour','For 1 hour'],['tomorrow','Until tomorrow'],['later','Until I resume it']]

function AppList({rows,today,open}:{rows:Row[];today:boolean;open:(id:string)=>void}){
 const [all,setAll]=useState(false),shown=all?rows:rows.slice(0,8),most=rows[0]?.seconds??1
 usePictures(shown.map(r=>r.id))
 return <>{shown.map(r=>{
   const over=today&&r.limit>0&&r.seconds>=r.limit*60
   const note=[r.kind==='other'?'':kindName(r.kind),today&&r.limit?(over?'Daily limit reached':'Limit '+span(r.limit*60)):''].filter(Boolean).join(' · ')
   return <button type="button" className="usageApp" key={r.id} data-app={r.id} onClick={()=>open(r.id)} aria-label={r.name+', '+span(r.seconds)+(note?', '+note:'')}>
    <AppIcon id={r.id} name={r.name}/>
    <span className="grow"><span className="usageLine"><strong className="ellipsis" title={r.name}>{r.name}</strong>{note&&<small className={over?'over':''}>{note}</small>}<b>{span(r.seconds)}</b></span>
     <span className="usageBar"><i style={{width:`max(4px,${r.seconds/most*100}%)`}}/></span></span>
    <ChevronRight size={15} className="muted"/></button>})}
  {rows.length>8&&<Button small tone="quiet" className="usageMore" onClick={()=>setAll(!all)}>{all?'Show fewer':'Show all '+rows.length}</Button>}</>
}
function KindList({rows}:{rows:Row[]}){
 const sums=kinds.map(([id,name])=>({id,name,seconds:rows.filter(r=>r.kind===id).reduce((a,r)=>a+r.seconds,0)})).filter(k=>k.seconds).sort((a,b)=>b.seconds-a.seconds)
 const total=sums.reduce((a,k)=>a+k.seconds,0)
 return <section className="panel"><PanelTitle title="Categories" icon={Shapes}/>
  {sums.every(k=>k.id==='other')?<p>Open an app in the list to sort it into work, games, social or video.</p>:
   <dl className="usageKinds">{sums.map(k=><div key={k.id}><dt>{k.name}</dt><dd>{span(k.seconds)}<small>{Math.round(k.seconds/total*100)}%</small></dd><span className="usageBar"><i style={{width:`max(4px,${k.seconds/total*100}%)`}}/></span></div>)}</dl>}
 </section>
}
function BreakPanel({data,change}:{data:Usage;change:Change}){
 const {state:{settings:{banners}}}=useHub()
 const set=(next:Partial<{on:boolean;every:number;eyes:boolean}>)=>change('usage.breaks',{on:data.breaks,every:data.every,eyes:data.eyes,...next})
 const choices=[...new Set([30,45,50,60,90,120,data.every])].sort((a,b)=>a-b)
 return <section className="panel"><PanelTitle title="Breaks" icon={Coffee}/>
  <Toggle label="Remind me to take a break" sub="Starts again after 3 minutes away." value={data.breaks} onChange={on=>set({on})}/>
  {data.breaks&&<Setting label="After"><select aria-label="Remind me after" value={data.every} onChange={e=>set({every:+e.target.value})}>{choices.map(m=><option key={m} value={m}>{span(m*60)}</option>)}</select></Setting>}
  <Toggle label="Rest my eyes" sub="Every 20 minutes, look 6 meters (20 feet) away for 20 seconds." value={data.eyes} onChange={eyes=>set({eyes})}/>
  {!banners&&(data.breaks||data.eyes)&&<p className="usageState" role="status">Banners are turned off in Settings, so these reminders stay hidden.</p>}
  <p className="hint usageNote">Works without screen time. Silent in quiet mode, full screen apps and while a focus timer runs.</p>
 </section>
}
type Change=(command:'usage.on'|'usage.pause'|'usage.breaks'|'usage.set'|'usage.skip'|'usage.forget'|'usage.clear',data?:object,message?:string)=>Promise<boolean>
const story='Deskori keeps the name of the app in front and its minutes per hour, only on this PC. It never keeps window titles, websites, text or pictures.'

function PrivacyPanel({data,change,reload}:{data:Usage;change:Change;reload:()=>void}){
 return <section className="panel"><PanelTitle title="Your data" icon={ShieldCheck}/>
  <Toggle label="Keep screen time" sub={story} value={data.on} onChange={value=>change('usage.on',{value})}/>
  <Setting label="How it counts" sub="Time stops when the PC is locked or asleep, and after 5 minutes without mouse or keyboard. While a video keeps the screen on, it goes on for up to 3 hours."/>
  <Setting label="How long it stays" sub="Hours for 90 days, then daily totals for up to a year. Screen time is not part of Deskori backups."><Button icon={Trash2} className="dangerHover" onClick={()=>confirmAction('Delete all screen time?','All time, limits and categories are deleted from this PC. This cannot be undone. Apps you chose not to track stay on that list.','Delete everything',async()=>{await rpc('usage.clear');reload()},true)}>Delete everything</Button></Setting>
  {data.skipped.map(a=><Setting key={a.id} icon={EyeOff} label={a.name} sub="Not tracked"><Button small aria-label={'Track '+a.name+' again'} onClick={()=>change('usage.skip',{id:a.id,value:false},'Tracked from now on')}>Track again</Button></Setting>)}
 </section>
}

function AppDetail({id,today,back,change}:{id:string;today:string;back:()=>void;change:Change}){
 const {data,error,reload}=useAnswer<Detail>('usage.app',{id})
 const top=useRef<HTMLButtonElement>(null)
 useEffect(()=>top.current?.focus(),[])
 usePictures([id])
 const app=data?.app,used=data?.days.filter(d=>d.seconds)??[],most=Math.max(0,...used.map(d=>d.seconds))
 const set=async(next:object)=>{if(app&&await change('usage.set',{id,kind:app.kind,limit:app.limit,...next}))reload()}
 const limits=[...new Set([0,15,30,45,60,90,120,180,240,app?.limit??0])].sort((a,b)=>a-b)
 return <>
  <div className="usageBack"><button type="button" ref={top} className="button quiet small" onClick={back}><ArrowLeft size={15}/>All apps</button></div>
  {error?<section className="panel"><Failed error={error} retry={reload}/></section>:!data||!app?<Loading label="Reading"/>:<>
   <div className="usageHead"><AppIcon id={id} name={app.name}/><h1 className="ellipsis" title={app.name}>{app.name}</h1></div>
   <div className="stack">
    <section className="panel"><div className="usageTop"><div><div className="bigNumber">{span(data.today)}</div><p>Today</p></div><div><div className="bigNumber second">{span(used.length?app.seconds/used.length:0)}</div><p>Average on {used.length} {used.length===1?'day':'days'} with use</p></div></div>
     <Columns label="Time on each of the last 30 days" step={dayStep(Math.max(most,app.limit*60))} limit={app.limit*60} bars={data.days.map((d,i)=>({name:d.day===today?'Today':long(d.day),label:i%7===1?short(d.day):'',seconds:d.seconds}))}/></section>
    <section className="panel">
     <Setting label="Category"><Segments label="Category" items={kinds} value={app.kind} set={kind=>set({kind})}/></Setting>
     <Setting label="Daily limit" sub="A gentle message 5 minutes before and when it is reached. The app is never closed or blocked."><select aria-label="Daily limit" value={app.limit} onChange={e=>set({limit:+e.target.value})}>{limits.map(m=><option key={m} value={m}>{m?span(m*60):'No limit'}</option>)}</select></Setting>
     <Setting label="Do not track this app" sub="Stops counting it and deletes the time it has."><Button icon={EyeOff} onClick={()=>confirmAction('Stop tracking '+app.name+'?','Its time so far is deleted, and this cannot be undone. Only its name stays, on the list of apps that are not tracked.','Do not track',async()=>{await rpc('usage.skip',{id,value:true});back()},true)}>Do not track</Button></Setting>
    </section>
   </div></>}
 </>
}

export function UsagePage(){
 const {state:{settings:{use24Hour}}}=useHub()
 const [range,setRange]=useState<Range>('day'),[day,setDay]=useState(''),[app,setApp]=useState(''),[pausing,setPausing]=useState(false)
 const {data,stale,error,reload}=useAnswer<Usage>('usage.get',{range,day})
 const from=useRef('')
 const change:Change=async(command,values={},message)=>{const done=await act(command,values,message);reload();return done}
 useLayoutEffect(()=>{if(!app&&from.current){document.querySelector<HTMLElement>('[data-app="'+CSS.escape(from.current)+'"]')?.focus();from.current=''}},[app])
 const title=(children?:ReactNode)=><PageTitle title="Screen time" sub="How long each app was in front.">{children}</PageTitle>
 if(!data)return <>{title()}{error?<section className="panel"><Failed error={error} retry={reload}/></section>:<Loading label="Reading screen time"/>}</>
 if(app)return <AppDetail id={app} today={data.today} change={change} back={()=>{from.current=app;setApp('');reload()}}/>
 if(data.blocked)return <>{title()}<section className="panel"><Failed error="The saved file is in use or belongs to a newer Deskori. Nothing is counted until it opens, and nothing is lost." retry={reload}/></section></>
 if(!data.on&&!data.first)return <>{title()}<div className="stack">
   <section className="panel"><Empty icon={Hourglass} title="See where your time goes" sub={story}><Button tone="primary" onClick={()=>change('usage.on',{value:true})}>Turn on screen time</Button></Empty></section>
   <BreakPanel data={data} change={change}/>{data.skipped.length>0&&<PrivacyPanel data={data} change={change} reload={reload}/>}</div></>
 const {shown,today,week}=data,view=week??data.day!,total=week?week.days.reduce((a,d)=>a+d.seconds,0):data.day!.seconds
 const size=week?7:1,now=shown===today,move=(by:number)=>{const next=shift(shown,by*size);setDay(next>=today?'':next)}
 const oldest=!data.first||(week?shift(shown,-7):shown)<=data.first&&shift(shown,-size)<data.first
 const name=week?now?'Last 7 days':short(week.days[0].day)+' to '+short(shown):now?'Today':shown===shift(today,-1)?'Yesterday':long(shown)
 return <>
  {title(data.on&&(data.until?<Button tone="primary" icon={Play} onClick={()=>change('usage.pause',{until:'now'})}>Resume</Button>:<Button icon={Pause} onClick={()=>setPausing(true)}>Pause</Button>))}
  {pausing&&<Modal title="Pause screen time" onClose={()=>setPausing(false)}><div className="formBody usagePauses">{pauses.map(([until,label],i)=><Button key={until} {...(i?{}:{'data-focus':true})} onClick={()=>{setPausing(false);void change('usage.pause',{until},'Screen time paused')}}>{label}</Button>)}</div></Modal>}
  <div className="toolbar usageTools"><Segments label="Range" items={[['day','Day'],['week','Week']]} value={range} set={setRange}/>
   <div className="row"><IconButton icon={ChevronLeft} label={week?'Earlier week':'Earlier day'} disabled={oldest} onClick={()=>move(-1)}/><strong className="usageWhen" aria-live="polite">{name}</strong><IconButton icon={ChevronRight} label={week?'Later week':'Later day'} disabled={now} onClick={()=>move(1)}/></div></div>
  {data.on&&data.until&&<p className="usageState" role="status"><Pause size={15}/>{data.until.startsWith('9999')?'Paused until you resume it.':'Paused until '+when(data.until,use24Hour)+'.'}</p>}
  {!data.on&&<div className="usageState" role="status"><span className="grow">Screen time is off. What was counted before is still here.</span><Button small onClick={()=>change('usage.on',{value:true})}>Turn on</Button></div>}
  <div className={'stack'+(stale?' usageStale':'')}>
   <section className="panel">
    <div className="usageTop"><div className="usageTotal"><div className="bigNumber">{span(week?week.average:total)}</div><p className="ellipsis">{week?'Average on a day with use':view.rows[0]?'Mostly '+view.rows[0].name:name}</p></div>
     {week&&<div><div className="bigNumber second">{span(total)}</div><p>In total</p></div>}
     {week&&<div><div className="bigNumber second">{week.change===null?'New':week.change?Math.abs(week.change)+'%':'Same'}</div><p>{week.change===null?'Compared once both weeks have 3 full days':week.change?(week.change>0?'more':'less')+' than the 7 days before':'as the 7 days before'}</p></div>}
     {!week&&total>0&&<Button small tone="quiet" icon={Trash2} className="dangerHover usageForget" onClick={()=>confirmAction('Delete this day?','All screen time of '+(now?'today':long(shown))+' is deleted. This cannot be undone.','Delete day',async()=>{await rpc('usage.forget',{day:shown});reload()},true)}>Delete this day</Button>}</div>
    {!total?<Empty compact icon={Hourglass} title={now?'Counting starts now':'Nothing counted'} sub={now&&data.on?'Use your PC as always and look again in a few minutes.':'The PC was off, or screen time was paused.'}/>:
     week?<Columns label="Time on each day" step={dayStep(Math.max(...week.days.map(d=>d.seconds)))} bars={week.days.map(d=>({name:d.day===today?'Today':long(d.day),label:d.day===today?'Today':at(d.day).toLocaleDateString('en-US',{weekday:'short'}),seconds:d.seconds,strong:d.day===today}))}/>:<DayChart day={data.day!}/>}
   </section>
   {total>0&&<section className="panel"><PanelTitle title="Apps" icon={AppWindow}/><AppList key={range+shown} rows={view.rows} today={!week&&now} open={setApp}/></section>}
   <div className="twoColumns">{total>0&&<KindList rows={view.rows}/>}<BreakPanel data={data} change={change}/></div>
   <PrivacyPanel data={data} change={change} reload={reload}/>
  </div>
 </>
}
