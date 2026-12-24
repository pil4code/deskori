import {useState} from 'react'
import {AlarmClock,CalendarCheck2,CalendarDays,Check,Clock3,ListChecks,Plus,Repeat2,Trash2} from 'lucide-react'
import {act,confirmAction,markUnsaved,pop,rpc,toast,useHub} from './bridge'
import {parseReminder} from './smart'
import {dateKey,due,sorted,timeKey,when} from './format'
import {Button,CheckCircle,Empty,Form,IconButton,Modal,PageTitle,PanelTitle,SearchBox,Segments,TimeField} from './shared'
import type {Reminder} from './types'
import {CalendarView} from './Calendar'

const intervals={none:'Does not repeat',daily:'Every day',weekdays:'Weekdays',weekly:'Every week'}
const add=()=>pop({kind:'reminder'})
function future(minutes:number){
 const result=new Date(Date.now()+minutes*60000)
 result.setSeconds(0,0)
 return result
}
function tomorrow(){
 const d=new Date();d.setDate(d.getDate()+1);d.setHours(9,0,0,0)
 return d
}
export function ReminderDialog({item,title:prefill,due:start}:{item?:Reminder;title?:string;due?:Date}){
 const initial=item&&new Date(item.due).getTime()>Date.now()?new Date(item.due):start??future(30)
 const [title,setTitle]=useState(item?.title||prefill||'')
 const [date,setDate]=useState(dateKey(initial)),[time,setTime]=useState(timeKey(initial))
 const [repeat,setRepeat]=useState<Reminder['repeat']>(item?.repeat??'none')
 function change(d:Date){markUnsaved(true);setDate(dateKey(d));setTime(timeKey(d))}
 const use24=useHub().state.settings.use24Hour
 async function save(){
   const value=new Date(date+'T'+time+':00')
   if(isNaN(+value)||value.getTime()<=Date.now())throw new Error('Choose a date and time in the future.')
   if(timeKey(value)!==time)throw new Error('This time is skipped when clocks change. Choose another time.')
   await rpc('reminder.save',{id:item?.id,title,due:value.toISOString(),repeat})
   toast(item?'Reminder updated':'Reminder set',when(value.getTime(),use24))
 }
 const typed=parseReminder(title)
 return <Modal title={item?'Edit reminder':'New reminder'}>
   <Form submit={item?'Save changes':'Set reminder'} onSave={save}>
     <label className="field">Reminder<input data-focus required maxLength={160} placeholder="What should I remind you about?" value={title} onChange={e=>setTitle(e.target.value)}/></label>
     {typed&&<div><Button small icon={CalendarCheck2} onClick={()=>{setTitle(typed.title);change(typed.due)}}>Use {when(typed.due.getTime(),use24)}</Button></div>}
     <div className="fields">
       <label className="field">Date<input required type="date" min={dateKey(new Date())} value={date} onChange={e=>setDate(e.target.value)}/></label>
       <label className="field">Time<TimeField value={time} set={setTime}/></label>
     </div>
     <div className="wrap quickTimes">
       <Button small onClick={()=>change(future(10))}>In 10 min</Button><Button small onClick={()=>change(future(60))}>In 1 hour</Button><Button small onClick={()=>change(tomorrow())}>Tomorrow at {use24?'09:00':'9 AM'}</Button>
     </div>
     <label className="field">Repeat<select value={repeat} onChange={e=>setRepeat(e.target.value as Reminder['repeat'])}>{Object.entries(intervals).map(([v,label])=><option key={v} value={v}>{label}</option>)}</select></label>
     <p className="hint">Keep Deskori open or in the tray for on-time alerts. Missed reminders appear when you reopen it.</p>
   </Form>
 </Modal>
}

function ReminderRow({item:r,compact=false}:{item:Reminder;compact?:boolean}){
 const {state:{settings}}=useHub()
 const d=due(r)
 const late=!r.done && Date.parse(d)<=Date.now()
 const edit=()=>pop({kind:'reminder',item:r})
 function remove(){confirmAction('Delete reminder?',r.title,'Delete',()=>rpc('reminder.delete',{id:r.id}),true)}
 return <div className={'reminderRow'+(r.done?' done':'')+(compact?' compactRow':'')}>
   <CheckCircle label={r.done?'Reopen reminder':r.repeat==='none'?'Complete reminder':'Finish recurring reminder'} done={r.done} onClick={()=>act('reminder.done',{id:r.id})}/>
   <button className="itemTitle grow" onClick={edit} title={r.title}>
      <h3 className="ellipsis">{r.title}</h3>
      <p className={late?'late':''}>{r.snoozeUntil&&<Clock3 size={13}/>}{when(d,settings.use24Hour)}
        {r.repeat!=='none'&&<><Repeat2 size={13}/>{!compact&&intervals[r.repeat]}</>}</p>
   </button>
   {!compact&&late&&<Button small onClick={()=>act('reminder.snooze',{id:r.id,minutes:10},'Snoozed for 10 minutes')}>Snooze 10 min</Button>}
   {!compact&&<IconButton icon={Trash2} className="dangerHover" label="Delete reminder" onClick={remove}/>}
 </div>
}
export function Upcoming(){
 const {state}=useHub()
 const list=sorted(state.reminders.filter(r=>!r.done))
 return <section className="panel upcoming">
   <PanelTitle title="Reminders" page="reminders"><IconButton icon={Plus} label="New reminder" className="plus" onClick={add}/></PanelTitle>
   {list.length?<div className="miniList">{list.slice(0,3).map(r=><ReminderRow key={r.id} item={r} compact/>)}</div>:
     <button className="emptyUpcoming" onClick={add}><span className="calendarArt"><CalendarCheck2 size={26}/></span><span><strong>Nothing coming up</strong><small>Add a reminder</small></span></button>}
 </section>
}

export function RemindersPage(){
 const {state:{reminders}}=useHub()
 const [tab,setTab]=useState<'upcoming'|'calendar'|'done'>('upcoming'),[query,setQuery]=useState('')
 const total=reminders.filter(r=>!r.done).length
 const list=sorted(reminders.filter(r=>r.done===(tab==='done')&&r.title.toLowerCase().includes(query.trim().toLowerCase())))
 const now=new Date()
 const groups:[string,Reminder[]][]=tab==='done'?[['Completed',list]]:[
   ['Overdue',list.filter(r=>+new Date(due(r))<=+now)],
   ['Today',list.filter(r=>+new Date(due(r))>+now&&dateKey(new Date(due(r)))===dateKey(now))],
   ['Later',list.filter(r=>dateKey(new Date(due(r)))>dateKey(now))],
 ]
 return <>
  <PageTitle title="Reminders" sub={total===0?'Your schedule is clear.':total+' active reminder'+(total===1?'':'s')}><Button tone="primary" icon={Plus} onClick={add}>New reminder</Button></PageTitle>
  <div className="toolbar">
    <Segments value={tab} set={setTab} label="Reminder status" items={[['upcoming','Upcoming'],['calendar','Calendar'],['done','Completed']]}/>
    {tab!=='calendar'&&<SearchBox placeholder="Search reminders" value={query} set={setQuery}/>}
  </div>
  {tab==='calendar'?<CalendarView/>:<div className="stack">
   {groups.map(([label,items])=>items.length>0&&<section className="panel" key={label}>
     <PanelTitle title={label} icon={label==='Overdue'?AlarmClock:label==='Completed'?Check:CalendarDays}><span className="count">{items.length}</span></PanelTitle>
     {items.map(item=><ReminderRow key={item.id} item={item}/>)}
   </section>)}
   {!list.length&&<section className="panel"><Empty icon={tab==='done'?ListChecks:CalendarCheck2} title={query?'No matching reminders':tab==='done'?'No completed reminders':'Nothing coming up'}
     sub={query?'Try another search.':tab==='done'?'Checked reminders appear here.':'Set a time for a task or make it a routine.'}>
       {!query&&tab!=='done'&&<Button icon={Plus} onClick={add}>Add reminder</Button>}
   </Empty></section>}
  </div>}
 </>
}
