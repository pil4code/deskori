import {useState} from 'react'
import {ArrowUpRight,BellOff,Bolt,Check,Coffee,FolderPlus,Gamepad2,Gauge,LayoutGrid,MicOff,Monitor,Moon,MoreHorizontal,Pencil,Play,Plus,RotateCcw,Sun,Target,Trash2,Video,Volume2,Zap} from 'lucide-react'
import {act,confirmAction,pop,rpc,toast,useHub} from './bridge'
import {when} from './format'
import {AsyncButton,BadgeIcon,Button,Empty,Form,IconButton,Modal,PageTitle,PanelTitle,Toggle,Tool} from './shared'
import {Range} from './Sound'
import {PlanSelector} from './Performance'
import type {Accent,Preset,Shortcut} from './types'

const names:Record<Accent,string>={iris:'Iris',blue:'Ocean',aqua:'Mint',peach:'Apricot',pink:'Rose'}
export function Colors({value,set}:{value:Accent;set:(c:Accent)=>void}){
 return <div className="colors" role="group" aria-label="Accent color">{(Object.keys(names) as Accent[]).map(c=>
   <button type="button" className={'swatch ink-'+c} key={c} title={names[c]} aria-label={names[c]} aria-pressed={value===c} onClick={()=>set(c)}>{value===c&&<Check size={14} strokeWidth={3}/>}</button>)}</div>
}

export function PresetDialog({item}:{item?:Preset}){
 const {info,audio}=useHub()
 const [p,set]=useState<Preset>(item??{id:'',name:'',color:'iris',scheme:null,volume:null,micMute:null,quiet:null,keepAwake:true,brightness:null})
 const patch=(change:Partial<Preset>)=>set({...p,...change})
 return <Modal title={item?'Edit profile':'New profile'} wide>
   <Form submit="Save profile" onSave={async()=>{await rpc('preset.save',p);toast('Profile saved')}} footer={item&&
    <IconButton label="Delete profile" className="dangerHover" icon={Trash2} onClick={()=>confirmAction('Delete profile?', 'Any linked app shortcuts will remain in your library.', 'Delete',()=>rpc('preset.delete',{id:item.id}),true)}/>}>
     <label className="field">Name<input required data-focus placeholder="For example, Game night" value={p.name} onChange={e=>patch({name:e.target.value})} maxLength={50}/></label>
     <Colors value={p.color} set={color=>patch({color})}/>
     <label className="field">Power plan<select value={p.scheme??''} onChange={e=>patch({scheme:e.target.value||null})}>
       <option value="">Leave unchanged</option>{p.scheme&&info&&!info.plans.some(t=>t.id===p.scheme)&&<option value={p.scheme}>Plan no longer installed</option>}{info?.plans.map(t=><option key={t.id} value={t.id}>{t.name}</option>)}
     </select></label>
     <div>
       <Toggle label="Set output volume" icon={Volume2} value={p.volume!==null} onChange={v=>patch({volume:v?audio?.devices.find(d=>!d.input&&d.primary)?.volume??35:null})}/>
       {p.volume!==null&&<div className="row profileRange"><Range label="Profile volume" value={p.volume} set={volume=>patch({volume})}/><span className="levelValue">{p.volume}%</span></div>}
       <Toggle label="Set display brightness" icon={Sun} sub="For displays that accept brightness changes." value={p.brightness!=null} onChange={v=>patch({brightness:v?60:null})}/>
       {p.brightness!=null&&<div className="row profileRange"><Range label="Profile brightness" value={p.brightness} set={brightness=>patch({brightness})}/><span className="levelValue">{p.brightness}%</span></div>}
       <Toggle label="Mute default microphone" icon={MicOff} value={p.micMute===true} onChange={v=>patch({micMute:v?true:null})}/>
       <Toggle label="Quiet Deskori alerts" sub="Alerts still appear in the inbox." icon={BellOff} value={p.quiet===true} onChange={v=>patch({quiet:v?true:null})}/>
       <Toggle label="Keep PC and display awake" sub="Ends when you quit Deskori or restore the profile." icon={Coffee} value={p.keepAwake} onChange={keepAwake=>patch({keepAwake})}/>
     </div>
   </Form>
 </Modal>
}

export function RestoreDialog(){
 const {state,info}=useHub()
 const restore=state.active
 if(!restore)return null
 const plan=info?.plans.find(t=>t.id===restore.scheme)
 const name=state.presets.find(p=>p.id===restore.profileId)?.name
 return <Modal title="Restore previous settings?">
    <Form submit="Restore" onSave={async()=>{await rpc('preset.restore');toast('Previous settings restored')}} footer={
      <Button tone="quiet" onClick={()=>confirmAction('Keep the current settings?', 'This discards the saved settings and ends the profile. You will need to change Windows settings manually.','Keep changes',()=>rpc('preset.forget'))}>Keep changes</Button>}>
      <p className="description">End {name} and put the controls it changed back to their values from {when(restore.started,state.settings.use24Hour)}.</p>
      <dl className="details compactDetails">
       {restore.scheme&&<><dt>Power plan</dt><dd>{plan?.name||'Previous scheme'}</dd></>}
       {restore.volume!==null&&<><dt>Volume</dt><dd>{restore.volume}%</dd></>}
       {restore.brightness&&<><dt>Brightness</dt><dd>{Object.values(restore.brightness).map(v=>v+'%').join(', ')}</dd></>}
       {restore.micMute!==null&&<><dt>Original microphone</dt><dd className={restore.micMute?'':'warning'}>{restore.micMute?'Muted':'Will be unmuted'}</dd></>}
       {state.presets.find(p=>p.id===restore.profileId)?.quiet!=null&&<><dt>Quiet mode</dt><dd>{restore.quiet?'On':'Off'}</dd></>}
       {state.presets.find(p=>p.id===restore.profileId)?.keepAwake&&<><dt>Keep awake</dt><dd>{restore.wasAwake?'On':'Off'}</dd></>}
      </dl>
    </Form>
 </Modal>
}

export function ShortcutDialog({item}:{item:Shortcut}){
 const {state}=useHub()
 const [name,setName]=useState(item.name),[profile,setProfile]=useState(item.profileId??'')
 return <Modal title="Edit shortcut">
   <Form onSave={()=>rpc('shortcut.edit',{id:item.id,name,profileId:profile})} footer={
     <IconButton icon={Trash2} className="dangerHover" label="Remove shortcut" onClick={()=>confirmAction('Remove shortcut?', 'The installed game or app will stay on your PC.', 'Remove',()=>rpc('shortcut.delete',{id:item.id}),true)}/>}>
     <label className="field">Display name<input data-focus required maxLength={64} value={name} onChange={e=>setName(e.target.value)}/></label>
     <label className="field">Apply on launch<select value={profile} onChange={e=>setProfile(e.target.value)}>
       <option value="">No profile</option>{state.presets.map(p=><option key={p.id} value={p.id}>{p.name}</option>)}
     </select></label>
     <p className="hint selectable">{item.target}</p>
   </Form>
 </Modal>
}

function ProfileCard({item:p}:{item:Preset}){
 const {state,info}=useHub()
 const active=state.active?.profileId===p.id
 const plan=info?.plans.find(s=>s.id===p.scheme)?.name
 const Icon=p.id==='play'?Gamepad2:p.id==='night'?Moon:p.id==='deep'?Target:Zap
 const tags=[p.scheme?plan||'Power plan':null,p.volume===null?null:'Volume '+p.volume+'%',p.brightness==null?null:'Brightness '+p.brightness+'%',p.micMute?'Mic muted':null,p.quiet?'Quiet mode':null,p.keepAwake?'Keep awake':null].filter(Boolean)
 return <section className={'panel profileCard ink-'+p.color+(active?' active':'')}>
    <div className="row"><BadgeIcon icon={Icon} color={p.color} size={22}/><span className="grow"/>{active?<span className="status"><i/>Active</span>:<IconButton icon={Pencil} label={'Edit '+p.name} onClick={()=>pop({kind:'preset',item:p})}/>}</div>
    <h2 className="ellipsis" title={p.name}>{p.name}</h2><p>{tags.join(' · ')}</p>
    {active?<Button icon={RotateCcw} onClick={()=>pop({kind:'restore'})}>Restore</Button>:
      <AsyncButton disabled={!!state.active} title={state.active?'Restore the active profile first':undefined} icon={Play} run={()=>act('preset.activate',{id:p.id},p.name+' active')}>Apply profile</AsyncButton>}
 </section>
}

export function GamingPage(){
 const {state}=useHub()
 const add=()=>pop({kind:'preset'})
 const browse=async()=>{if(await rpc('shortcut.add'))toast('Shortcut added')}
 return <>
  <PageTitle title="Game hub" sub="Launch your games and switch PC settings together."><Button tone="primary" icon={Plus} onClick={add}>New profile</Button></PageTitle>
  <div className="stack">
   <div className="profileGrid">{state.presets.map(p=><ProfileCard item={p} key={p.id}/>)}
    {!state.presets.length&&<section className="panel"><Empty compact icon={Bolt} title="No profiles"><Button icon={Plus} onClick={add}>Add a profile</Button></Empty></section>}
   </div>
   {state.active&&<div className="callout"><Gauge size={18}/>A profile is active. Restore it when finished. Power and sound changes persist if you quit.<span className="grow"/><Button small onClick={()=>pop({kind:'restore'})}>Restore settings</Button></div>}
   <section className="panel">
    <PanelTitle title="Game & app shortcuts" icon={LayoutGrid}><Button small icon={Gamepad2} onClick={()=>pop({kind:'steam'})}>Steam</Button><AsyncButton icon={FolderPlus} small run={browse}>Add app</AsyncButton></PanelTitle>
    {!state.shortcuts.length?<Empty icon={Gamepad2} title="Your launch library" sub="Choose a local app or Steam game. Link a profile using the edit menu." compact><AsyncButton run={browse} icon={Plus}>Choose a game or app</AsyncButton></Empty>:
      <div className="shortcutGrid">{state.shortcuts.map(item=>{
       const linked=state.presets.find(p=>p.id===item.profileId)
       return <div className="shortcut" key={item.id}>
         <button className="launch" title={'Launch '+item.name+(linked?' with '+linked.name:'')} onClick={()=>act('shortcut.launch',{id:item.id})}>
          {item.icon?<img src={item.icon} alt=""/>:<BadgeIcon icon={Gamepad2}/>}<span className="grow"><strong className="ellipsis">{item.name}</strong><small>{linked?.name||'Launch'}</small></span><ArrowUpRight size={15}/>
         </button>
         <IconButton icon={MoreHorizontal} label={'Edit shortcut '+item.name} onClick={()=>pop({kind:'shortcut',item})}/>
       </div>
      })}</div>}
   </section>
   <section className="panel">
     <PanelTitle title="Windows controls" icon={Monitor}><PlanSelector/></PanelTitle>
     <div className="wrap">
      <Tool tool="gaming" icon={Gamepad2}>Game Mode</Tool><Tool tool="graphics" icon={Monitor}>Graphics</Tool><Tool tool="capture" icon={Video}>Captures</Tool>
      <Tool tool="plans" icon={Bolt}>Power options</Tool>
     </div>
   </section>
  </div>
 </>
}
