import {useState} from 'react'
import {AlarmClockPlus,Copy,NotebookPen,Pin,PinOff,Plus,Trash2} from 'lucide-react'
import {act,confirmAction,copy,pop,rpc,toast,useHub} from './bridge'
import {when} from './format'
import {Button,Empty,Form,IconButton,Modal,PageTitle,SearchBox,Toggle} from './shared'
import type {Note} from './types'

export function NoteDialog({item}:{item?:Note}){
 const [title,setTitle]=useState(item?.title||''),[body,setBody]=useState(item?.body||''),[pinned,setPinned]=useState(item?.pinned??false)
 async function save(){
   await rpc('note.save',{id:item?.id,title,body,pinned})
   toast('Note saved')
 }
 return <Modal title={item?'Edit note':'New note'} wide>
   <Form submit="Save note" onSave={save}>
    <input data-focus aria-label="Note title" placeholder="Title" maxLength={120} value={title} onChange={e=>setTitle(e.target.value)} className="noteTitleInput"/>
    <textarea aria-label="Note text" placeholder="Write something…" value={body} maxLength={30000} onChange={e=>setBody(e.target.value)} rows={10}/>
    <Toggle label="Pin to top" value={pinned} onChange={setPinned} icon={Pin}/>
   </Form>
 </Modal>
}
export function NotesPage(){
 const {state:{notes,settings}}=useHub()
 const [query,set]=useState('')
 const list=notes.filter(n=>(n.title+' '+n.body).toLowerCase().includes(query.toLowerCase().trim())).sort((a,b)=>Number(b.pinned)-Number(a.pinned)||Date.parse(b.updated)-Date.parse(a.updated))
 const add=()=>pop({kind:'note'})
 return <>
   <PageTitle title="Notes" sub="Saved on this PC."><Button icon={Plus} tone="primary" onClick={add}>New note</Button></PageTitle>
   <div className="toolbar"><SearchBox placeholder="Search title and text" value={query} set={set}/><span className="meta">{list.length} {list.length===1?'note':'notes'}</span></div>
   {list.length?<div className="noteGrid">{list.map(n=><section className={'panel noteCard'+(n.pinned?' pinned':'')} key={n.id}>
     <button className="noteContent" onClick={()=>pop({kind:'note',item:n})}>
       <h2 className="ellipsis">{n.title||'Untitled note'}</h2><p>{n.body}</p>
     </button>
     <small>{when(n.updated,settings.use24Hour)}</small>
     <div className="row noteActions">
       <IconButton icon={n.pinned?PinOff:Pin} label={n.pinned?'Unpin note':'Pin note'} onClick={()=>act('note.pin',{id:n.id})}/>
       <IconButton icon={Copy} label="Copy note" onClick={()=>copy([n.title,n.body].filter(Boolean).join('\n'))}/>
       <IconButton icon={AlarmClockPlus} label="Turn into a reminder" onClick={()=>pop({kind:'reminder',title:(n.title||n.body).slice(0,160)})}/>
       <span className="grow"/>
       <IconButton icon={Trash2} className="dangerHover" label="Delete note" onClick={()=>confirmAction('Delete this note?',n.title||'This note will be removed.','Delete',()=>rpc('note.delete',{id:n.id}),true)}/>
     </div>
   </section>)}</div>:
   <section className="panel"><Empty icon={NotebookPen} title={query?'No matching notes':'A place for your ideas'} sub={query?'Try another search.':'Save a thought, pin it or turn it into a reminder.'}>{!query&&<Button icon={Plus} onClick={add}>Create a note</Button>}</Empty></section>}
 </>
}
