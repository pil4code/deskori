import {useEffect,useRef,useState,type KeyboardEvent} from 'react'
import {AlarmClockPlus,Check,Copy,ListChecks,NotebookPen,Pin,PinOff,Plus,StickyNote,Trash2} from 'lucide-react'
import {act,confirmAction,copy,pop,rpc,snapshot,toast,useHub} from './bridge'
import {when} from './format'
import {Button,Empty,Form,IconButton,Modal,PageTitle,SearchBox,Toggle} from './shared'
import type {Note} from './types'

const box=/^- \[([ xX])\] /
const lineStart=(text:string,at:number)=>at?text.lastIndexOf('\n',at-1)+1:0
/** Adds a box to each line, or removes the boxes when every line has one. */
export function toggleList(text:string,from:number,to:number){
 const start=lineStart(text,from),next=text.indexOf('\n',to),end=next<0?text.length:next
 const lines=text.slice(start,end).split('\n'),all=lines.every(l=>box.test(l))
 const changed=lines.map(l=>all?l.replace(box,''):box.test(l)?l:'- [ ] '+l).join('\n')
 return {start,end,changed}
}
function NoteBody({note}:{note:Note}){
 const [all,setAll]=useState(false)
 const lines=note.body.split('\n').map((text,line)=>({text,line,mark:box.exec(text)?.[1]})),items=lines.filter(l=>l.mark)
 const open=()=>pop({kind:'note',item:note})
 if(!items.length)return <button className="noteContent" onClick={open}><h2 className="ellipsis">{note.title||'Untitled note'}</h2><p>{note.body}</p></button>
 const plain=lines.filter(l=>!l.mark&&l.text.trim()).map(l=>l.text).join('\n'),done=items.filter(l=>l.mark!==' ').length
 return <div className="noteList"><button className="noteContent" onClick={open}><h2 className="ellipsis">{note.title||'Untitled note'}</h2>{plain&&<p>{plain}</p>}</button>
  {(all?items:[...items].sort((a,b)=>Number(a.mark!==' ')-Number(b.mark!==' ')).slice(0,6)).map(l=><button role="checkbox" aria-checked={l.mark!==' '} className="noteCheck" key={l.line} onClick={()=>act('note.check',{id:note.id,line:l.line,text:l.text})}><i>{l.mark!==' '&&<Check size={12}/>}</i><span className="ellipsis">{l.text.slice(6)}</span></button>)}
  {items.length>6&&<div><Button small tone="quiet" aria-expanded={all} onClick={()=>setAll(!all)}>{all?'Show less':`Show ${items.length-6} more`}</Button></div>}
  <small>{done} of {items.length} done</small></div>
}
export function NoteDialog({item}:{item?:Note}){
 const [title,setTitle]=useState(item?.title||''),[body,setBody]=useState(item?.body||''),[pinned,setPinned]=useState(item?.pinned??false)
 const area=useRef<HTMLTextAreaElement>(null)
 // The same note can be open on the desktop. Its typing shows up here until something is typed here as well.
 const [seen,setSeen]=useState(item?.body??''),live=useHub().state.notes.find(n=>n.id===item?.id)?.body??seen,newer=live!==seen&&body!==seen&&live!==body
 useEffect(()=>{if(live!==seen&&(body===seen||body===live)){setSeen(live);setBody(live)}},[live,seen,body])
 /** Types into the field like a person would, so Ctrl+Z still works. */
 function write(from:number,to:number,text:string){
   const a=area.current!
   if(body.length-(to-from)+text.length>30000)return
   a.focus();a.setSelectionRange(from,to)
   if(text)document.execCommand('insertText',false,text)
   else if(from!==to)document.execCommand('delete')
 }
 function list(){const a=area.current!,r=toggleList(body,a.selectionStart,a.selectionEnd);write(r.start,r.end,r.changed)}
 /** Enter continues a list. Enter on an empty item ends it. */
 function key(e:KeyboardEvent<HTMLTextAreaElement>){
   const a=e.currentTarget,at=a.selectionStart
   if(e.key!=='Enter'||e.ctrlKey||e.shiftKey||e.nativeEvent.isComposing||at!==a.selectionEnd)return
   const start=lineStart(body,at),line=body.slice(start,at),rest=body.slice(at).split('\n')[0]
   if(!box.test(line))return
   e.preventDefault()
   if(line.length===6&&!rest)write(start,at,'')
   else write(at,at,'\n- [ ] ')
 }
 async function save(){
   const kept=newer&&!!live.trim()&&!body.includes(live),before=snapshot().state.notes.length
   await rpc('note.save',{id:item?.id,title,body,pinned,...(item?{base:seen}:{})})
   toast('Note saved',kept||item&&snapshot().state.notes.length>before?'The text from the desktop is now a note of its own.':undefined)
 }
 return <Modal title={item?'Edit note':'New note'} wide>
   <Form submit="Save note" onSave={save}>
    <input data-focus aria-label="Note title" placeholder="Title" maxLength={120} value={title} onChange={e=>setTitle(e.target.value)} className="noteTitleInput"/>
    <textarea ref={area} onKeyDown={key} aria-label="Note text" placeholder="Write something…" value={body} maxLength={30000} onChange={e=>setBody(e.target.value)} rows={10}/>
    {newer&&<p className="hint" role="status">This note was also changed on the desktop. If you save, your text here stays in the note and the other text becomes a note of its own.</p>}
    <div className="row"><Button small icon={ListChecks} onClick={list}>Checklist</Button></div>
    <Toggle label="Pin to top" value={pinned} onChange={setPinned} icon={Pin}/>
   </Form>
 </Modal>
}
export function NotesPage(){
 const {state:{notes,settings,stickies=[]}}=useHub()
 const [query,set]=useState('')
 const list=notes.filter(n=>(n.title+' '+n.body).toLowerCase().includes(query.toLowerCase().trim())).sort((a,b)=>Number(b.pinned)-Number(a.pinned)||Date.parse(b.updated)-Date.parse(a.updated))
 const add=()=>pop({kind:'note'})
 return <>
   <PageTitle title="Notes" sub="Saved on this PC."><Button icon={Plus} tone="primary" onClick={add}>New note</Button></PageTitle>
   <div className="toolbar"><SearchBox placeholder="Search title and text" value={query} set={set}/><span className="meta">{list.length} {list.length===1?'note':'notes'}</span></div>
   {list.length?<div className="noteGrid">{list.map(n=><section className={'panel noteCard'+(n.pinned?' pinned':'')} key={n.id}>
     <NoteBody note={n}/>
     <small>{when(n.updated,settings.use24Hour)}</small>
     <div className="row noteActions">
       <IconButton icon={n.pinned?PinOff:Pin} label={n.pinned?'Unpin note':'Pin note'} onClick={()=>act('note.pin',{id:n.id})}/>
       <IconButton icon={Copy} label="Copy note" onClick={()=>copy([n.title,n.body].filter(Boolean).join('\n'))}/>
       <IconButton icon={AlarmClockPlus} label="Turn into a reminder" onClick={()=>pop({kind:'reminder',title:(n.title||n.body.replace(/^- \[[ xX]\] /gm,'').split('\n').find(l=>l.trim())||'').slice(0,160)})}/>
       <IconButton icon={StickyNote} className={stickies.some(k=>k.id===n.id)?'onDesktop':''} aria-pressed={stickies.some(k=>k.id===n.id)} label={stickies.some(k=>k.id===n.id)?'Take off the desktop':'Put on desktop'} onClick={()=>stickies.some(k=>k.id===n.id)?act('sticky.close',{id:n.id}):act('sticky.open',{id:n.id})}/>
       <span className="grow"/>
       <IconButton icon={Trash2} className="dangerHover" label="Delete note" onClick={()=>confirmAction('Delete this note?',n.title||'This note will be removed.','Delete',()=>rpc('note.delete',{id:n.id}),true)}/>
     </div>
   </section>)}</div>:
   <section className="panel"><Empty icon={NotebookPen} title={query?'No matching notes':'A place for your ideas'} sub={query?'Try another search.':'Save a thought, pin it or turn it into a reminder.'}>{!query&&<Button icon={Plus} onClick={add}>Create a note</Button>}</Empty></section>}
 </>
}
