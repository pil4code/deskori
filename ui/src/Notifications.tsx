import {useCallback,useEffect,useRef,useState} from 'react'
import {AlarmClock,Bell,BellOff,Check,CheckCheck,Clock3,Flame,Hourglass,Inbox as InboxIcon,Monitor,PlugZap,Receipt,RefreshCw,ShieldCheck,Timer,X} from 'lucide-react'
import {act,confirmAction,report,rpc,settings,useHub,testAlert} from './bridge'
import {when} from './format'
import type {Inbox} from './types'
import {BadgeIcon,Button,Empty,Failed,IconButton,Loading,PageTitle,PanelTitle,Segments,Tool} from './shared'

function SystemInbox(){
 const {state}=useHub()
 const [inbox,set]=useState<Inbox|null>(null),[error,setError]=useState('')
 // Once the list is there, a failure is told in a message. Before that the page itself says it.
 const shown=useRef(false);shown.current=!!inbox
 const load=useCallback(async(command='inbox.read',data={})=>{
   try{setError('');set(await rpc<Inbox>(command,data))}catch(e){setError(e instanceof Error?e.message:'Try again.');if(shown.current)report(e)}
 },[])
 useEffect(()=>{
   if(!inbox)void load()
   const refresh=()=>{if(inbox?.status==='allowed')void load()}
   window.addEventListener('focus',refresh)
   return ()=>window.removeEventListener('focus',refresh)
 },[load,inbox?.status])
 useEffect(()=>{
   if(inbox?.status!=='allowed')return
   const handle=window.setInterval(()=>{if(!document.hidden)void load()},10000)
   return ()=>clearInterval(handle)
 },[inbox?.status,load])
 if(!inbox&&error)return <section className="panel"><Failed error={error} retry={()=>load()}/></section>
 if(!inbox)return <Loading label="Checking Windows access"/>
 if(inbox.status!=='allowed'){
   const portable=inbox.status==='portable',ask=inbox.status==='ask'
   return <section className="panel"><Empty icon={ShieldCheck} title={portable?'Windows inbox unavailable in this build':ask?'Connect your Windows inbox':'Notification access unavailable'}
     sub={portable?'This PC needs the installed version of Deskori for this. Deskori alerts will still work. You can also use Win + N on Windows 11.':
     ask?'Allow Deskori to show notifications from other apps for this session. They are never saved. Some PCs need the installed version of Deskori.':
     'Check notification access in Windows privacy settings, then retry. Some PCs need the installed version of Deskori.'}>
      <div className="wrap">{!portable&&<Button tone="primary" onClick={()=>load('inbox.request')}>{ask?'Request access':'Try again'}</Button>}<Tool tool={ask||portable?'notification':'listener'}>Windows settings</Tool></div>
   </Empty></section>
 }
 return <section className="panel">
  <PanelTitle title="Windows inbox"><Button small tone="quiet" onClick={()=>load('inbox.disconnect')}>Disconnect</Button><IconButton label="Refresh inbox" icon={RefreshCw} onClick={()=>load()}/></PanelTitle>
  {inbox.items.map(item=><div key={item.id} className="listRow alertRow"><BadgeIcon icon={Monitor} color="blue"/><div className="grow"><small>{item.app} · {when(item.at,state.settings.use24Hour)}</small><h3>{item.title}</h3><p>{item.body}</p></div>
   <IconButton label="Dismiss from Windows" icon={X} onClick={()=>confirmAction('Dismiss from Windows?', 'This removes the notification from the Windows notification center.', 'Dismiss',()=>load('inbox.dismiss',{notification:item.id}))}/>
  </div>)}
  {!inbox.items.length&&<Empty icon={InboxIcon} title="No Windows notifications"/>}
 </section>
}

export function NotificationsPage(){
 const {state}=useHub()
 const [tab,setTab]=useState<'all'|'unread'|'system'>('all')
 const unread=state.alerts.filter(a=>!a.read)
 const items=tab==='unread'?unread:state.alerts
 return <>
  <PageTitle title="Notifications" sub={state.settings.quiet?'Deskori banners are paused.':'Reminders, completed timers and device changes.'}>
    <Button icon={state.settings.quiet?Bell:BellOff} onClick={()=>settings({quiet:!state.settings.quiet})}>{state.settings.quiet?'Resume alerts':'Quiet mode'}</Button>
  </PageTitle>
  <div className="toolbar">
    <Segments label="Notification filters" value={tab} set={setTab} items={[['all','Deskori'],['unread','Unread ('+unread.length+')'],['system','Windows']]}/>
    {tab!=='system'&&!!unread.length&&<Button small icon={CheckCheck} onClick={()=>act('alert.read')}>Mark all read</Button>}
  </div>
  {tab==='system'?<SystemInbox/>:
   <section className="panel">
    <PanelTitle title={tab==='all'?'Recent activity':'Unread alerts'}>{tab==='all'&&state.alerts.some(a=>a.read)&&<Button tone="quiet" small onClick={()=>confirmAction('Clear read notifications?', 'Unread alerts and reminder schedules will stay in place.','Clear read',()=>rpc('alert.clear'),true)}>Clear read</Button>}</PanelTitle>
    {!items.length&&<Empty icon={InboxIcon} title="All caught up" sub="New alerts will appear here."><Button icon={Bell} onClick={testAlert}>Send test alert</Button></Empty>}
    {items.map(item=>{
      const r=state.reminders.find(r=>item.related===r.id&&!r.done)
      const reminder=item.kind==='reminder'
      const latest=reminder&&state.alerts.find(a=>a.related===item.related)?.id===item.id
      return <div key={item.id} className={'listRow alertRow'+(item.read?'':' unread')}>
       <BadgeIcon icon={reminder?AlarmClock:item.kind==='focus'?Timer:item.kind==='habit'?Flame:item.kind==='usage'?Hourglass:item.kind==='clock'?Clock3:item.kind==='bill'?Receipt:item.kind==='device'?PlugZap:Bell} color={reminder?'peach':item.kind==='device'?'aqua':'iris'}/>
       <div className="grow">
        <h3>{item.title}</h3><p>{item.body}</p><small>{when(item.at,state.settings.use24Hour)}</small>
        {r&&latest&&!r.snoozeUntil&&<div className="row alertActions">
          <Button small icon={Clock3} onClick={()=>act('reminder.snooze',{id:r.id,minutes:10},'Snoozed for 10 minutes')}>Snooze 10 min</Button>
          {r.repeat==='none'&&<Button small icon={Check} onClick={()=>act('reminder.done',{id:r.id},'Reminder completed')}>Done</Button>}
        </div>}
       </div>
       {!item.read&&<IconButton icon={Check} label="Mark as read" onClick={()=>act('alert.read',{id:item.id})}/>}
       <IconButton label="Dismiss notification" icon={X} onClick={()=>act('alert.clear',{id:item.id})}/>
      </div>
    })}
   </section>}
 </>
}
