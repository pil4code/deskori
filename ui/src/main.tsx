import {useEffect,useLayoutEffect,useRef,useState,useSyncExternalStore, type ComponentType} from 'react'
import {createRoot} from 'react-dom/client'
import {ChartPie,CircleCheckBig,FolderSync,Hourglass,Receipt,Video,Activity,Headphones,Columns2,Files,Type,Images,Flame,Clock3,ScanText,Rocket,AlarmClock,AppWindow,ClipboardList,Crop,MonitorCog,Pipette,Sparkles,Workflow,Wrench,ArrowUpRight,AudioLines,Calculator,Bell,BellOff,Bluetooth,ChevronRight,Coffee,Copy,FolderOpen,Gamepad2,HardDrive,Keyboard,LayoutDashboard,ListChecks,Minus,Monitor,Moon,NotebookPen,PanelLeft,PanelsTopLeft,Plus,Search,Settings,Square,SquarePen,Star,Timer,Usb,Volume2,X,Pin,KeyRound,QrCode,TextQuote,type LucideIcon} from 'lucide-react'
import '@fontsource-variable/inter'
import logo from '../../assets/Logo150.png'
import {act,close,copy,go,init,isPanel,openTool,report,pop,rpc,settings,snapshot,toast,toggleSidebar,useHub} from './bridge'
import {countdown,remaining,time,when} from './format'
import {Button,ConfirmDialog,IconButton,Loading,Message,Modal,useNow,Setting,Toggle} from './shared'
import type {Page} from './types'
import {Customize,Home} from './Home'
import {SoundPage} from './Sound'
import {DeviceDialog,DevicesPage,deviceIcon} from './Devices'
import {NetworkPage,PerformancePage} from './Performance'
import {GamingPage,PresetDialog,RestoreDialog,ShortcutDialog} from './Gaming'
import {ReminderDialog,RemindersPage} from './Reminders'
import {FocusPage} from './Focus'
import {useSounds,useSoundsFollowTimer} from './Sounds'
import {playSounds} from './soundscape'
import {NoteDialog,NotesPage} from './Notes'
import {NotificationsPage} from './Notifications'
import {Notices,SettingsPage} from './Settings'
import {SteamDialog} from './Steam'
import {AutomationPage,RuleDialog} from './Automation'
import {CarePage} from './Care'
import {ClipboardPage} from './Clipboard'
import {DisplaysPage,KeepModeDialog} from './Displays'
import {FavoriteRows,favorites,PinStar,togglePin,usePageMenu} from './Favorites'
import {TrayView} from './Panel'
import {capture,loadApps,pickColor,ToolsPage,copyText} from './Tools'
import {LayoutDialog,placeLast,restoreLayout,WindowsPage} from './Windows'
import {FilesPage} from './Files'
import {copySnippet,openText,SnippetDialog,TextPage} from './TextTools'
import {CapturesPage,pinArea} from './Captures'
import {ShotEditor} from './ShotEditor'
import {HabitDialog,HabitsPage} from './Habits'
import {CityDialog,ClockPage} from './Clock'
import {calculate,convert,lengthText,parseReminder,parseTimer} from './smart'
import {ListDialog,TaskDialog,TasksPage} from './Tasks'
import {StoragePage} from './Storage'
import {TidyPage,TidyRuleDialog} from './Tidy'
import {RecorderPage} from './Recorder'
import {UsagePage} from './Usage'
import {BillDialog,BillsPage} from './Bills'
import './styles.css'
import './dashboard.css'
import './views.css'
import './features.css'

type Route={key:Page;label:string;icon:LucideIcon;view:ComponentType;keywords?:string}
const groups:{name:string;routes:Route[]}[]=[
 {name:'System',routes:[
  {key:'home',label:'Overview',icon:LayoutDashboard,view:Home,keywords:'dashboard main'},
  {key:'sound',label:'Sound',icon:AudioLines,view:SoundPage,keywords:'volume mixer mute microphone audio headphones'},
  {key:'displays',label:'Displays',icon:MonitorCog,view:DisplaysPage,keywords:'monitor brightness resolution refresh rate hz screen'},
  {key:'devices',label:'Devices',icon:Usb,view:DevicesPage,keywords:'drivers hardware keyboard mouse printer'},
  {key:'performance',label:'Performance',icon:Activity,view:PerformancePage,keywords:'cpu ram memory gpu processor power processes task'},
  {key:'network',label:'Network & storage',icon:HardDrive,view:NetworkPage,keywords:'internet wi-fi speed drives disk capacity ip connection check router ping dns slow'},
  {key:'storage',label:'Storage map',icon:ChartPie,view:StoragePage,keywords:'disk space usage folders big what takes space treemap uninstall apps'},
  {key:'care',label:'PC care',icon:Sparkles,view:CarePage,keywords:'clean up temp-files startup apps large-files installed uninstall recycle bin drive health'},
 ]},
 {name:'Toolbox',routes:[
  {key:'tools',label:'Tools',icon:Wrench,view:ToolsPage,keywords:'screenshot capture color picker app launcher shortcuts sleep timer shut down turn off'},
  {key:'windows',label:'Window layout',icon:Columns2,view:WindowsPage,keywords:'snap layout arrange always on top side by side tile move open windows'},
  {key:'files',label:'File tools',icon:Files,view:FilesPage,keywords:'files rename batch duplicates convert resize images pictures checksum hash'},
  {key:'tidy',label:'Tidy up',icon:FolderSync,view:TidyPage,keywords:'downloads desktop sort organize folders move files rules shelf'},
  {key:'text',label:'Text tools',icon:Type,view:TextPage,keywords:'snippets password generator qr code case json base64 uuid count'},
  {key:'captures',label:'Captures',icon:Images,view:CapturesPage,keywords:'screenshots gallery annotate arrow blur crop edit pin'},
  {key:'recorder',label:'Recorder',icon:Video,view:RecorderPage,keywords:'screen recording video voice memo microphone record capture'},
  {key:'clipboard',label:'Clipboard',icon:ClipboardList,view:ClipboardPage,keywords:'copy paste history text'},
 ]},
 {name:'Personal',routes:[
  {key:'tasks',label:'Tasks',icon:CircleCheckBig,view:TasksPage,keywords:'to-do list today plan day projects due agenda'},
  {key:'reminders',label:'Reminders',icon:ListChecks,view:RemindersPage,keywords:'schedule to-do tasks calendar month'},
  {key:'notes',label:'Notes',icon:NotebookPen,view:NotesPage,keywords:'memo notebook checklist list sticky desktop'},
  {key:'habits',label:'Habits',icon:Flame,view:HabitsPage,keywords:'streak daily routine goals track'},
  {key:'focus',label:'Focus timer',icon:Timer,view:FocusPage,keywords:'pomodoro break productivity'},
  {key:'clock',label:'Clock',icon:Clock3,view:ClockPage,keywords:'stopwatch countdown timer world clock time zone'},
  {key:'usage',label:'Screen time',icon:Hourglass,view:UsagePage,keywords:'app usage time spent today week limit break rest eyes'},
  {key:'bills',label:'Bills',icon:Receipt,view:BillsPage,keywords:'subscriptions money monthly cost payments renew spending'},
 ]},
 {name:'Workspace',routes:[
  {key:'gaming',label:'Game hub',icon:Gamepad2,view:GamingPage,keywords:'gaming profile apps shortcuts power plan'},
  {key:'automation',label:'Automation',icon:Workflow,view:AutomationPage,keywords:'rules schedule automatic when app opens'},
  {key:'alerts',label:'Notifications',icon:Bell,view:NotificationsPage,keywords:'alerts inbox windows'},
 ]},
]
const settingsRoute:Route={key:'settings',label:'Settings',icon:Settings,view:SettingsPage,keywords:'appearance dark mode theme startup preferences hotkey backup restore export import accent color 24-hour time clock tray quit banners licenses'}
const routes:Route[]=[...groups.flatMap(g=>g.routes),settingsRoute]

const pages=routes.map(r=>r.key),named=(page:Page)=>routes.find(r=>r.key===page)!.label

type RowProps=ReturnType<typeof usePageMenu>['rowProps']
function NavLink({route,current,rowProps,open,pinned=false,mark=''}:{route:Route;current:boolean;rowProps:RowProps;open:()=>void;pinned?:boolean;mark?:string}){
 const {state}=useHub()
 const {key,label,icon:Icon}=route
 const badge=key==='alerts'?state.alerts.filter(x=>!x.read).length:key==='reminders'?state.reminders.filter(x=>!x.done).length:0
 return <div className={'navRow'+mark} data-favorite={pinned||undefined} {...rowProps(key,pinned)}><button aria-current={current?'page':undefined} className="navLink" data-page={key} title={label} aria-label={label} aria-description={badge?badge+(key==='alerts'?' unread':' active'):undefined} onClick={open}>
   <Icon size={18}/><span className="navLabel">{label}</span>{!!badge&&<span className="navCount">{badge>99?'99+':badge}</span>}
 </button><PinStar page={key} label={label} pinned={favorites(pages).includes(key)} known={pages}/></div>
}
/** The width at which styles.css makes the sidebar narrow by itself. */
const small=matchMedia('(max-width:1080px)')
const watchSmall=(changed:()=>void)=>{small.addEventListener('change',changed);return ()=>small.removeEventListener('change',changed)}
function Sidebar(){
 const {info,page,collapsed,state}=useHub(),waiting=state.reminders.filter(x=>!x.done).length,narrow=useSyncExternalStore(watchSmall,()=>small.matches)||collapsed
 const list=useRef<HTMLElement>(null)
 const [folded,setFolded]=useState<string[]>(()=>{try{const f=JSON.parse(localStorage.getItem('folded')||'[]');return Array.isArray(f)?f:[]}catch{return []}})
 const {rowProps,view,say}=usePageMenu(pages,named),pinned=favorites(pages)
 // A pinned page is listed twice, but only the place it was opened from is marked.
 const [via,setVia]=useState<{page:Page;group:string}|null>(null),own=groups.find(g=>g.routes.some(r=>r.key===page))?.name??''
 const place=!pinned.includes(page)||via?.page===page&&via.group===own||via?.page!==page&&folded.includes('Favorites')&&!narrow?own:'Favorites'
 const linkTo=(route:Route,group:string)=>({route,rowProps,current:route.key===page&&place===group,open:()=>{setVia({page:route.key,group});go(route.key)}})
 const heading=(name:string,closed:boolean,has:(page:Page)=>boolean)=><button type="button" className="navHeading" aria-expanded={!closed} onClick={()=>fold(name)}>{name}{closed&&page!=='reminders'&&waiting>0&&has('reminders')&&<span className="navCount" title={waiting+' active reminders'}>{waiting>99?'99+':waiting}</span>}<ChevronRight size={13}/></button>
 const fold=(name:string)=>{const next=folded.includes(name)?folded.filter(n=>n!==name):[...folded,name];localStorage.setItem('folded',JSON.stringify(next));setFolded(next)}
 // The list scrolls on small windows. The fades show that there is more, and the open page is always in view.
 useEffect(()=>{
   const nav=list.current!
   const edges=()=>{nav.dataset.above=String(nav.scrollTop>4);nav.dataset.below=String(nav.scrollHeight-nav.clientHeight-nav.scrollTop>4)}
   nav.querySelector('[aria-current]')?.scrollIntoView({block:'nearest'});edges()
   const size=new ResizeObserver(edges)
   size.observe(nav);nav.addEventListener('scroll',edges,{passive:true})
   return ()=>{size.disconnect();nav.removeEventListener('scroll',edges)}
 },[page,narrow,folded,pinned.length])
 return <aside>
   <div className="brand drag"><img src={logo} alt="" draggable={false}/><strong>Deskori</strong></div>
   <nav ref={list} aria-label="Main navigation">
     {pinned.length>0&&<div role="group" aria-label="Favorites" className="navGroup">{heading('Favorites',folded.includes('Favorites')&&!narrow,k=>pinned.includes(k))}
       <FavoriteRows known={pages} name={named} say={say}>{mark=>pinned.filter(k=>narrow||!folded.includes('Favorites')||k===page&&place==='Favorites').map(k=><NavLink key={k} {...linkTo(routes.find(r=>r.key===k)!,'Favorites')} pinned mark={mark(k)}/>)}</FavoriteRows></div>}
     {groups.map(g=>{
       // The narrow sidebar has no headings to unfold with, so it always shows everything.
       const closed=folded.includes(g.name)&&!narrow
       return <div key={g.name} role="group" aria-label={g.name} className="navGroup">{heading(g.name,closed,k=>g.routes.some(r=>r.key===k))}
         {g.routes.filter(r=>!closed||r.key===page&&place===g.name).map(r=><NavLink key={r.key} {...linkTo(r,g.name)}/>)}</div>})}
   </nav>
   <div className="sidebarEnd">
     <NavLink {...linkTo(settingsRoute,'')}/>
     <button className="host" onClick={()=>go('performance')} title={info?.computer||'This PC'}>
       <span className="pcIcon"><Monitor size={18}/><i/></span>
       <span className="grow"><strong className="ellipsis">{info?.computer||'This PC'}</strong><small>{info?.os??'Windows'}</small></span>
     </button>
   </div>
   {view}
 </aside>
}
function TitleBar(){
 const {state,runtime,collapsed}=useHub(),now=useNow()
 const clock=state.clock,{playing}=useSounds()
 const unread=state.alerts.some(a=>!a.read)
 const windowAction=(action:string)=>act('window',{action})
 return <header className="titlebar drag">
   <IconButton label={collapsed?'Expand sidebar':'Collapse sidebar'} className="sideToggle" icon={PanelLeft} onClick={toggleSidebar}/>
   <button className="searchButton" onClick={()=>pop({kind:'search'})} aria-label="Search Deskori"><Search size={16}/> <span>Search Deskori</span><kbd>Ctrl K</kbd></button>
   <span className="grow"/>
   {clock&&<button className="miniTimer" onClick={()=>go('focus')}><Timer size={15}/>{countdown(remaining(clock,25,now))}</button>}
   {playing&&<IconButton className="marked" icon={Headphones} label="Pause focus sounds" onClick={()=>playSounds(false)}/>}
   {runtime.awake&&<IconButton className="marked" icon={Coffee} label="Turn off keep awake" onClick={()=>act('awake',{value:false})}/>}
   <time>{time(now,state.settings.use24Hour)}</time>
   <IconButton icon={state.settings.quiet?BellOff:Bell} size={18} label="View notifications" className={'bell'+(unread?' unread':'')} onClick={()=>go('alerts')}/>
   <div className="separator"/>
   <IconButton label="Quick add" icon={Plus} size={19} className="quickAdd" onClick={()=>pop({kind:'add'})}/>
   <div className="windowControls">
    <IconButton label="Minimize" icon={Minus} size={15} onClick={()=>windowAction('minimize')}/>
    <IconButton label={runtime.maximized?'Restore window':'Maximize'} icon={runtime.maximized?Copy:Square} size={12} onClick={()=>windowAction('maximize')}/>
    <IconButton label="Close" icon={X} size={16} onClick={()=>windowAction('close')}/>
   </div>
 </header>
}
type Command={name:string;icon:LucideIcon;run:()=>void;hint?:string;keywords?:string}
const createItems:Command[]=[
 {name:'New reminder',icon:AlarmClock,run:()=>pop({kind:'reminder'}),hint:'Ctrl R'},
 {name:'New note',icon:SquarePen,run:()=>pop({kind:'note'}),hint:'Ctrl N'},
 {name:'New task',icon:CircleCheckBig,run:()=>pop({kind:'task'}),hint:'Tasks',keywords:'to-do'},
 {name:'New habit',icon:Flame,run:()=>pop({kind:'habit'}),hint:'Habits'},
 {name:'New bill',icon:Receipt,run:()=>pop({kind:'bill'}),hint:'Bills'},
 {name:'New snippet',icon:TextQuote,run:()=>pop({kind:'snippet'}),hint:'Text tools'},
 {name:'New profile',icon:Gamepad2,run:()=>pop({kind:'preset'}),hint:'Game hub'},
 {name:'New rule',icon:Workflow,run:()=>pop({kind:'rule'}),hint:'Automation'},
]
/** "Wi-Fi" and "wifi" should find the same things. */
const plain=(text:string)=>text.toLowerCase().replace(/[-_’'\u0307]/g,'') // İ becomes i and a separate dot
/** Names beat hidden keywords, and beginnings beat middles, so Enter opens what was typed. */
function rank(name:string,keywords:string,q:string){
 if(!q)return 0
 if(name===q)return -1
 if(name.startsWith(q)||q.length>3&&q.endsWith('s')&&name.startsWith(q.slice(0,-1)+' '))return 0
 if(name.includes(' '+q))return 1
 if((' '+keywords).includes(' '+q))return 2
 return name.includes(q)?3:4
}
function Finder({add=false}:{add?:boolean}){
 const {devices,state,runtime,apps,page}=useHub(),{playing}=useSounds()
 const [query,set]=useState(''),[active,select]=useState(0)
 useEffect(()=>{if(!add)loadApps(false).catch(e=>{if(!apps)report(e)})},[])
 const results=useRef<HTMLDivElement>(null)
 const q=plain(query).trim(),words=q.split(/\s+/)
 const tools:[string,string,LucideIcon][]=[
   ['Bluetooth & pairing','bluetooth',Bluetooth],['Display settings','display',Monitor],['Night light','night',Moon],
   ['Windows sound mixer','mixer',Volume2],['Task Manager','tasks',Activity],['Device Manager','manager',Usb],
   ['Windows Update','updates',PanelsTopLeft],['Storage settings','storage',HardDrive],['File Explorer','files',FolderOpen],
   ['Game Mode','gaming',Gamepad2],['Startup apps','startup',Keyboard],['Graphics settings','graphics',Monitor],
 ]
 const starred=favorites(pages).includes(page)
 const actions:Command[]=[
   {name:runtime.awake?'Turn off keep awake':'Keep PC awake',keywords:'keep pc awake allow sleep caffeine',icon:Coffee,run:()=>{close();void act('awake',{value:!runtime.awake})},hint:'Toggle'},
   {name:state.settings.quiet?'Turn off quiet mode':'Quiet mode',keywords:'quiet mode resume alerts mute banners do not disturb',icon:BellOff,run:()=>{close();void settings({quiet:!state.settings.quiet})},hint:'Toggle'},
   {name:playing?'Pause focus sounds':'Play focus sounds',keywords:'rain waves wind fire noise ambient relax',icon:Headphones,run:()=>{close();playSounds(!playing)},hint:'Toggle'},
   {name:'Screenshot an area',icon:Crop,run:()=>{close();capture(true).catch(report)},hint:'Tool'},
   {name:'Pin an area of the screen',icon:Pin,keywords:'pin screenshot keep on top',run:()=>{close();pinArea().catch(report)},hint:'Tool'},
   {name:'Copy text from the screen',icon:ScanText,keywords:'ocr read recognize words image',run:()=>{close();copyText().catch(report)},hint:'Tool'},
   {name:'Pick a color',icon:Pipette,run:()=>{close();pickColor().catch(report)},hint:'Tool'},
   ...[['Left half','left','snap'],['Right half','right','snap'],['Full size','full','maximize']].map(([name,zone,words])=>({name:'Last window: '+name.toLowerCase(),icon:Columns2,keywords:words+' move arrange',run:()=>{close();void placeLast(zone)},hint:'Tool'})),
   {name:'Make a password',icon:KeyRound,keywords:'generate random secure passphrase pin',run:()=>openText('secrets'),hint:'Text tools'},
   {name:'Make a QR code',icon:QrCode,keywords:'barcode scan link wifi share',run:()=>openText('qr'),hint:'Text tools'},
   {name:(starred?'Remove ':'Add ')+named(page)+(starred?' from':' to')+' Favorites',icon:Star,keywords:'pin unpin favourites sidebar bookmark this page',run:()=>{close();togglePin(page,pages)},hint:'Sidebar'},
   ...tools.map(([name,key,icon])=>({name,icon,run:()=>{close();void openTool(key)},hint:'Windows'})),
 ]
 const destinations:Command[]=routes.map(r=>({name:r.label,icon:r.icon,run:()=>go(r.key),hint:'Open',keywords:r.keywords}))
 const personal:Command[]=q?[
   ...(apps??[]).map(a=>({name:a.name,icon:AppWindow,run:()=>{close();void act('apps.launch',{id:a.id})},hint:'App'})),
   ...state.presets.map(p=>({name:p.name+' profile',icon:Gamepad2,run:()=>pop({kind:'preset',item:p}),hint:'Profile'})),
   ...(state.layouts??[]).map(l=>({name:l.name+' window layout',icon:Columns2,run:()=>{close();restoreLayout(l).catch(report)},hint:'Restore'})),
   ...state.rules.map(r=>({name:r.name,icon:Workflow,run:()=>pop({kind:'rule',item:r}),hint:'Rule',keywords:'automation '+r.value})),
   ...state.shortcuts.map(s=>({name:s.name,icon:Gamepad2,run:()=>{close();void act('shortcut.launch',{id:s.id})},hint:'Launch'})),
   ...state.notes.map(n=>({name:n.title||n.body.slice(0,80),icon:NotebookPen,run:()=>pop({kind:'note',item:n}),hint:'Note',keywords:n.body})),
   ...state.tasks.items.filter(t=>!t.done).map(t=>({name:t.title,icon:CircleCheckBig,run:()=>pop({kind:'task',item:t}),hint:'Task',keywords:t.list+' '+t.note})),
   ...state.bills.items.map(b=>({name:b.name,icon:Receipt,run:()=>pop({kind:'bill',item:b}),hint:'Bill',keywords:b.note})),
   ...state.snippets.map(s=>({name:s.name,icon:TextQuote,run:()=>{close();copySnippet(s).catch(report)},hint:'Copy snippet',keywords:s.group+' '+s.text})),
   ...state.reminders.map(r=>({name:r.title,icon:AlarmClock,run:()=>pop({kind:'reminder',item:r}),hint:'Reminder'})),
   ...(devices??[]).map(d=>({name:d.name,icon:deviceIcon(d),run:()=>pop({kind:'device',item:d}),hint:d.group,keywords:d.className})),
 ]:[]
 const smart:Command[]=[]
 const sum=add?null:calculate(query)
 const converted=add?null:convert(query)
 if(converted){const text=converted.value.toLocaleString('en-US',Math.abs(converted.value)<1?{maximumSignificantDigits:5}:{maximumFractionDigits:4});smart.push({name:'= '+text+' '+converted.label,icon:Calculator,run:()=>{close();void copy(String(converted.value))},hint:'Copy result'})}
 if(sum!==null){const text=sum.toLocaleString('en-US',{maximumFractionDigits:10});smart.push({name:'= '+text,icon:Calculator,run:()=>{close();void copy(String(sum))},hint:'Copy result'})}
 const counted=add?null:parseTimer(query)
 if(counted)smart.push({name:'Start timer: '+(counted.name||lengthText(counted.seconds)),icon:Clock3,hint:lengthText(counted.seconds),run:()=>{close();rpc('clock.start',counted).then(()=>toast('Timer started',(counted.name?counted.name+' · ':'')+lengthText(counted.seconds),false,'clock'),report)}})
 const typed=add?null:parseReminder(query)
 const reminder:Command[]=typed?[{name:(typed.exact?'Remind me: ':'New reminder: ')+typed.title,icon:AlarmClock,hint:when(typed.due.getTime(),state.settings.use24Hour),run:()=>{
   if(!typed.exact)return pop({kind:'reminder',title:typed.title,due:typed.due})
   close();rpc('reminder.save',{title:typed.title,due:typed.due.toISOString(),repeat:'none'}).then(()=>toast('Reminder set',when(typed.due.getTime(),state.settings.use24Hour)),report)}}]:[]
 const found=(add?createItems:[...createItems,...destinations,...actions,...personal]).filter(i=>{const text=plain(i.name+' '+(i.keywords??''));return words.every(w=>text.includes(w))}).map((item,at)=>({item,at,rank:rank(plain(item.name),plain(item.keywords??''),q)})).sort((a,b)=>a.rank-b.rank||a.at-b.at).slice(0,40)
 // Someone who starts with "remind me" wants the reminder first. Otherwise real matches win.
 // A long note or snippet that only has the same words somewhere is not a real match for a sentence with a time in it.
 const items=found.map(r=>r.item),first=/^remind/i.test(query)||!found.length||typed?.exact&&found[0].rank>3
 const entries=[...smart,...(first?[...reminder,...items]:[...items,...reminder])]
 useEffect(()=>{results.current?.children[active]?.scrollIntoView({block:'nearest'})},[active])
 return <Modal title={add?'Quick add':'Search Deskori'} wide={!add}>
   {!add&&<div className="commandInput"><Search size={18}/><input role="combobox" aria-expanded="true" aria-controls="finderList" aria-activedescendant={entries.length?'found'+active:undefined} aria-label="Search commands" placeholder="Search, calculate or type “Call Sam tomorrow at 5pm”" data-focus value={query} onChange={e=>{set(e.target.value);select(0)}} onKeyDown={e=>{
     if(e.key==='ArrowDown'||e.key==='ArrowUp'){e.preventDefault();select(i=>(i+(e.key==='ArrowDown'?1:-1)+entries.length)%Math.max(1,entries.length))}
     if(e.key==='Enter'){e.preventDefault();entries[active]?.run()}
   }}/></div>}
   <div className="commandList" ref={results} {...(add?{}:{id:'finderList',role:'listbox','aria-label':'Results'})}>
     {entries.map(({name,icon:Icon,run,hint},i)=><button type="button" key={name+i} {...(add?{}:{id:'found'+i,role:'option',tabIndex:-1,'aria-selected':i===active})} onClick={run} onMouseMove={()=>select(i)} className={i===active&&!add?'highlighted':''}>
        <Icon size={18}/><span className="grow ellipsis">{name}</span><small>{hint}</small>{hint==='Windows'?<ArrowUpRight size={14}/>:<ChevronRight size={14}/>}
     </button>)}
     {!entries.length&&<p>No results for “{query}”</p>}
   </div>
 </Modal>
}

function Overlay(){
 const {dialog}=useHub()
 switch(dialog?.kind){
  case 'search':return <Finder/>
  case 'add':return <Finder add/>
  case 'shot':return <ShotEditor name={dialog.name}/>
  case 'rule':return <RuleDialog item={dialog.item}/>
  case 'layout':return <LayoutDialog item={dialog.item}/>
  case 'keepMode':return <KeepModeDialog seconds={dialog.seconds}/>
  case 'confirm':return <ConfirmDialog/>
  case 'reminder':return <ReminderDialog item={dialog.item} title={dialog.title} due={dialog.due}/>
  case 'note':return <NoteDialog item={dialog.item}/>
  case 'task':return <TaskDialog item={dialog.item} today={dialog.today}/>
  case 'taskList':return <ListDialog name={dialog.name}/>
  case 'habit':return <HabitDialog item={dialog.item}/>
  case 'bill':return <BillDialog item={dialog.item} idea={dialog.idea}/>
  case 'city':return <CityDialog/>
  case 'snippet':return <SnippetDialog item={dialog.item}/>
  case 'tidyRule':return <TidyRuleDialog item={dialog.item}/>
  case 'preset':return <PresetDialog item={dialog.item}/>
  case 'restore':return <RestoreDialog/>
  case 'steam':return <SteamDialog/>
  case 'welcome':return <Welcome/>
  case 'licenses':return <Notices/>
  case 'shortcut':return <ShortcutDialog item={dialog.item}/>
  case 'customize':return <Customize/>
  case 'device':return <DeviceDialog item={dialog.item}/>
  default:return null
 }
}
function Welcome(){
 const {state:{settings:p},runtime}=useHub()
 const finish=()=>{localStorage.setItem('welcomed','yes');close()}
 return <Modal wide title="Welcome to Deskori" onClose={finish}>
  <div className="formBody welcome">
   <p>Your PC, your day and many small tools in one place. You will not need all of it, so here is how to find your way.</p>
   <Setting icon={Search} label="Find anything with Ctrl + K" sub="Open pages, apps and settings, do sums or type “Call Sam tomorrow at 5pm”."/>
   <Setting icon={Star} label="Keep your pages on top" sub="Right-click a page in the sidebar to add it to Favorites. Click a heading to fold its group."/>
   <Setting icon={PanelsTopLeft} label="Quick panel in the tray" sub="Click the Deskori icon next to the clock. Closing the window keeps Deskori there."/>
   <Toggle icon={ClipboardList} label="Save clipboard history" sub="Text you copy is kept, encrypted, on this PC only." value={p.clipboardHistory} onChange={clipboardHistory=>settings({clipboardHistory})}/>
   {!runtime.packaged&&<Toggle icon={Rocket} label="Start with Windows" sub="Opens quietly in the tray when you sign in." value={runtime.startup} onChange={value=>act('startup',{value})}/>}
  </div>
  <div className="formFoot"><span className="grow"/><Button data-focus tone="primary" onClick={finish}>Get started</Button></div>
 </Modal>
}
/** When the focused button disappears, for example after deleting a row, continue at its neighbour. */
const usable='button:not(:disabled),input:not(:disabled),select:not(:disabled),a[href]'
function useKeepFocus(){
 const path=useRef<{parent:Element;index:number}[]>([]),last=useRef<Element|null>(null),visible=useRef(false),busy=useRef(false),timer=useRef(0)
 useEffect(()=>{
   function look(){const r=last.current?.isConnected?last.current.getBoundingClientRect():null;if(r)visible.current=r.bottom>0&&r.top<innerHeight}
   function focus(e:FocusEvent){
     const el=e.target as Element
     if(!el.closest('main')||el.closest('dialog')||el.tagName==='MAIN')return
     last.current=el;path.current=[];busy.current=false;look()
     for(let child=el;child.parentElement&&child.tagName!=='MAIN';child=child.parentElement)path.current.push({parent:child.parentElement,index:[...child.parentElement.children].indexOf(child)})
   }
   document.addEventListener('focusin',focus);document.addEventListener('scroll',look,{capture:true,passive:true})
   return ()=>{document.removeEventListener('focusin',focus);document.removeEventListener('scroll',look,{capture:true})}
 },[])
 useEffect(()=>{
   const el=last.current
   // A button that was just disabled keeps the focus until the next frame.
   const lost=document.activeElement===document.body||document.activeElement===el&&(el as HTMLButtonElement).disabled
   if(!el||!lost||snapshot().dialog)return
   if(el.isConnected){
     // A busy button is disabled for a moment and gets its focus back afterwards.
     if((el as HTMLButtonElement).disabled){
       busy.current=true
       clearTimeout(timer.current)
       // Still disabled without working on anything: it has nothing left to do.
       timer.current=window.setTimeout(()=>{
         if(last.current!==el||!el.isConnected||!(el as HTMLButtonElement).disabled||el.getAttribute('aria-busy')||document.activeElement!==document.body||snapshot().dialog)return
         busy.current=false
         const next=path.current.map(p=>p.parent.isConnected?p.parent.querySelector(usable):null).find(Boolean)??document.querySelector('main')
         ;(next as HTMLElement|null)?.focus({preventScroll:true})
       },600)
     }
     else if(busy.current){busy.current=false;(el as HTMLElement).focus({preventScroll:true})}
     return
   }
   last.current=null;busy.current=false
   const near=path.current.find(p=>p.parent.isConnected&&p.parent.closest('main')),row=near?.parent.children[Math.min(near.index,near.parent.children.length-1)]
   const next=row?.matches(usable)?row:row?.querySelector(usable)
   ;((next??document.querySelector('main')) as HTMLElement|null)?.focus({preventScroll:!next||!visible.current})
 })
}
function App(){
 const {page,collapsed,state,runtime,loaded,problem,dialog,dialogId}=useHub()
 const prefs=state.settings
 useLayoutEffect(()=>{
   if(!prefs)return
   const system=matchMedia('(prefers-color-scheme: light)')
   function apply(){
     const light=prefs.theme==='light'||prefs.theme==='system'&&system.matches
     const root=document.documentElement
     root.dataset.theme=light?'light':'dark'
     root.dataset.accent=prefs.accent
     root.dataset.motion=prefs.reducedMotion?'reduce':'full'
     const color=light?'#f4f5f9':'#111218'
     document.body.style.background=color
     void act('appearance',{color})
   }
   apply();system.addEventListener('change',apply)
   return ()=>system.removeEventListener('change',apply)
 },[prefs?.accent,prefs?.theme,prefs?.reducedMotion])
 useEffect(()=>{
   function key(e:KeyboardEvent){
     if(isPanel||!e.ctrlKey||e.altKey||snapshot().dialog)return
     const k=e.key.toLowerCase()
     if(!['k','n','r'].includes(k))return
     e.preventDefault();pop({kind:k==='k'?'search':k==='n'?'note':'reminder'})
   }
   window.addEventListener('keydown',key)
   return ()=>window.removeEventListener('keydown',key)
 },[])
 useKeepFocus()
 useSoundsFollowTimer()
 useEffect(()=>{if(runtime.firstRun&&loaded&&!isPanel&&!localStorage.getItem('welcomed')&&!dialog)pop({kind:'welcome'})},[runtime.firstRun,loaded,dialog])
 if(!loaded)return <div className="splash"><img src={logo} alt="Deskori"/>{problem?<><p>{problem}</p><Button onClick={()=>location.reload()}>Retry</Button></>:<Loading label="Opening Deskori"/>}</div>
 if(isPanel)return <><TrayView/><Message/></>
 const View=routes.find(r=>r.key===page)?.view??Home
 return <div className={'shell'+(collapsed?' collapsed':'')}>
    <Sidebar/><div className="workspace"><TitleBar/><main tabIndex={-1}><div key={page} className={'content '+page+'Page'}><View/></div></main></div>
    <Overlay key={dialogId}/>{!dialog&&<Message/>}
 </div>
}
createRoot(document.getElementById('root')!).render(<App/>)
init()
