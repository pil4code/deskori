import {useEffect,useMemo,useRef,useState,type CSSProperties} from 'react'
import {CalendarDays,Car,ChartBarBig,Check,ChevronLeft,ChevronRight,Clapperboard,Download,GraduationCap,HeartPulse,Hourglass,House,LayoutGrid,Package,Pause,Pencil,Play,Plus,Receipt,ReceiptText,RotateCcw,ShieldCheck,SkipForward,Trash2,Undo2,Wifi,Zap,type LucideIcon} from 'lucide-react'
import {act,confirmAction,pop,report,rpc,toast,useHub} from './bridge'
import {dateKey} from './format'
import {Colors} from './Gaming'
import {dayName,daysUntil,digits,inDays,money,nth,readAmount} from './money'
import {AsyncButton,BadgeIcon,Button,Empty,Failed,Form,IconButton,Loading,Modal,PageTitle,PanelTitle,Toggle} from './shared'
import type {Accent,Bill} from './types'
import './bills.css'

type Total={currency:string;month:number;paid:number;left:number;late:number;perMonth:number;perYear:number;categories:{category:string;amount:number}[]}
type Day={id:string;date:string;state:'due'|'late'|'paid'|'skipped';amount:number;currency:string}
type View={today:string;totals:Total[];days:Day[];currencies:string[];currency:string}

const kinds:Record<string,[LucideIcon,string,Accent]>={home:[House,'Home','peach'],utilities:[Zap,'Power and water','peach'],phone:[Wifi,'Phone and internet','blue'],entertainment:[Clapperboard,'Entertainment','pink'],software:[LayoutGrid,'Apps and software','iris'],insurance:[ShieldCheck,'Insurance','aqua'],transport:[Car,'Transport','blue'],health:[HeartPulse,'Health','aqua'],learning:[GraduationCap,'Learning','iris'],other:[Package,'Other','iris']}
const kind=(key:string)=>kinds[key]??kinds.other
const repeats:Record<Bill['repeat'],string>={once:'Once',weekly:'Every week',monthly:'Every month',quarterly:'Every 3 months',yearly:'Every year'}
const ideas:Partial<Bill>[]=[{name:'Rent',category:'home',repeat:'monthly',auto:false,remind:3},{name:'Phone plan',category:'phone',repeat:'monthly'},{name:'Music streaming',category:'entertainment',repeat:'monthly'},{name:'Car insurance',category:'insurance',repeat:'yearly',remind:14}]
const capital=(text:string)=>text[0].toUpperCase()+text.slice(1)
const now=()=>{const d=new Date();return {year:d.getFullYear(),month:d.getMonth()+1}}

/** Totals come from Windows, where money is counted in exact cents. */
function useBills(year:number,month:number){
 const {state:{bills}}=useHub()
 const [view,set]=useState<View|null>(null),[error,setError]=useState(''),[day,setDay]=useState(()=>dateKey(new Date())),[tries,again]=useState(0)
 useEffect(()=>{const timer=window.setInterval(()=>setDay(dateKey(new Date())),1000);return ()=>clearInterval(timer)},[])
 useEffect(()=>{
   let old=false
   rpc<View>('bills.view',{year,month}).then(v=>{if(!old){set(v);setError('')}},e=>{if(!old)setError(e instanceof Error?e.message:'Try again.')})
   return ()=>{old=true}
 },[bills,year,month,day,tries])
 return {view,error,retry:()=>again(n=>n+1)}
}

export function BillDialog({item,idea}:{item?:Bill;idea?:Partial<Bill>}){
 const from=item??idea,today=dateKey(new Date())
 const [name,setName]=useState(from?.name??''),[currency,setCurrency]=useState(item?.currency??''),[amount,setAmount]=useState(item?item.amount.toFixed(digits(item.currency)):'')
 const [repeat,setRepeat]=useState<Bill['repeat']>(from?.repeat??'monthly'),[next,setNext]=useState(item?.next??today),[category,setCategory]=useState(from?.category??'entertainment')
 const [accent,setAccent]=useState<Accent|null>(item?.accent??null),[note,setNote]=useState(item?.note??''),[auto,setAuto]=useState(from?.auto??true)
 const [trying,setTrying]=useState(!!item?.trial&&item.trial>=today),[trial,setTrial]=useState(item?.trial&&item.trial>=today?item.trial:'')
 const [ask,setAsk]=useState(from?.remind!=null),[days,setDays]=useState(String(from?.remind??3))
 const [list,setList]=useState<string[]>([]),{bills}=useHub().state
 useEffect(()=>{rpc<View>('bills.view',now()).then(v=>{setList(v.currencies);setCurrency(c=>c||v.currency)}).catch(report)},[])
 const names=useMemo(()=>{const n=new Intl.DisplayNames('en-US',{type:'currency'});return list.map(c=>[c,n.of(c)??c]).sort((a,b)=>a[1].localeCompare(b[1]))},[list])
 const used=[...new Set([currency,...bills.items.map(b=>b.currency)])].filter(Boolean)
 const plain=currency?readAmount(amount,digits(currency)):null,ink=accent??kind(category)[2]
 const day=item?.next===next&&item.repeat!=='weekly'?item.day:+next.slice(8),ends=trying&&trial?trial:''
 async function save(){
   if(!plain)throw new Error(currency&&!digits(currency)?'Enter a whole amount, such as 1200.':'Enter an amount, such as 9.99.')
   if(ends&&ends>next)throw new Error('The first payment cannot be before the free trial ends.')
   await rpc('bills.save',{id:item?.id,name,amount:plain,currency,repeat,next,category,accent:ink,note,trial:ends,remind:ask?+days:null,auto})
   toast(item?'Bill saved':'Bill added')
 }
 const when=repeat==='once'?'once':repeat==='weekly'?'every '+(next?new Date(next+'T12:00:00Z').toLocaleDateString('en-US',{weekday:'long',timeZone:'UTC'}):'week'):repeat==='yearly'?'every year':(repeat==='monthly'?'every month':'every 3 months')+' on the '+nth(day)
 return <Modal title={item?'Edit bill':'New bill'} wide>
  <Form submit={item?'Save changes':'Add bill'} onSave={save} remove={item&&{label:'Delete bill',question:'Delete this bill and its history?',run:()=>rpc('bills.delete',{id:item.id})}}>
   <label className="field">Name<input data-focus required maxLength={80} placeholder="For example, Phone plan" value={name} onChange={e=>setName(e.target.value)}/></label>
   <div className="fields">
    <label className="field">Amount<input required inputMode="decimal" autoComplete="off" maxLength={18} placeholder={currency&&!digits(currency)?'1200':'9.99'} value={amount} onChange={e=>setAmount(e.target.value)}/></label>
    <label className="field">Currency<select value={currency} onChange={e=>setCurrency(e.target.value)}>
     {!currency&&<option value="">Loading</option>}{!!used.length&&<optgroup label="Used here">{used.map(c=><option key={c} value={c}>{c}</option>)}</optgroup>}
     <optgroup label="All currencies">{names.filter(([c])=>!used.includes(c)).map(([c,n])=><option key={c} value={c}>{n} ({c})</option>)}</optgroup></select></label>
    <label className="field">Repeats<select value={repeat} onChange={e=>setRepeat(e.target.value as Bill['repeat'])}>{Object.entries(repeats).map(([k,v])=><option key={k} value={k}>{v}</option>)}</select></label>
    <label className="field">Next payment<input type="date" required value={next} onChange={e=>setNext(e.target.value)}/></label>
   </div>
   {plain&&next&&<p className="hint billPreview" aria-live="polite"><strong>{money(+plain,currency)}</strong> {when}{repeat==='once'?' on ':', next on '}{dayName(next,today)}.{day>28&&/monthly|quarterly/.test(repeat)&&' Short months use their last day.'}</p>}
   <div className="fields">
    <label className="field">Category<select value={category} onChange={e=>setCategory(e.target.value)}>{Object.entries(kinds).map(([k,[,label]])=><option key={k} value={k}>{label}</option>)}</select></label>
    <div className="field">Color<Colors value={ink} set={setAccent}/></div>
   </div>
   <div>
    <Toggle label="Counts as paid by itself" sub="Turn this off for bills you pay by hand. They wait until you mark them." value={auto} onChange={setAuto}/>
    <Toggle label="Free trial" sub="Deskori warns you before it ends." value={trying} onChange={v=>{setTrying(v);if(v&&!trial)setTrial(next);if(v&&!item)setAsk(true)}}/>
    {trying&&<label className="field billExtra">Trial ends on<input type="date" required min={today} value={trial} onChange={e=>{setTrial(e.target.value);if(e.target.value>next)setNext(e.target.value)}}/></label>}
    <Toggle label="Remind me" sub={trying?'One message before the trial ends.':'One message for each payment, from 9 in the morning.'} value={ask} onChange={setAsk}/>
    {ask&&<label className="field billExtra">Days before<input type="number" required min={0} max={60} step={1} value={days} onChange={e=>setDays(e.target.value)}/></label>}
   </div>
   <label className="field">Note<textarea rows={2} maxLength={500} placeholder="Optional. Do not write passwords or card numbers here." value={note} onChange={e=>setNote(e.target.value)}/></label>
  </Form>
 </Modal>
}

const add=(idea?:Partial<Bill>)=>pop({kind:'bill',idea})
const edit=(item:Bill)=>pop({kind:'bill',item})
async function settle(b:Bill,skip=false){
 const due=b.next!
 if(await act(skip?'bills.skip':'bills.paid',{id:b.id,due}))toast(skip?'Payment skipped':'Marked as paid',b.name,false,undefined,{label:'Undo',run:()=>void act('bills.undo',{id:b.id,due})})
}
function Row({bill:b,today}:{bill:Bill;today:string}){
 const left=daysUntil(b.next!,today),trial=b.trial&&b.trial>=today
 return <div className="listRow billRow"><BadgeIcon icon={kind(b.category)[0]} color={b.accent}/>
  <button className="itemTitle grow" title={b.name+(b.note?'\n'+b.note:'')} onClick={()=>edit(b)}><h3 className="ellipsis">{b.name}</h3>
   <p><span className={left<0?'late':left<4?'soon':''}>{capital(inDays(b.next!,today))}</span><span className="ellipsis">{dayName(b.next!,today)} · {trial?'Free trial':repeats[b.repeat]}</span></p></button>
  <strong className="billAmount">{money(b.amount,b.currency)}</strong>
  <div className="billActions"><IconButton icon={Check} label={'Mark '+b.name+' as paid'} onClick={()=>settle(b)}/><IconButton icon={SkipForward} size={16} label={'Skip this payment of '+b.name} onClick={()=>settle(b,true)}/>
   <IconButton icon={Pause} size={16} label={'Pause '+b.name} onClick={()=>act('bills.pause',{id:b.id,value:true},'Bill paused')}/></div>
 </div>
}
/** One line per currency. Amounts in different currencies are never added up. */
function Totals({total:t,slim}:{total:Total;slim:boolean}){
 const show=(n:number)=>money(n,t.currency),share=t.month?t.paid/t.month*100:0
 return <section className={'panel billTotals'+(slim?' slim':'')} aria-label={'Totals in '+t.currency}>
  <div className="wide"><small>This month</small><div className="bigNumber">{show(t.month)}</div>
   <div className="billMeter" role="img" aria-label={show(t.paid)+' of '+show(t.month)+' is paid'}><i style={{width:share+'%'}}/></div>
   <p>{show(t.paid)} paid{t.late>0&&<span className="late"> · {show(t.late)} late from before</span>}</p></div>
  <div><small>Still to come</small><strong>{show(t.left)}</strong><p>until the month ends</p></div>
  <div><small>Per month</small><strong>{show(t.perMonth)}</strong><p>on average</p></div>
  <div><small>Per year</small><strong>{show(t.perYear)}</strong><p>for regular payments</p></div>
 </section>
}
function Shares({totals}:{totals:Total[]}){
 const some=totals.filter(t=>t.categories.length)
 if(!some.length)return null
 return <section className="panel"><PanelTitle title="Where it goes" icon={ChartBarBig}><small>Average per month</small></PanelTitle>
  {some.map(t=>{const most=t.categories[0].amount,all=t.categories.reduce((a,c)=>a+c.amount,0)
   return <div className="billShares" key={t.currency} role="list" aria-label={'Average per month by category in '+t.currency}>{some.length>1&&<h3 role="presentation">{t.currency}</h3>}
    {t.categories.map(c=>{const [Icon,label]=kind(c.category),part=Math.round(c.amount/all*100)
     return <div role="listitem" key={c.category} title={label+': '+money(c.amount,t.currency)+' a month, '+part+'% of all'}><Icon size={16}/><span className="ellipsis">{label}</span><strong>{money(c.amount,t.currency)}</strong><i style={{'--share':c.amount/most*100+'%'} as CSSProperties}/></div>})}
   </div>})}
 </section>
}
const states={due:'Planned',late:'Late',paid:'Paid',skipped:'Skipped'}
function MonthPanel({view,items,at,turn}:{view:View;items:Bill[];at:{year:number;month:number};turn:(by:number)=>void}){
 const {today,days}=view,[chosen,choose]=useState(today),grid=useRef<HTMLDivElement>(null)
 const key=(d:number)=>at.year+'-'+String(at.month).padStart(2,'0')+'-'+String(d).padStart(2,'0')
 const count=new Date(at.year,at.month,0).getDate(),before=(new Date(at.year,at.month-1,1).getDay()+6)%7
 const inMonth=chosen.startsWith(key(1).slice(0,7)),current=inMonth?+chosen.slice(8):today.startsWith(key(1).slice(0,7))?+today.slice(8):1
 const list=days.filter(d=>d.date===key(current)),title=new Date(at.year,at.month-1,1).toLocaleDateString('en-US',{month:'long',year:'numeric'})
 return <section className="panel"><PanelTitle title={title} icon={CalendarDays}><IconButton icon={ChevronLeft} label="Previous month" onClick={()=>turn(-1)}/><IconButton icon={ChevronRight} label="Next month" onClick={()=>turn(1)}/></PanelTitle>
  <div className="billMonth" ref={grid} role="group" aria-label={'Payments in '+title} onKeyDown={e=>{
    const by={ArrowLeft:-1,ArrowRight:1,ArrowUp:-7,ArrowDown:7}[e.key]
    if(!by)return
    e.preventDefault()
    const to=Math.min(count,Math.max(1,current+by));choose(key(to));grid.current?.querySelectorAll('button')[to-1]?.focus()}}>
   {['Mon','Tue','Wed','Thu','Fri','Sat','Sun'].map(n=><small key={n} aria-hidden="true">{n}</small>)}
   {Array.from({length:count},(_,i)=>{const day=key(i+1),some=days.filter(d=>d.date===day)
     return <button type="button" key={day} style={i?undefined:{gridColumnStart:before+1}} tabIndex={i+1===current?0:-1} aria-pressed={i+1===current} aria-current={day===today?'date':undefined} onClick={()=>choose(day)}
       aria-label={dayName(day,today)+(some.length?', '+some.length+(some.length===1?' payment':' payments'):'')}><b>{i+1}</b><span>{some.slice(0,3).map((d,n)=><i key={n} className={d.state+' ink-'+(items.find(b=>b.id===d.id)?.accent??'iris')}/>)}</span></button>})}
  </div>
  <div className="billDay" aria-live="polite"><small>{dayName(key(current),today)}</small>
   {list.length?list.map((d,i)=><div className="row" key={i}><span className="grow ellipsis">{items.find(b=>b.id===d.id)?.name}</span><small>{states[d.state]}</small><strong className={d.state==='skipped'?'gone':''}>{money(d.amount,d.currency)}</strong></div>):<p>No payments on this day</p>}</div>
 </section>
}
function Past({items,today}:{items:Bill[];today:string}){
 const [all,setAll]=useState(false)
 const past=items.flatMap(b=>(b.history??[]).map((h,i,list)=>({b,h,i,last:i===list.length-1}))).sort((a,b)=>b.h.due.localeCompare(a.h.due)||a.b.name.localeCompare(b.b.name)||b.i-a.i)
 if(!past.length)return null
 return <section className="panel"><PanelTitle title="Past payments" icon={ReceiptText}/>
  {past.slice(0,all?120:5).map(({b,h,i,last})=>{
   // One that would count by itself again at once can only change between paid and skipped.
   const open=last&&!b.paused&&!(b.auto&&h.due<today),flip=!(last&&past.some(p=>p.b===b&&p.i!==i&&p.h.due===h.due))
   return <div className="listRow billPast" key={b.id+i+h.due}><div className="grow"><h3 className="ellipsis" title={b.name}>{b.name}</h3><p>{dayName(h.due,today)} · {h.skipped?'Skipped':'Paid'}</p></div><strong className={'billAmount'+(h.skipped?' gone':'')}>{money(h.amount,h.currency)}</strong>
    {open?<IconButton icon={Undo2} size={16} label={'Undo '+b.name+', '+dayName(h.due,today)} onClick={()=>act('bills.undo',{id:b.id,due:h.due})}/>:
     <IconButton icon={h.skipped?Check:SkipForward} size={16} disabled={!flip} label={(h.skipped?'Change to paid: ':'Change to skipped: ')+b.name+', '+dayName(h.due,today)} onClick={()=>act('bills.flip',{id:b.id,due:h.due})}/>}</div>})}
  {past.length>5&&<div className="billMore"><Button small tone="quiet" aria-expanded={all} onClick={()=>setAll(!all)}>{all?'Show less':'Show '+(Math.min(120,past.length)-5)+' more'}</Button></div>}
 </section>
}
export function BillsPage(){
 const {state:{bills:{items}}}=useHub(),[at,setAt]=useState<{year:number;month:number}|null>(null),shown=at??now()
 const {view,error,retry}=useBills(shown.year,shown.month),today=view?.today??dateKey(new Date())
 const active=items.filter(b=>!b.paused&&b.next).sort((a,b)=>a.next!.localeCompare(b.next!)||a.name.localeCompare(b.name)),resting=items.filter(b=>b.paused||!b.next)
 const trials=active.filter(b=>b.trial&&b.trial>=today&&daysUntil(b.trial,today)<=14).sort((a,b)=>a.trial!.localeCompare(b.trial!))
 const turn=(by:number)=>{const d=new Date(shown.year,shown.month-1+by,1),next={year:d.getFullYear(),month:d.getMonth()+1},n=now();if(Math.abs(next.year-n.year)<=5)setAt(next.year===n.year&&next.month===n.month?null:next)}
 const remove=(b:Bill,title='Delete this bill?')=>confirmAction(title,'“'+b.name+'” and its past payments will be deleted. This cannot be undone.','Delete',()=>rpc('bills.delete',{id:b.id}),true)
 return <>
  <PageTitle title="Bills" sub="Your own list, only on this PC. Nothing is paid from here.">{items.length>0&&<AsyncButton icon={Download} run={async()=>{const file=await rpc<string|null>('bills.export');if(file)toast('Bills exported',file)}}>Export</AsyncButton>}<Button tone="primary" icon={Plus} onClick={()=>add()}>New bill</Button></PageTitle>
  {!items.length?<section className="panel"><Empty icon={Receipt} title="See what your months cost" sub="Add subscriptions and regular bills. Deskori adds them up and can tell you before a payment or the end of a free trial."/>
    <div className="billIdeas" role="group" aria-label="Examples to start from">{ideas.map(i=>{const [Icon,label,color]=kind(i.category!);return <button key={i.name} type="button" onClick={()=>add(i)}><BadgeIcon icon={Icon} color={color}/><span className="grow"><strong className="ellipsis">{i.name}</strong><small>{label} · {repeats[i.repeat!].toLowerCase()}</small></span><Plus size={16} className="muted"/></button>})}</div></section>:
  error&&!view?<section className="panel"><Failed error={error} retry={retry}/></section>:!view?<Loading label="Adding up"/>:
  <div className="stack">
   {trials.map(b=><section className="panel billTrial" key={b.id} aria-label={b.name+' free trial'}><BadgeIcon icon={Hourglass} color="peach"/><div className="grow"><h3>{b.name}: free trial ends {inDays(b.trial!,today)}</h3><p>{money(b.amount,b.currency)} on {dayName(b.next!,today)}. Cancel with the company before {dayName(b.trial!,today)} if you do not want to keep it.</p></div><Button small onClick={()=>remove(b,'Remove this bill?')}>I canceled it</Button></section>)}
   {view.totals.map((t,i)=><Totals key={t.currency} total={t} slim={i>0}/>)}
   <div className="billColumns">
    <div className="stack">
     <section className="panel"><PanelTitle title="Next payments" icon={Receipt}><span className="count">{active.length}</span></PanelTitle>
      {active.length?active.map(b=><Row key={b.id} bill={b} today={today}/>):<Empty compact icon={Receipt} title="Nothing planned" sub="Add a bill or bring a paused one back."/>}</section>
     {resting.length>0&&<section className="panel"><PanelTitle title="Paused and finished" icon={Pause}><span className="count">{resting.length}</span></PanelTitle>
      {resting.map(b=><div className="listRow" key={b.id}><BadgeIcon icon={kind(b.category)[0]} color="gray"/><div className="grow"><h3 className="ellipsis" title={b.name}>{b.name}</h3><p>{b.paused?'Paused · '+repeats[b.repeat]:'Finished'} · {money(b.amount,b.currency)}</p></div>
       {b.paused?<Button small icon={Play} aria-label={'Resume '+b.name} onClick={()=>act('bills.pause',{id:b.id,value:false},'Bill resumed')}>Resume</Button>:<Button small icon={RotateCcw} aria-label={'Plan '+b.name+' again'} onClick={()=>edit(b)}>Plan again</Button>}
       {b.paused&&<IconButton icon={Pencil} size={16} label={'Edit '+b.name} onClick={()=>edit(b)}/>}<IconButton icon={Trash2} size={16} className="dangerHover" label={'Delete '+b.name} onClick={()=>remove(b)}/></div>)}</section>}
     <Past items={items} today={today}/>
    </div>
    <div className="stack"><MonthPanel key={shown.year+'-'+shown.month} view={view} items={items} at={shown} turn={turn}/><Shares totals={view.totals}/></div>
   </div>
   <p className="hint">A year is counted as 52 weeks. Different currencies are never added together.</p>
  </div>}
 </>
}
