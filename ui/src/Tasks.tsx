import {memo,useEffect,useMemo,useRef,useState,type FormEvent,type KeyboardEvent,type PointerEvent,type ReactNode} from 'react'
import {AlarmClock,AlarmClockPlus,CalendarDays,Check,ChevronDown,ChevronRight,Circle,CircleAlert,CircleCheckBig,Flag,GripVertical,ListTodo,NotepadText,Pencil,Play,Plus,Repeat2,Sun,Sunrise,Tag,Trash2,X,type LucideIcon} from 'lucide-react'
import {act,confirmAction,go,markUnsaved,pop,rpc,snapshot,toast,useHub} from './bridge'
import {dateKey,due,time} from './format'
import {iconOf,useToday} from './Habits'
import {Button,CheckCircle,Empty,Form,IconButton,Modal,PageTitle,PanelTitle,SearchBox,Segments,Toggle,useNow} from './shared'
import {countOn,doneOn,planOn,plannedOn,shift,weekday} from './streaks'
import {dayName,forToday,fullDay,intervals,isLate,listsOf,parseTask,workday} from './todo'
import type {Habit,Interval,Reminder,Todo} from './types'
import './tasks.css'

type View='today'|'upcoming'|'all'|'done'
/** The last completed or deleted task, for Ctrl+Z after its message is gone. */
let undo:(()=>void)|null=null
function offer(message:string,detail:string,run:()=>Promise<unknown>){
 const once=()=>{if(undo===once)undo=null;void run()}
 undo=once
 toast(message,detail,false,undefined,{label:'Undo',run:once})
}
async function complete(t:Todo){
 if(await act('tasks.done',{id:t.id,value:true}))offer('Task completed',t.title,()=>act('tasks.done',{id:t.id,value:false}))
}
async function erase(t:Todo){
 const index=snapshot().state.tasks.items.findIndex(i=>i.id===t.id)
 if(await act('tasks.delete',{id:t.id}))offer('Task deleted',t.title,()=>act('tasks.restore',{task:t,index}))
}
async function focusOn(t:Todo){
 const {clock,settings}=snapshot().state
 if(clock)return toast('A timer is already running','Open the focus timer to end it first.',false,'focus')
 if(await act('timer',{action:'start',mode:'focus',minutes:settings.focusMinutes}))toast(settings.focusMinutes+' minutes of focus',t.title,false,'focus')
}
/** The morning of its day, when that is still to come. */
function remind(t:Todo){
 const at=t.due?new Date(t.due+'T09:00:00'):null
 pop({kind:'reminder',title:t.title,due:at&&+at>Date.now()?at:undefined})
}

type Step={id:string;text:string;done:boolean}
export function TaskDialog({item,today:fresh}:{item?:Todo;today?:boolean}){
 const {state:{tasks}}=useHub(),today=useToday(),lists=useMemo(()=>listsOf(tasks.items),[tasks])
 const [title,setTitle]=useState(item?.title??''),[note,setNote]=useState(item?.note??''),[day,setDay]=useState(item?.due??(fresh?today:'')),[repeat,setRepeat]=useState<Interval>(item?.repeat??'none')
 const [list,setList]=useState(item?.list??''),[important,setImportant]=useState(item?.important??false),[steps,setSteps]=useState<Step[]>(item?.steps??[])
 const box=useRef<HTMLDivElement>(null),serial=useRef(0)
 const pick=(value:string)=>{markUnsaved(true);setDay(value)}
 function focusStep(index:number){requestAnimationFrame(()=>box.current?.querySelectorAll<HTMLInputElement>('input')[index]?.focus())}
 function addStep(at=steps.length){if(steps.length>=30)return;setSteps([...steps.slice(0,at),{id:'new'+ ++serial.current,text:'',done:false},...steps.slice(at)]);focusStep(at)}
 function dropStep(at:number){markUnsaved(true);setSteps(steps.filter((_,i)=>i!==at));if(steps.length>1)focusStep(Math.max(0,at-1));else requestAnimationFrame(()=>box.current?.querySelector('button')?.focus())}
 const start=day||(repeat==='none'?'':today),first=repeat==='weekdays'&&start?workday(start):start
 async function save(){
   await rpc('tasks.save',{id:item?.id,title,note,due:day,repeat,list,important,steps:steps.filter(s=>s.text.trim()).map(s=>({id:s.id.startsWith('new')?'':s.id,text:s.text,done:s.done}))})
   toast(item?'Task saved':'Task added',first?dayName(first,today):undefined)
 }
 return <Modal title={item?'Edit task':'New task'} wide>
  <Form submit={item?'Save changes':'Add task'} onSave={save}>
   <label className="field">Task<input data-focus required maxLength={160} placeholder="What needs to be done?" value={title} onChange={e=>setTitle(e.target.value)}/></label>
   <div className="fields">
    <label className="field">Day<input type="date" min="2000-01-01" max="2199-12-31" value={day} onChange={e=>setDay(e.target.value)}/></label>
    <label className="field">Repeat<select value={repeat} onChange={e=>setRepeat(e.target.value as Interval)}>{Object.entries(intervals).map(([v,label])=><option key={v} value={v}>{label}</option>)}</select></label>
   </div>
   <div className="wrap taskDays"><Button small onClick={()=>pick(today)}>Today</Button><Button small onClick={()=>pick(shift(today,1))}>Tomorrow</Button><Button small onClick={()=>pick(shift(today,(8-weekday(today))%7||7))}>Next Monday</Button><Button small tone="quiet" disabled={!day} onClick={()=>pick('')}>No day</Button></div>
   {first!==day&&<p className="hint">Starts {dayName(first,today).replace(/^To/,'to')}.</p>}
   {repeat==='monthly'&&+(start.slice(8))>28&&<p className="hint">Shorter months use their last day.</p>}
   <label className="field">List<input list="taskLists" maxLength={40} autoComplete="off" placeholder="For example, Home" value={list} onChange={e=>setList(e.target.value)}/><datalist id="taskLists">{lists.map(l=><option key={l} value={l}/>)}</datalist></label>
   <div className="field">Steps<div className="stepFields" ref={box}>
     {steps.map((s,i)=><div className="row" key={s.id}><input aria-label={'Step '+(i+1)} maxLength={160} value={s.text} onChange={e=>setSteps(steps.map(x=>x===s?{...x,text:e.target.value}:x))} onKeyDown={e=>{
       if(e.nativeEvent.isComposing)return
       if(e.key==='Enter'&&!e.ctrlKey){e.preventDefault();if(s.text.trim())addStep(i+1)}
       else if(e.key==='Backspace'&&!s.text){e.preventDefault();dropStep(i)}
     }}/><IconButton icon={X} size={15} label={'Remove step '+(i+1)} onClick={()=>dropStep(i)}/></div>)}
     <Button small tone="quiet" icon={Plus} disabled={steps.length>=30} onClick={()=>addStep()}>Add a step</Button></div></div>
   <label className="field taskNote">Note<textarea rows={3} maxLength={2000} value={note} onChange={e=>setNote(e.target.value)}/></label>
   <Toggle icon={Flag} label="Important" value={important} onChange={setImportant}/>
  </Form>
 </Modal>
}

export function ListDialog({name}:{name:string}){
 const {state:{tasks}}=useHub(),[value,set]=useState(name),same=(a:string,b:string)=>a.toLowerCase()===b.trim().toLowerCase()
 const other=same(name,value)?undefined:tasks.items.find(t=>t.list&&same(t.list,value))?.list
 return <Modal title="Rename list">
  <Form submit={other?'Join lists':'Rename'} onSave={async()=>{await rpc('tasks.list',{list:name,name:value});toast(other?'Lists joined':'List renamed',other??value.trim())}}>
   <label className="field">Name<input data-focus required maxLength={40} autoComplete="off" value={value} onChange={e=>set(e.target.value)} onFocus={e=>e.target.select()}/></label>
   {other&&<p className="hint" role="status">There is already a list named {other}. Its tasks and these will be in one list.</p>}
  </Form>
 </Modal>
}

function Chip({icon:Icon,tone='',children}:{icon:LucideIcon;tone?:string;children:ReactNode}){return <span className={'taskChip '+tone}><Icon size={13}/><span className="ellipsis">{children}</span></span>}
/** Shows what was understood before anything is added. */
function QuickAdd({view,today}:{view:View;today:string}){
 const {state:{tasks}}=useHub()
 const [text,set]=useState(''),[busy,setBusy]=useState(false),input=useRef<HTMLInputElement>(null)
 const lists=useMemo(()=>listsOf(tasks.items),[tasks]),typed=useMemo(()=>text.trim()?parseTask(text,lists):null,[text,lists,today])
 const chosen=view==='today'&&!typed?.due,long=(typed?.title.length??0)>160
 async function add(e:FormEvent){
   e.preventDefault()
   if(!typed||long||busy)return
   setBusy(true)
   const {title,due,important,list,repeat}=typed
   if(await act('tasks.save',{title,note:'',due,important,list,repeat,steps:[],today:chosen})){
     set('')
     const shown=view==='all'||(view==='today'?chosen||due<=today:due>today)
     if(!shown)toast('Task added',due?dayName(due,today):'No day. You find it under All.')
   }
   setBusy(false);input.current?.focus()
 }
 return <form className="panel quickTask" onSubmit={add}>
  <div className="row"><Plus size={19}/><input ref={input} aria-label="Add a task" aria-describedby="taskRead" autoComplete="off" maxLength={160} placeholder="Add a task" value={text} onChange={e=>set(e.target.value)}/>
   <Button type="submit" small tone="primary" disabled={!typed||long||busy}>Add</Button></div>
  <div className="taskRead" id="taskRead" aria-live="polite">{typed?<>
    <strong className="ellipsis">{typed.title}</strong>
    <Chip icon={CalendarDays} tone={typed.due?'on':''}>{typed.due?dayName(typed.due,today):chosen?'For today':'No day'}</Chip>
    {typed.repeat!=='none'&&<Chip icon={Repeat2} tone="on">{intervals[typed.repeat]}</Chip>}
    {typed.important&&<Chip icon={Flag} tone="flagged">Important</Chip>}
    {typed.list&&<Chip icon={Tag} tone="on">{typed.list}</Chip>}
    {typed.unread&&<span className="taskUnread">Deskori cannot repeat a task “{typed.unread.toLowerCase()}”. The words stay in the title.</span>}
    {long&&<span className="errorText">This is too long for a title.</span>}
   </>:text.trim()?<span>Add a few words for the task itself.</span>:<span>Try “Pay rent friday”. Add ! for important and #home for a list.</span>}</div>
  {typed?.timed&&<div className="taskTimed"><AlarmClock size={15}/><span className="grow">Tasks have a day but do not ring. For {time(typed.timed.due,snapshot().state.settings.use24Hour)}, use a reminder.</span><Button small onClick={()=>pop({kind:'reminder',title:typed.timed!.title,due:typed.timed!.due})}>Set a reminder</Button></div>}
 </form>
}

/** Only drawn again when the task changes. New PC readings arrive every few seconds. */
const TaskRow=memo(function TaskRow({item:t,today,list,day,mark}:{item:Todo;today:string;list:boolean;day:string;mark:string}){
 const [open,setOpen]=useState(false)
 const late=isLate(t,today),done=t.steps.filter(s=>s.done).length,dated=!!t.due&&t.due<=today,chosen=!dated&&!!t.planned&&t.planned<=today,shown=t.due!==day?t.due:null
 return <div className={'taskRow '+mark} data-task={t.id}>
  <div className="taskLine">
   <button type="button" className="grip" data-grip={t.id} aria-label={'Move '+t.title} title="Drag, or press the up and down arrow keys"><GripVertical size={16}/></button>
   <CheckCircle done={false} label={'Complete '+t.title} onClick={()=>void complete(t)}/>
   <button type="button" className="itemTitle grow" title={t.title} onClick={()=>pop({kind:'task',item:t})}><h3><span className="ellipsis">{t.title}</span>{t.important&&<Flag size={14} className="flagged" role="img" aria-label="Important"/>}</h3>
    {(shown||chosen&&day!==today||t.repeat!=='none'||t.note||list&&t.list)&&<p>{shown&&<span className={late?'late':''}>{late&&<CircleAlert size={13}/>}{late?'Due '+dayName(shown,today).replace('Yesterday','yesterday'):dayName(shown,today)}</span>}
     {chosen&&day!==today&&<span><Sun size={13}/>In Today</span>}
     {t.repeat!=='none'&&<span title={intervals[t.repeat]}><Repeat2 size={13} role="img" aria-label={intervals[t.repeat]}/></span>}{t.note&&<span title={t.note}><NotepadText size={13} role="img" aria-label="Has a note"/></span>}
     {list&&t.list&&<span className="taskList"><Tag size={12}/><span className="ellipsis">{t.list}</span></span>}</p>}</button>
   <div className="taskTools">
    <IconButton icon={Flag} size={16} className={t.important?'on':''} label={t.important?'Not important':'Mark as important'} onClick={()=>act('tasks.important',{id:t.id,value:!t.important})}/>
    <IconButton icon={Sun} className={chosen?'on':''} disabled={dated} label={dated?'Already in Today':chosen?'Remove from Today':'Choose for today'} onClick={()=>act('tasks.today',{id:t.id,value:!chosen})}/>
    <IconButton icon={Play} size={16} label="Start focus timer" onClick={()=>void focusOn(t)}/>
    <IconButton icon={AlarmClockPlus} size={16} label="Set a reminder" onClick={()=>remind(t)}/>
    <IconButton icon={Trash2} size={16} className="dangerHover" label="Delete task" onClick={()=>void erase(t)}/>
   </div>
   {t.steps.length>0&&<button type="button" className="stepCount" aria-expanded={open} aria-label={'Steps of '+t.title+', '+done+' of '+t.steps.length+' done'} onClick={()=>setOpen(!open)}>{done}/{t.steps.length}<ChevronDown size={14}/></button>}
  </div>
  {open&&t.steps.length>0&&<div className="taskSteps">{t.steps.map(s=><button type="button" role="checkbox" aria-checked={s.done} className="noteCheck" key={s.id} onClick={()=>act('tasks.step',{id:t.id,step:s.id,value:!s.done})}><i>{s.done&&<Check size={12}/>}</i><span>{s.text}</span></button>)}</div>}
 </div>
})
type Drop={id:string;to:string;after:boolean}
/** "day" is what the heading already says. Rows that can be put in order with the mouse, a finger or the arrow keys. */
function TaskList({items,today,list=true,day=''}:{items:Todo[];today:string;list?:boolean;day?:string}){
 const box=useRef<HTMLDivElement>(null),busy=useRef(false),[drop,setDrop]=useState<Drop|null>(null),[said,say]=useState('')
 const rows=()=>[...box.current!.children].filter((e):e is HTMLElement=>e instanceof HTMLElement&&!!e.dataset.task)
 const gripOf=(target:EventTarget)=>(target as Element).closest<HTMLElement>('[data-grip]')
 function down(e:PointerEvent){
   const grip=gripOf(e.target)
   if(!grip||e.button)return
   grip.setPointerCapture(e.pointerId);setDrop({id:grip.dataset.grip!,to:grip.dataset.grip!,after:false})
 }
 function move(e:PointerEvent){
   if(!drop)return
   const main=box.current!.closest('main')!,edge=main.getBoundingClientRect()
   if(e.clientY<edge.top+40)main.scrollBy(0,-14);else if(e.clientY>edge.bottom-40)main.scrollBy(0,14)
   const all=rows(),next=all.find(r=>{const b=r.getBoundingClientRect();return e.clientY<b.top+b.height/2}),to=next??all.at(-1)
   if(to&&(to.dataset.task!==drop.to||drop.after===!!next))setDrop({id:drop.id,to:to.dataset.task!,after:!next})
 }
 function up(){
   if(!drop)return
   setDrop(null)
   if(drop.to!==drop.id)void act('tasks.move',drop)
 }
 async function key(e:KeyboardEvent){
   if(e.key==='Escape'&&drop){setDrop(null);return}
   const grip=gripOf(e.target),by=e.key==='ArrowUp'?-1:e.key==='ArrowDown'?1:0
   if(!grip||!by)return
   e.preventDefault()
   const id=grip.dataset.grip!,at=items.findIndex(t=>t.id===id),to=items[at+by]
   if(!to||busy.current)return
   busy.current=true
   const moved=await act('tasks.move',{id,to:to.id,after:by>0})
   busy.current=false
   if(moved)say(items[at].title+' is now '+(at+by+1)+' of '+items.length)
   // The row moved in the page, which can drop the focus.
   requestAnimationFrame(()=>{const same=box.current?.querySelector<HTMLElement>('[data-grip="'+CSS.escape(id)+'"]');same?.focus();same?.scrollIntoView({block:'nearest'})})
 }
 return <div ref={box} className={'taskRows'+(drop?' dragging':'')} onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={()=>setDrop(null)} onKeyDown={key}>
  {items.map(t=><TaskRow key={t.id} item={t} today={today} list={list} day={day} mark={!drop?'':drop.id===t.id?'held':drop.to===t.id?drop.after?'dropAfter':'dropBefore':''}/>)}
  <span className="srOnly" role="status">{said}</span>
 </div>
}

type Moment={id:string;at:number;icon:LucideIcon;ink:string;title:string;kind:string;done:boolean;late?:boolean;open:()=>void}
/** Reminders and habits with a time in order, everything else below. */
function YourDay({today,openDone}:{today:string;openDone:()=>void}){
 const {state:{tasks,habits,reminders,settings:{use24Hour}}}=useHub(),now=useNow()
 const {timed,loose}=useMemo(()=>{
   const midnight=new Date(today+'T00:00:00')
   const fromReminder=(r:Reminder):Moment=>({id:r.id,at:Date.parse(due(r)),icon:AlarmClock,ink:'peach',title:r.title,kind:'Reminder',done:r.done,open:()=>go('reminders')})
   const fromHabit=(h:Habit):Moment=>{
     const {target}=planOn(h,today),[hour,minute]=(h.nudge??'0:0').split(':').map(Number)
     return {id:h.id,at:h.nudge?new Date(midnight).setHours(hour,minute):0,icon:iconOf(h),ink:h.accent,title:h.name,kind:'Habit'+(target>1?', '+countOn(h,today)+' of '+target:''),done:doneOn(h,today),open:()=>go('habits')}}
   const fromTask=(t:Todo):Moment=>({id:t.id,at:0,icon:CircleCheckBig,ink:'iris',title:t.title,kind:'Task',done:!!t.done,open:t.done?openDone:()=>pop({kind:'task',item:t})})
   const planned=habits.filter(h=>!h.archived&&plannedOn(h,today))
   // Overdue reminders of earlier days are still waiting, so they come first.
   const rings=reminders.filter(r=>{const day=dateKey(new Date(due(r)));return day===today||!r.done&&day<today})
   return {timed:[...rings.map(fromReminder),...planned.filter(h=>h.nudge).map(fromHabit)].sort((a,b)=>a.at-b.at),
     loose:[...tasks.items.filter(t=>forToday(t,today)||t.done&&dateKey(new Date(t.done))===today).map(fromTask),...planned.filter(h=>!h.nudge).map(fromHabit)].sort((a,b)=>Number(a.done)-Number(b.done))}
 },[tasks,habits,reminders,today])
 const row=(m:Moment)=>{
   const late=m.kind==='Reminder'&&!m.done&&m.at<=now,old=m.at&&dateKey(new Date(m.at))<today
   return <button type="button" key={m.id} className={'moment ink-'+m.ink+(m.done?' done':'')} title={m.title} onClick={m.open}>
    {m.at?<time className={late?'late':''}>{old?dayName(dateKey(new Date(m.at)),today):time(m.at,use24Hour)}</time>:null}<i>{m.done?<Check size={13} strokeWidth={2.6}/>:<m.icon size={14}/>}</i>
    <span className="grow"><strong className="ellipsis">{m.title}</strong><small>{m.kind}{m.done&&', done'}</small></span></button>}
 const passed=timed.filter(m=>m.at<=now)
 return <section className="panel yourDay" aria-label="Your day">
  <PanelTitle title="Your day" icon={Sunrise}/>
  {timed.length+loose.length===0?<Empty compact icon={Sun} title="A free day" sub="Reminders, habits and tasks for today show up here."/>:<>
   {timed.length>0&&<div className="moments">{passed.map(row)}<div className="nowLine"><time>{time(now,use24Hour)}</time><i/></div>{timed.slice(passed.length).map(row)}</div>}
   {loose.length>0&&<><h3 className="dayPart">Any time</h3><div className="moments loose">{loose.slice(0,8).map(row)}</div>{loose.length>8&&<p className="moreToday">and {loose.length-8} more</p>}</>}
  </>}
 </section>
}

function DoneRow({item:t,today}:{item:Todo;today:string}){
 return <div className="taskRow done"><div className="taskLine"><CheckCircle done label={'Reopen '+t.title} onClick={()=>act('tasks.done',{id:t.id,value:false},'Task reopened')}/>
  <div className="itemTitle grow" title={t.title}><h3 className="ellipsis">{t.title}</h3><p>{dayName(dateKey(new Date(t.done!)),today)}{t.list&&' · '+t.list}</p></div>
  <IconButton icon={Trash2} size={16} className="dangerHover" label={'Delete '+t.title} onClick={()=>void erase(t)}/></div></div>
}
const count=(n:number)=><span className="count">{n}</span>
export function TasksPage(){
 const {state:{tasks}}=useHub(),today=useToday()
 const [view,setView]=useState<View>('today'),[query,setQuery]=useState('')
 useEffect(()=>{
   const key=(e:globalThis.KeyboardEvent)=>{
     if(!e.ctrlKey||e.altKey||e.shiftKey||e.key.toLowerCase()!=='z'||!undo||snapshot().dialog||(e.target as Element).closest('input,textarea'))return
     e.preventDefault();undo()
   }
   window.addEventListener('keydown',key);return ()=>window.removeEventListener('keydown',key)
 },[])
 const {open,late,rest,days,lists,done,total}=useMemo(()=>{
   const q=query.trim().toLowerCase(),found=tasks.items.filter(t=>view==='today'||(t.title+' '+t.note+' '+t.list+' '+t.steps.map(s=>s.text).join(' ')).toLowerCase().includes(q))
   const open=found.filter(t=>!t.done),now=tasks.items.filter(t=>forToday(t,today)),later=new Map<string,Todo[]>(),lists=new Map<string,Todo[]>()
   for(const t of open){if(t.due&&t.due>today)later.set(t.due,[...later.get(t.due)??[],t]);lists.set(t.list,[...lists.get(t.list)??[],t])}
   return {open,total:tasks.items.filter(t=>t.done).length,late:now.filter(t=>isLate(t,today)),rest:now.filter(t=>!isLate(t,today)),days:[...later].sort(([a],[b])=>a<b?-1:1),
     lists:[...lists].sort(([a],[b])=>Number(!a)-Number(!b)||a.localeCompare(b)),done:found.filter(t=>t.done).sort((a,b)=>Date.parse(b.done!)-Date.parse(a.done!))}
 },[tasks,today,query,view])
 const waiting=late.length+rest.length,none=!tasks.items.some(t=>!t.done)
 const sub=waiting?waiting+(waiting===1?' task':' tasks')+' for today'+(late.length?', '+late.length+' overdue':''):none?'Things to do, without an alarm.':'Nothing left for today.'
 const add=()=>pop({kind:'task',today:view==='today'})
 const empty=(icon:LucideIcon,title:string,text:string)=>query&&view!=='today'?<section className="panel"><Empty icon={icon} title="No matching tasks" sub="Try another search."/></section>:<section className="panel"><Empty icon={icon} title={title} sub={text}/></section>
 return <>
  <PageTitle title="Tasks" sub={sub}><Button tone="primary" icon={Plus} onClick={add}>New task</Button></PageTitle>
  <div className="toolbar"><Segments<View> label="Tasks to show" value={view} set={v=>{setView(v);setQuery('')}} items={[['today','Today'],['upcoming','Upcoming'],['all','All'],['done','Done']]}/>
   {view!=='today'&&<SearchBox placeholder="Search tasks" value={query} set={setQuery}/>}</div>
  <div className={view==='today'?'taskColumns':'stack'}>
   <div className="stack">
    {view!=='done'&&<QuickAdd view={view} today={today}/>}
    {view==='today'&&<>
     {late.length>0&&<section className="panel"><PanelTitle title="Overdue" icon={CircleAlert}>{count(late.length)}</PanelTitle><TaskList items={late} today={today}/></section>}
     {rest.length>0&&<section className="panel"><PanelTitle title="Today" icon={Sun}>{count(rest.length)}</PanelTitle><TaskList items={rest} today={today} day={today}/></section>}
     {!waiting&&empty(Sun,none?'What needs to be done?':'All clear for today',none?'Type it above. Give it a day, a list or a few steps, or just get it out of your head.':'Pick something from All with the sun button, or enjoy the free time.')}</>}
    {view==='upcoming'&&(days.length?<section className="panel taskDaysPanel">{days.map(([day,items])=><div key={day} role="group" aria-label={fullDay(day,today)}><h2>{fullDay(day,today)}</h2><TaskList items={items} today={today} day={day}/></div>)}</section>:empty(CalendarDays,'Nothing ahead','Tasks with a day after today appear here.'))}
    {view==='all'&&(open.length?lists.map(([name,items])=><section className="panel" key={name}><PanelTitle title={name||(lists.length>1?'No list':'Tasks')} icon={name?Tag:ListTodo}>{count(items.length)}{name&&<IconButton icon={Pencil} size={15} label={'Rename list '+name} onClick={()=>pop({kind:'taskList',name})}/>}</PanelTitle><TaskList items={items} today={today} list={false}/></section>):empty(ListTodo,'No open tasks','Add one above. Write #home to put it in a list.'))}
    {view==='done'&&(done.length?<section className="panel"><PanelTitle title="Done" icon={CircleCheckBig}>{count(done.length)}<Button small tone="quiet" onClick={()=>confirmAction('Clear completed tasks?',(total===1?'The completed task':'All '+total+' completed tasks')+' will be deleted. This cannot be undone.','Clear',async()=>{await rpc('tasks.clear');undo=null},true)}>Clear</Button></PanelTitle>{done.map(t=><DoneRow key={t.id} item={t} today={today}/>)}</section>:empty(CircleCheckBig,'Nothing completed yet','Tasks you check off appear here.'))}
   </div>
   {view==='today'&&<YourDay today={today} openDone={()=>setView('done')}/>}
  </div>
 </>
}
/** One row on the overview with what is left for today. */
export function TaskStrip({max=4}:{max?:number}){
 const {state:{tasks}}=useHub(),today=useToday()
 if(!tasks.items.some(t=>!t.done))return null
 const list=tasks.items.filter(t=>forToday(t,today)),shown=list.slice(0,max)
 return <section className="panel taskStrip" aria-label="Tasks">
  <button className="heading" onClick={()=>go('tasks')}><h2>Tasks</h2><ChevronRight className="muted" size={16}/></button>
  {list.length?<span className="amount">{list.length} left</span>:<p>Nothing left for today</p>}
  <div className="taskChips">{shown.map(t=><button type="button" key={t.id} role="checkbox" aria-checked={false} aria-label={t.title} title={t.title} style={{flexShrink:t.title.length**3}} onClick={()=>void complete(t)}><Circle size={15} className={t.important?'flagged':''}/><span className="ellipsis">{t.title}</span></button>)}</div>
  {list.length>shown.length&&<Button small tone="quiet" onClick={()=>go('tasks')}>{list.length-shown.length} more</Button>}
  <IconButton icon={Plus} label="New task" className="plus" onClick={()=>pop({kind:'task',today:true})}/>
 </section>
}
