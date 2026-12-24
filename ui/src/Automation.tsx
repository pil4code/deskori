import {useEffect,useState} from 'react'
import {AppWindow,BatteryLow,Clock3,Footprints,Power,Pencil,Plug,Plus,Workflow} from 'lucide-react'
import {act,pop,rpc,toast,useHub} from './bridge'
import {time} from './format'
import {BadgeIcon,Button,Empty,Form,IconButton,Modal,PageTitle,Switch,Toggle,TimeField} from './shared'
import type {Preset,Rule} from './types'

const dayNames=['Sun','Mon','Tue','Wed','Thu','Fri','Sat']
const week=[1,2,3,4,5,6,0]
const triggers:Record<Rule['when'],string>={app:'An app opens',time:'It is a certain time',device:'A device connects',away:'I step away',battery:'The battery gets low',start:'Deskori starts'}
const values:Record<Rule['when'],string>={app:'',time:'20:00',device:'',away:'10',battery:'20',start:''}
/** How each trigger ends, for changes that are taken back. */
const ends:Partial<Record<Rule['when'],string>>={app:'when the app closes',device:'when it disconnects',away:'when I am back',battery:'when the PC is plugged in'}
const actions:Record<Rule['do'],string>={profile:'Apply a profile',quiet:'Turn on quiet mode',loud:'Turn off quiet mode',awake:'Keep the PC awake',mic:'Mute the microphone',volume:'Set the volume',brightness:'Set the brightness',focus:'Start a focus session',notify:'Show a message',layout:'Restore a window layout',open:'Open an app from Game hub',sleep:'Put the PC to sleep'}
const canUndo=(r:Rule)=>Boolean(ends[r.when])&&['profile','quiet','awake','mic'].includes(r.do)
function days(list:number[]|null){
 if(!list?.length)return ''
 if(list.length===7)return 'every day'
 if(list.length===5&&!list.includes(0)&&!list.includes(6))return 'on weekdays'
 if(list.length===2&&list.includes(0)&&list.includes(6))return 'on weekends'
 return 'on '+week.filter(d=>list.includes(d)).map(d=>dayNames[d]).join(', ')
}
function clock(value:string,use24Hour:boolean){const [h,m]=value.split(':').map(Number);const d=new Date();d.setHours(h,m,0,0);return time(d,use24Hour)}
type Things={presets:Preset[];layouts?:{id:string;name:string}[];shortcuts:{id:string;name:string}[]}
export function describe(r:Rule,{presets,layouts=[],shortcuts}:Things,use24Hour:boolean){
 const start=r.when==='app'?'When '+r.value+' opens':r.when==='device'?'When “'+r.value+'” connects':r.when==='away'?'After '+r.value+(r.value==='1'?' minute':' minutes')+' away':r.when==='battery'?'When the battery reaches '+r.value+'%':r.when==='start'?'When Deskori starts':'At '+clock(r.value,use24Hour)+' '+days(r.days)
 const named=(list:{id:string;name:string}[],gone:string)=>list.find(x=>x.id===r.target)?.name??gone
 const then=r.do==='profile'?'apply '+(presets.find(p=>p.id===r.target)?.name??'a deleted profile'):r.do==='focus'?'start a '+r.target+' minute focus session':r.do==='volume'||r.do==='brightness'?'set the '+r.do+' to '+r.target+'%':r.do==='notify'?'show “'+r.target+'”':r.do==='layout'?'restore the '+named(layouts,'deleted')+' layout':r.do==='open'?'open '+named(shortcuts,'a removed app'):r.do==='sleep'?'put the PC to sleep 5 minutes later'+(r.when==='away'?' unless I come back':''):actions[r.do].toLowerCase()
 return start+', '+then.replace('keep the pc','keep the PC')+(r.undo&&canUndo(r)?', then undo it '+ends[r.when]:'')
}
const blank:Rule={id:'',name:'',enabled:true,when:'app',value:'',do:'profile',target:'',undo:true,days:[1,2,3,4,5]}
export function RuleDialog({item}:{item?:Rule}){
 const {state:{presets,layouts=[],shortcuts},devices,sample}=useHub()
 const lists:Partial<Record<Rule['do'],{id:string;name:string}[]>>={profile:presets,layout:layouts,open:shortcuts}
 const [r,set]=useState<Rule>(item?{...item,target:lists[item.do]&&!lists[item.do]!.some(p=>p.id===item.target)?'':item.target,days:item.days??[1,2,3,4,5]}:{...blank,target:presets[0]?.id??'',do:presets.length?'profile':'quiet'})
 const [running,setRunning]=useState<string[]>([])
 useEffect(()=>{void rpc<string[]>('apps.running').then(v=>setRunning(v??[])).catch(()=>{})},[])
 const patch=(change:Partial<Rule>)=>set(v=>({...v,...change}))
 function choose(next:Rule['do']){patch({do:next,target:lists[next]?lists[next]![0]?.id??'':next==='focus'?'25':next==='volume'||next==='brightness'?'40':''})}
 const picked=r.days??[]
 return <Modal title={item?'Edit rule':'New rule'} wide>
  <Form submit="Save rule" onSave={async()=>{await rpc('rule.save',r);toast('Rule saved')}} remove={item&&{label:'Delete rule',question:'Delete this rule?',run:()=>rpc('rule.delete',{id:item.id})}}>
   <label className="field">Name<input data-focus required maxLength={60} placeholder="For example, Game time" value={r.name} onChange={e=>patch({name:e.target.value})}/></label>
   <label className="field">When<select aria-label="When" value={r.when} onChange={e=>{const when=e.target.value as Rule['when'];patch({when,value:values[when],...(when==='start'&&r.do==='sleep'?{do:'quiet',target:''}:{})})}}>{(Object.keys(triggers) as Rule['when'][]).filter(k=>k!=='battery'||sample?.battery!=null||r.when===k).map(k=><option key={k} value={k}>{triggers[k]}</option>)}</select></label>
   {r.when==='away'&&<label className="field">Minutes without mouse or keyboard<input type="number" required min={1} max={240} value={r.value} onChange={e=>patch({value:e.target.value})}/><span className="hint">Watching a video or using a game controller also counts as away.</span></label>}
   {r.when==='battery'&&<label className="field">Battery level in percent<input type="number" required min={5} max={95} value={r.value} onChange={e=>patch({value:e.target.value})}/></label>}
   {r.when==='app'&&<label className="field">App<input required maxLength={120} list="ruleApps" placeholder="steam.exe" value={r.value} onChange={e=>patch({value:e.target.value})}/><datalist id="ruleApps">{running.map(n=><option key={n} value={n}/>)}</datalist><span className="hint">Use the name shown in Performance or Task Manager’s Details tab.</span></label>}
   {r.when==='device'&&<label className="field">Device name contains<input required minLength={2} maxLength={120} list="ruleDevices" placeholder="Headset" value={r.value} onChange={e=>patch({value:e.target.value})}/><datalist id="ruleDevices">{[...new Set(devices?.filter(d=>d.group!=='System').map(d=>d.name))].map(n=><option key={n} value={n}/>)}</datalist></label>}
   {r.when==='time'&&<div className="fields timeFields"><label className="field">Time<TimeField value={r.value} set={value=>patch({value})}/></label>
     <div className="field">Days<div className="dayPicker" role="group" aria-label="Days">{week.map(d=><button key={d} type="button" aria-label={dayNames[d]} aria-pressed={picked.includes(d)} onClick={()=>patch({days:picked.includes(d)?picked.filter(x=>x!==d):[...picked,d]})}>{dayNames[d][0]}</button>)}</div></div></div>}
   <label className="field">Do this<select value={r.do} onChange={e=>choose(e.target.value as Rule['do'])}>{Object.entries(actions).filter(([k])=>(!lists[k as Rule['do']]||lists[k as Rule['do']]!.length||r.do===k)&&(k!=='sleep'||r.when!=='start')).map(([k,label])=><option key={k} value={k}>{label}</option>)}</select></label>
   {r.do==='profile'&&<label className="field">Profile<select required value={r.target} onChange={e=>patch({target:e.target.value})}>{!r.target&&<option value="" disabled>Choose a profile</option>}{presets.map(p=><option key={p.id} value={p.id}>{p.name}</option>)}</select></label>}
   {r.do==='layout'&&<label className="field">Layout<select required value={r.target} onChange={e=>patch({target:e.target.value})}>{!r.target&&<option value="" disabled>Choose a layout</option>}{layouts.map(l=><option key={l.id} value={l.id}>{l.name}</option>)}</select><span className="hint">Moves windows that are open. It does not start apps.</span></label>}
   {r.do==='open'&&<label className="field">App<select required value={r.target} onChange={e=>patch({target:e.target.value})}>{!r.target&&<option value="" disabled>Choose an app</option>}{shortcuts.map(s=><option key={s.id} value={s.id}>{s.name}</option>)}</select></label>}
   {r.do==='sleep'&&<p className="hint">Deskori starts a 5 minute sleep timer and warns you one minute before. {r.when==='away'?'Moving the mouse or typing cancels it.':'You can cancel it in Tools or from the tray.'}</p>}
   {r.do==='focus'&&<label className="field">Minutes<input type="number" required min={1} max={240} value={r.target} onChange={e=>patch({target:e.target.value})}/></label>}
   {(r.do==='volume'||r.do==='brightness')&&<label className="field">Level in percent<input type="number" required min={0} max={100} value={r.target} onChange={e=>patch({target:e.target.value})}/><span className="hint">{r.do==='volume'?'Changes your default sound output.':'Changes every display that allows it. To undo it later, use a profile instead.'}</span></label>}
   {r.do==='notify'&&<label className="field">Message<input required maxLength={160} value={r.target} onChange={e=>patch({target:e.target.value})}/></label>}
   {r.do==='quiet'&&!r.undo&&<p className="hint">Quiet mode also hides reminder banners until it is turned off. Add a second rule to turn it off again.</p>}
   {canUndo(r)&&<Toggle label={'Undo '+ends[r.when]} sub={r.do==='mic'||r.do==='profile'?'This can turn your microphone back on if the rule muted it.':undefined} value={r.undo} onChange={undo=>patch({undo})}/>}
  </Form>
 </Modal>
}
const icons={app:AppWindow,time:Clock3,device:Plug,away:Footprints,battery:BatteryLow,start:Power},colors={app:'iris',time:'peach',device:'aqua',away:'blue',battery:'pink',start:'iris'}
export function AutomationPage(){
 const {state}=useHub(),{rules,settings:p}=state
 const add=()=>pop({kind:'rule'})
 return <>
  <PageTitle title="Automation" sub="Let Deskori change settings for you while it runs, even from the tray."><Button tone="primary" icon={Plus} onClick={add}>New rule</Button></PageTitle>
  <section className="panel">
   {rules.map(r=><div className={'listRow'+(r.enabled?'':' paused')} key={r.id}><BadgeIcon icon={icons[r.when]} color={r.enabled?colors[r.when]:'gray'}/>
     <div className="grow"><h3>{r.name}</h3><p>{describe(r,state,p.use24Hour)}</p></div>
     <IconButton icon={Pencil} label={'Edit '+r.name} onClick={()=>pop({kind:'rule',item:r})}/><Switch label={'Run '+r.name} value={r.enabled} onChange={()=>act('rule.toggle',{id:r.id})}/></div>)}
   {!rules.length&&<Empty icon={Workflow} title="No rules yet" sub="Apply your Gaming profile when a game opens, mute your mic when you step away, or put your windows back when you connect a monitor."><Button icon={Plus} onClick={add}>Create a rule</Button></Empty>}
  </section>
 </>
}
