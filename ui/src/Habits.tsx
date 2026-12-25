import {memo,useEffect,useMemo,useState,type CSSProperties} from 'react'
import {Archive,ArchiveRestore,BookOpen,Brain,Check,ChevronDown,ChevronRight,ChevronUp,Droplets,Dumbbell,Flame,Footprints,Heart,Leaf,Minus,Moon,Music,Pencil,PenLine,Pill,Plus,Trash2,type LucideIcon} from 'lucide-react'
import {act,confirmAction,go,pop,rpc,toast,useHub} from './bridge'
import {dateKey,time} from './format'
import {Colors} from './Gaming'
import {countOn,doneOn,heatmap,planOn,plannedOn,shift,stats,weekday} from './streaks'
import {BadgeIcon,Button,Empty,Form,IconButton,Modal,PageTitle,PanelTitle,TimeField,Toggle} from './shared'
import type {Accent,Habit} from './types'
import './habits.css'

const icons:Record<string,[LucideIcon,string]>={flame:[Flame,'Flame'],water:[Droplets,'Water'],book:[BookOpen,'Book'],walk:[Footprints,'Walk'],gym:[Dumbbell,'Gym'],sleep:[Moon,'Sleep'],pill:[Pill,'Pill'],heart:[Heart,'Heart'],music:[Music,'Music'],leaf:[Leaf,'Leaf'],pen:[PenLine,'Pen'],brain:[Brain,'Mind']}
export const iconOf=(h:Habit)=>(icons[h.icon]??icons.flame)[0]
const dayNames=['Sunday','Monday','Tuesday','Wednesday','Thursday','Friday','Saturday'],week=[1,2,3,4,5,6,0]
const longDay=(day:string)=>new Date(day+'T12:00:00Z').toLocaleDateString('en-US',{weekday:'long',month:'long',day:'numeric',timeZone:'UTC'})
function dayText(days:number[]){
 if(days.length===7)return 'Every day'
 if(days.length===5&&!days.includes(0)&&!days.includes(6))return 'Weekdays'
 if(days.length===2&&days.includes(0)&&days.includes(6))return 'Weekends'
 return week.filter(d=>days.includes(d)).map(d=>dayNames[d].slice(0,3)).join(', ')
}
const clock=(value:string,use24Hour:boolean)=>{const [h,m]=value.split(':').map(Number);return time(new Date(2026,0,1,h,m),use24Hour)}
/** The local date. It moves on by itself at midnight, after sleep and when the time zone changes. */
export function useToday(){
 const [today,set]=useState(()=>dateKey(new Date()))
 useEffect(()=>{const look=()=>set(dateKey(new Date())),timer=window.setInterval(look,1000);look();return ()=>clearInterval(timer)},[])
 return today
}
const add=()=>pop({kind:'habit'})
const tick=(h:Habit,date:string,change:{done:boolean}|{by:number})=>act('habit.tick',{id:h.id,date,...change})

export function HabitDialog({item}:{item?:Habit}){
 const use24=useHub().state.settings.use24Hour,plan=item?.plans.at(-1)
 const [name,setName]=useState(item?.name??''),[icon,setIcon]=useState(item?.icon??'flame'),[accent,setAccent]=useState<Accent>(item?.accent??'iris')
 const [days,setDays]=useState(plan?.days??[0,1,2,3,4,5,6]),[target,setTarget]=useState(String(plan?.target??1))
 const [nudge,setNudge]=useState(!!item?.nudge),[at,setAt]=useState(item?.nudge??'18:00')
 async function save(){
   if(!days.length)throw new Error('Choose at least one day.')
   await rpc('habit.save',{id:item?.id,name,icon,accent,days,target:+target,nudge:nudge?at:''})
   toast(item?'Habit saved':'Habit added')
 }
 return <Modal title={item?'Edit habit':'New habit'} wide>
  <Form submit={item?'Save changes':'Add habit'} onSave={save} remove={item&&{label:'Delete habit',question:'Delete this habit and its history?',run:()=>rpc('habit.delete',{id:item.id})}}>
   <label className="field">Name<input data-focus required maxLength={60} placeholder="For example, Drink water" value={name} onChange={e=>setName(e.target.value)}/></label>
   <div className="field">Icon<div className={'habitIcons ink-'+accent} role="group" aria-label="Icon">{Object.entries(icons).map(([key,[Icon,label]])=><button type="button" key={key} title={label} aria-label={label} aria-pressed={icon===key} onClick={()=>setIcon(key)}><Icon size={18}/></button>)}</div></div>
   <div className="field">Color<Colors value={accent} set={setAccent}/></div>
   <div className="fields habitFields">
    <div className="field">Days<div className="dayPicker" role="group" aria-label="Days">{week.map(d=><button key={d} type="button" aria-label={dayNames[d]} aria-pressed={days.includes(d)} onClick={()=>setDays(days.includes(d)?days.filter(x=>x!==d):[...days,d])}>{dayNames[d][0]}</button>)}</div></div>
    <label className="field">Times a day<input type="number" required min={1} max={99} step={1} value={target} onChange={e=>setTarget(e.target.value)}/></label>
   </div>
   <Toggle label="Nudge me" sub="One message a day, only if it is not done yet. Quiet mode hides it." value={nudge} onChange={setNudge}/>
   {nudge&&<label className="field nudgeTime">Nudge at<TimeField value={at} set={setAt}/></label>}
   {item&&<p className="hint">New days or goals count from today. Earlier days stay as they are.</p>}
   {!item&&nudge&&at&&at<=nowTime()&&<p className="hint">{clock(at,use24)} has passed today, so the first nudge comes on the next planned day.</p>}
  </Form>
 </Modal>
}
const nowTime=()=>{const d=new Date();return String(d.getHours()).padStart(2,'0')+':'+String(d.getMinutes()).padStart(2,'0')}

function TodayControl({habit:h,today}:{habit:Habit;today:string}){
 const {target}=planOn(h,today),count=countOn(h,today),done=doneOn(h,today)
 if(target===1&&count<2)return <button type="button" role="checkbox" aria-checked={done} aria-label={h.name+' today'} title={done?'Done today':'Mark as done today'} className="habitCheck" onClick={()=>tick(h,today,{done:!done})}><Check size={22} strokeWidth={2.6}/></button>
 return <div className="habitCount" role="group" aria-label={h.name+' today'}>
  <IconButton icon={Minus} size={15} label={'One less for '+h.name} disabled={!count} onClick={()=>tick(h,today,{by:-1})}/>
  <span aria-live="polite"><strong>{count}</strong> of {target}</span>
  <IconButton icon={done?Check:Plus} size={17} label={'One more for '+h.name} className={'countUp'+(done?' full':'')} onClick={()=>tick(h,today,{by:1})}/>
 </div>
}
function DayStrip({habit:h,today}:{habit:Habit;today:string}){
 return <div className="habitDays" role="group" aria-label="Last 7 days and today">{Array.from({length:8},(_,i)=>shift(today,i-7)).map(day=>{
   const done=doneOn(h,day),count=countOn(h,day),{target}=planOn(h,day)
   return <button type="button" key={day} role="checkbox" aria-checked={done||(count?'mixed':false)} aria-label={longDay(day)} title={longDay(day)+(target>1?', '+count+' of '+target:'')} className={(plannedOn(h,day)?'':'off ')+(day===today?'today':'')} onClick={()=>tick(h,day,{done:!done})}>
    <small>{dayNames[weekday(day)][0]}</small><span style={{'--share':Math.min(1,count/target)*100+'%'} as CSSProperties}><i>{+day.slice(8)}</i></span>
   </button>})}</div>
}
function Heatmap({habit:h,today}:{habit:Habit;today:string}){
 const weeks=useMemo(()=>heatmap(h,today),[h,today])
 const done=weeks.flat().filter(c=>c.state==='done').length
 return <div className="heatmap" role="img" aria-label={'Last '+weeks.length+' weeks: done on '+done+' '+(done===1?'day':'days')}>{weeks.map((cells,w)=>{
   const month=cells[0].day.slice(5,7),fresh=w>0&&month!==weeks[w-1][0].day.slice(5,7)
   return <div key={cells[0].day}><small>{fresh?new Date(cells[0].day+'T12:00:00Z').toLocaleDateString('en-US',{month:'short',timeZone:'UTC'}):''}</small>
     {cells.map(c=><i key={c.day} className={c.state+(c.day===today?' today':'')} style={c.state==='part'?{'--share':20+c.share*50+'%'} as CSSProperties:undefined} title={longDay(c.day)+': '+{before:'not started yet',off:countOn(h,c.day)?'done':'day off',open:c.day===today?'still open':'missed',part:countOn(h,c.day)+' of '+planOn(h,c.day).target,done:'done'}[c.state]}/>)}</div>
 })}</div>
}
const days=(n:number)=>n+(n===1?' day':' days')
/** Only drawn again when the habit changes. New PC readings arrive every few seconds and each card has over 200 squares. */
const HabitCard=memo(function HabitCard({habit:h,today,first,last,use24}:{habit:Habit;today:string;first:boolean;last:boolean;use24:boolean}){
 const {streak,best,rate}=useMemo(()=>stats(h,today),[h,today])
 const plan=planOn(h,today)
 return <section className={'panel habitCard ink-'+h.accent} aria-label={h.name}>
  <div className="habitHead"><BadgeIcon icon={iconOf(h)} color={h.accent} size={20}/>
   <div className="grow"><h2 className="ellipsis" title={h.name}>{h.name}</h2><p className="ellipsis">{plannedOn(h,today)?dayText(plan.days):'Day off · '+dayText(plan.days)}{h.nudge&&' · '+clock(h.nudge,use24)}</p></div>
   <TodayControl habit={h} today={today}/></div>
  <DayStrip habit={h} today={today}/>
  <div className="habitPast"><Heatmap habit={h} today={today}/>
   <dl><div><dt>Streak</dt><dd>{days(streak)}</dd></div><div><dt>Best</dt><dd>{days(best)}</dd></div><div><dt>Last 30 days</dt><dd>{rate===null?'New':rate+'%'}</dd></div></dl></div>
  <div className="habitTools">
   <IconButton icon={ChevronUp} size={16} label={'Move '+h.name+' up'} disabled={first} onClick={()=>act('habit.move',{id:h.id,by:-1})}/>
   <IconButton icon={ChevronDown} size={16} label={'Move '+h.name+' down'} disabled={last} onClick={()=>act('habit.move',{id:h.id,by:1})}/>
   <span className="grow"/>
   <IconButton icon={Archive} size={16} label={'Archive '+h.name} onClick={()=>act('habit.archive',{id:h.id,value:true},'Habit archived')}/>
   <IconButton icon={Pencil} size={16} label={'Edit '+h.name} onClick={()=>pop({kind:'habit',item:h})}/>
  </div>
 </section>
})
export function HabitsPage(){
 const {state:{habits,settings:{use24Hour}}}=useHub(),today=useToday()
 const active=habits.filter(h=>!h.archived),resting=habits.filter(h=>h.archived),planned=active.filter(h=>plannedOn(h,today)),done=planned.filter(h=>doneOn(h,today)).length
 return <>
  <PageTitle title="Habits" sub={!planned.length?active.length?'Nothing planned today.':'Small things you do every day.':done===planned.length?'All done for today. Well done.':done+' of '+planned.length+' done today'}><Button tone="primary" icon={Plus} onClick={add}>New habit</Button></PageTitle>
  <div className="stack">
   {active.length?<div className="habitGrid">{active.map((h,i)=><HabitCard key={h.id} habit={h} today={today} first={!i} last={i===active.length-1} use24={use24Hour}/>)}</div>:
    <section className="panel"><Empty icon={Flame} title={resting.length?'No active habits':'Start with one small thing'} sub="Drink water, read a few pages or take a walk. Tick it off each day and watch your streak grow."><Button icon={Plus} onClick={add}>Add a habit</Button></Empty></section>}
   {resting.length>0&&<section className="panel"><PanelTitle title="Archived" icon={Archive}><span className="count">{resting.length}</span></PanelTitle>
    {resting.map(h=><div className="listRow" key={h.id}><BadgeIcon icon={iconOf(h)} color="gray"/><div className="grow"><h3>{h.name}</h3><p>Best streak {days(stats(h,today).best)}</p></div>
     <Button small icon={ArchiveRestore} aria-label={'Restore '+h.name} onClick={()=>act('habit.archive',{id:h.id,value:false},'Habit restored')}>Restore</Button>
     <IconButton icon={Trash2} className="dangerHover" label={'Delete '+h.name} onClick={()=>confirmAction('Delete habit?','“'+h.name+'” and its history will be deleted. This cannot be undone.','Delete',()=>rpc('habit.delete',{id:h.id}),true)}/></div>)}
   </section>}
  </div>
 </>
}
/** One row on the overview with what is planned today. Long names give way first, so short ones stay whole. */
export function HabitStrip({max=5}:{max?:number}){
 const {state:{habits}}=useHub(),today=useToday()
 const active=habits.filter(h=>!h.archived),planned=active.filter(h=>plannedOn(h,today)),shown=planned.slice(0,max)
 if(!active.length)return null
 return <section className="panel habitStrip" aria-label="Habits">
  <button className="heading" onClick={()=>go('habits')}><h2>Habits</h2><ChevronRight className="muted" size={16}/></button>
  {planned.length?<span className="amount">{planned.filter(h=>doneOn(h,today)).length} of {planned.length}</span>:<p>Nothing planned today</p>}
  <div className="habitChips">{shown.map(h=>{
   const Icon=iconOf(h),done=doneOn(h,today),count=countOn(h,today),{target}=planOn(h,today),many=target>1||count>1
   return <button type="button" key={h.id} className={'ink-'+h.accent+(done?' done':'')} style={{flexShrink:h.name.length**5}} title={h.name} {...(many?{'aria-label':'One more for '+h.name+', '+count+' of '+target}:{role:'checkbox','aria-checked':done,'aria-label':h.name})} onClick={()=>tick(h,today,many?{by:1}:{done:!done})}>
    {done?<Check size={15} strokeWidth={2.6}/>:<Icon size={15}/>}<span className="ellipsis">{h.name}</span>{many&&<small>{count}/{target}</small>}</button>})}
  </div>
  {planned.length>shown.length&&<Button small tone="quiet" onClick={()=>go('habits')}>{planned.length-shown.length} more</Button>}
 </section>
}
