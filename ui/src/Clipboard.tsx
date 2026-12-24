import {useEffect,useState} from 'react'
import {ClipboardList,Image,Copy,Eraser,Pin,PinOff,Trash2} from 'lucide-react'
import {act,confirmAction,rpc,settings,useHub} from './bridge'
import {when} from './format'
import {Button,Empty,IconButton,PageTitle,SearchBox,Toggle} from './shared'
import type {Clip} from './types'

export function ClipRow({clip:c,compact=false}:{clip:Clip;compact?:boolean}){
 const {state:{settings:p}}=useHub()
 const color=/^#(?:[\da-f]{3}|[\da-f]{6})$/i.test(c.text.trim())?c.text.trim():null
 const kind=c.image?'image':'text'
 return <div className={'clipRow'+(c.pinned?' pinned':'')}>
   <button className="clipText grow" title="Copy" onClick={()=>act('clip.copy',{id:c.id},'Copied to clipboard')}>
     {c.image?<img className="clipImage" src={c.image.preview} alt={`Copied image, ${c.image.width} by ${c.image.height}`}/>:<span className="clipBody">{color&&<i className="chip" style={{background:color}}/>}{c.text.trim()}{c.length>c.text.length&&'…'}</span>}
     {!compact&&<small>{c.app?c.app+' · ':''}{when(c.at,p.use24Hour)}{c.length>200?' · '+c.length.toLocaleString('en-US')+' characters':''}{c.image?` · ${c.image.width} × ${c.image.height}`:''}</small>}
   </button>
   {!compact&&<><IconButton icon={Copy} label={'Copy '+kind} onClick={()=>act('clip.copy',{id:c.id},'Copied to clipboard')}/>
   <IconButton icon={c.pinned?PinOff:Pin} label={(c.pinned?'Unpin ':'Pin ')+kind} onClick={()=>act('clip.pin',{id:c.id})}/>
   <IconButton icon={Trash2} className="dangerHover" label={'Delete '+kind} onClick={()=>act('clip.delete',{id:c.id})}/></>}
 </div>
}
export function ClipboardPage(){
 const {clips,state:{settings:p}}=useHub()
 const [query,setQuery]=useState('')
 const q=query.trim().toLowerCase()
 const [deep,setDeep]=useState<string[]>([])
 // Long items arrive shortened, so Windows also checks the parts not shown here.
 useEffect(()=>{
   setDeep([])
   if(!q||!clips.some(c=>c.length>c.text.length))return
   let live=true
   const wait=setTimeout(()=>{rpc<string[]>('clip.search',{text:q}).then(ids=>{if(live)setDeep(ids??[])}).catch(()=>{/* the visible part was searched */})},150)
   return ()=>{live=false;clearTimeout(wait)}
 },[q,clips])
 const list=clips.filter(c=>(c.text+' '+(c.app??'')+(c.image?' image picture':'')).toLowerCase().includes(q)||deep.includes(c.id)).sort((a,b)=>Number(b.pinned)-Number(a.pinned))
 return <>
  <PageTitle title="Clipboard" sub="The last 100 things you copied. Select one to copy it again.">
   <Button icon={Eraser} disabled={!clips.some(c=>!c.pinned)} onClick={()=>confirmAction('Clear clipboard history?','Pinned items stay. This cannot be undone.','Clear history',()=>rpc('clip.clear'),true)}>Clear</Button>
  </PageTitle>
  <div className="stack">
   <section className="panel"><Toggle label="Save clipboard history" sub="Encrypted on this PC for your Windows account. Text that password managers mark as private is skipped." icon={ClipboardList} value={p.clipboardHistory} onChange={clipboardHistory=>settings({clipboardHistory})}/>
    {p.clipboardHistory&&<Toggle label="Keep images too" sub="Screenshots and pictures you copy. The newest 20 stay, encrypted like the text." icon={Image} value={p.clipboardImages} onChange={clipboardImages=>settings({clipboardImages})}/>}</section>
   {clips.length>0&&<SearchBox placeholder="Find copied items" value={query} set={setQuery}/>}
   <section className="panel clipList">
    {list.map(c=><ClipRow key={c.id} clip={c}/>)}
    {!list.length&&<Empty icon={ClipboardList} title={q?'No matching items':p.clipboardHistory?'Nothing copied yet':'Clipboard history is off'} sub={q?undefined:p.clipboardHistory?'Copy some text in any app and it shows up here.':'Turn it on to keep a list of what you copy.'}/>}
   </section>
  </div>
 </>
}
