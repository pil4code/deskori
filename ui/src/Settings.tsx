import {useEffect,useState} from 'react'
import {Bell,Clock3,FolderCog,Keyboard,Palette,Power,ShieldCheck,Timer} from 'lucide-react'
import {act,confirmAction,pop,rpc,settings,toast,useHub,testAlert} from './bridge'
import {AsyncButton,Button,Modal,PageTitle,PanelTitle,Segments,Setting,Toggle,Tool} from './shared'
import {Colors} from './Gaming'
import {HotkeySettings} from './Tools'

export function Notices(){
 const [content,set]=useState('Loading notices…')
 useEffect(()=>{void rpc<string>('licences').then(set).catch(e=>set(e.message))},[])
 return <Modal title="Third-party notices" wide><pre className="notices">{content}</pre></Modal>
}

function Minutes({label,minutes,save}:{label:string;minutes:number;save:(v:number)=>void}){
 const [value,setValue]=useState(String(minutes))
 const commit=()=>{
   const next=Math.max(1,Math.min(240,Math.trunc(+value)||minutes))
   setValue(String(next));if(next!==minutes)save(next)
 }
 return <label className="minuteSetting"><input aria-label={label} type="number" value={value} min={1} max={240} onChange={e=>setValue(e.target.value)} onBlur={commit} onKeyDown={e=>{if(e.key==='Enter')e.currentTarget.blur()}}/>min</label>
}
export function SettingsPage(){
 const {state:{settings:p,active},runtime}=useHub()
 const quit=()=>confirmAction('Quit Deskori?', 'Reminders will wait until the next launch.'+(active?' Windows power and audio changes will stay in place until you restore your profile.':''),'Quit',()=>rpc('window',{action:'quit'}))
 return <>
   <PageTitle title="Settings" sub={'Deskori '+runtime.version+' · '+(runtime.packaged?'MSIX':'Portable')+' · Windows x64'}><Button icon={Power} onClick={quit}>Quit app</Button></PageTitle>
   <div className="stack settingsStack">
    <section className="panel">
      <PanelTitle title="Appearance" icon={Palette}/>
      <Setting label="Theme"><Segments label="Theme" items={[['dark','Dark'],['light','Light'],['system','System']]} value={p.theme} set={theme=>settings({theme})}/></Setting>
      <Setting label="Accent color"><Colors value={p.accent} set={accent=>settings({accent})}/></Setting>
      <Setting label="Overview"><Button small onClick={()=>pop({kind:'customize'})}>Customize layout</Button></Setting>
      <Toggle label="Use 24-hour time" value={p.use24Hour} onChange={use24Hour=>settings({use24Hour})}/>
      <Toggle label="Reduce motion" value={p.reducedMotion} onChange={reducedMotion=>settings({reducedMotion})}/>
    </section>
    <section className="panel">
      <PanelTitle title="Startup & shortcuts" icon={FolderCog}/>
      <Toggle label="Close to system tray" sub="Keeps reminders and timers active after closing the window." value={p.closeToTray} onChange={closeToTray=>settings({closeToTray})}/>
      {!runtime.packaged?<Toggle label="Start with Windows" sub="Launch quietly in the tray when you sign in." value={runtime.startup} onChange={value=>act('startup',{value})}/>:<Setting label="Windows startup apps"><Tool tool="startup">Startup settings</Tool></Setting>}
      <Toggle label="Global shortcut" icon={Keyboard} sub="Open search from anywhere with Ctrl + Alt + Space." value={p.hotkey} onChange={hotkey=>settings({hotkey})}/>
      <HotkeySettings/>
      <Setting label="In-app search"><kbd>Ctrl K</kbd></Setting>
    </section>
    <section className="panel">
      <PanelTitle title="Notifications" icon={Bell}><Button small onClick={testAlert}>Send test alert</Button></PanelTitle>
      <Toggle label="Show banners" sub="In-app while focused, Windows tray alerts in the background." value={p.banners} onChange={banners=>settings({banners})}/>
      <Toggle label="Quiet mode" sub="Keep alerts in the Deskori inbox without banners." value={p.quiet} onChange={quiet=>settings({quiet})}/>
      <Toggle label="Device changes" sub="Notify when hardware is added or removed." value={p.deviceAlerts} onChange={deviceAlerts=>settings({deviceAlerts})}/>
      <Toggle label="PC health" sub="Tell you when storage or memory is almost full." value={p.healthAlerts!==false} onChange={healthAlerts=>settings({healthAlerts})}/>
      <Setting label="Other Windows alerts"><Tool tool="notification">Notifications</Tool></Setting>
    </section>
    <section className="panel">
      <PanelTitle title="Timer defaults" icon={Timer}/>
      <Setting icon={Clock3} label="Focus"><Minutes key={"focusMinutes"+p.focusMinutes} label="Default focus length" minutes={p.focusMinutes} save={focusMinutes=>settings({focusMinutes})}/></Setting>
      <Setting label="Break"><Minutes key={"breakMinutes"+p.breakMinutes} label="Default break length" minutes={p.breakMinutes} save={breakMinutes=>settings({breakMinutes})}/></Setting>
    </section>
    <section className="panel">
      <PanelTitle title="Local data" icon={ShieldCheck}/>
      <p>Notes, tasks, reminders, habits, bills, snippets, rules, preferences and recent Deskori alerts are saved for your Windows account. Clipboard history is encrypted. None of it is sent online. Other apps’ notifications are never saved in your workspace. Live PC readings are held in memory. Averages of the last week and the data used each day of the last month are kept for the performance history, and app times if you turn on screen time.</p>
      <Setting label="Backup" sub="One readable file with your notes, tasks, reminders, habits, bills, snippets, rules, profiles, window layouts with window titles, Deskori alerts and settings. Clipboard history, screen time, performance history, running timers, the shelf and where sticky notes sit on the desktop are not included.">
        <AsyncButton small run={async()=>{if(await rpc('backup.save'))toast('Backup saved')}}>Save a backup</AsyncButton>
        <Button small onClick={()=>confirmAction('Restore a backup?','Everything Deskori has saved, including notes, tasks, reminders, habits, bills, snippets, rules, profiles, window layouts, game shortcuts and settings, is replaced by the file. Global shortcuts, running timers and clipboard history stay. A copy of what you have now is kept in the data folder.','Choose a file',async()=>{if(await rpc('backup.load'))toast('Backup restored')},true)}>Restore</Button><Button small tone="quiet" onClick={()=>act('backup.folder')}>Open folder</Button></Setting>
      <Button tone="quiet" small onClick={()=>pop({kind:'licenses'})}>Third-party notices</Button>
    </section>
   </div>
 </>
}
