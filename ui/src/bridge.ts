import {useSyncExternalStore} from 'react'
import type {AppAlert,Audio,Clip,Dialog,Hardware,Host,NowPlaying,Page,StartApp,Preferences,Runtime,Sample,Tape,Task,Widget,Workspace} from './types'

interface WebBridge {
  postMessage(message:unknown):void
  postMessageWithAdditionalObjects(message:unknown,objects:ArrayLike<unknown>):void
  addEventListener(event:'message', cb:(event:MessageEvent)=>void):void
}
const bridge = (window as unknown as {chrome?:{webview?:WebBridge}}).chrome?.webview
const callbacks = new Map<number, {resolve:(value:unknown)=>void;reject:(e:Error)=>void}>()
let serial = 0
/** @param files Dropped files. Windows learns where they are, the page never does. */
export function rpc<T = unknown>(command:string, data:object={}, files?:File[]):Promise<T> {
  return new Promise<T>((resolve, reject)=>{
    if(!bridge) return reject(new Error('Open Deskori.exe to connect to Windows.'))
    const id = ++serial
    const timeout = window.setTimeout(()=>{
      callbacks.delete(id)
      reject(new Error('Windows is taking longer than expected. Try refreshing.'))
    }, /^(files\.(rename|same|pictures|check)|tidy\.(pick|plan|run|undo|rule|shelf))(\.|$)/.test(command) ? 86400000 : ['shortcut.add','backup.save','backup.load','text.qr.save','bills.export','properties','inbox.request','care.large','care.clean','care.scan','capture.area','capture.text','color.pick','shortcut.launch','apps.launch','care.recycle','shots.take','shots.pin.area','shots.recycle','shots.text','net.check','storage.pick','storage.recycle','recorder.start','recorder.stop','recorder.recycle','recorder.leftovers'].includes(command) ? 600000 : 20000)
    callbacks.set(id, {resolve:v=>{clearTimeout(timeout);resolve(v as T)}, reject:e=>{clearTimeout(timeout);reject(e)}})
    if(files)bridge.postMessageWithAdditionalObjects({id,command,data},files)
    else bridge.postMessage({id,command,data})
  })
}

type Toast = {id:number;message:string;detail?:string;error?:boolean;target?:Page;action?:{label:string;run:()=>void}}
type Store = {
  state:Workspace;runtime:Runtime;page:Page;dialog:Dialog|null; dialogId:number; toast:Toast|null
  info:Host|null;audio:Audio|null;devices:Hardware[]|null;sample:Sample|null;history:Sample[]
  clips:Clip[];media:NowPlaying|null;tape:Tape|null;apps:StartApp[]|null;displayRevision:number;shotsRevision:number;asking:boolean
  processes:Task[]|null;collapsed:boolean;widgets:Widget[];loaded:boolean;problem:string
}
export const allWidgets:Widget[] = ['metrics','media','sound','focus','controls','reminders','habits','tasks','pins']
/** Older versions kept the layout in the page. The saved one wins, so backups include it. */
function visibleWidgets(saved?:string[]|null){
  try{
    const list=saved??JSON.parse(localStorage.getItem('widgets')||'null')
    if(Array.isArray(list) && list.length && list.every(x=>allWidgets.includes(x as Widget))) return list as Widget[]
  }catch{ /* reset invalid layout */ }
  return allWidgets
}
let current:Store = {
  state:{} as Workspace, runtime:{awake:false,startup:false,maximized:false,packaged:false,version:'0.1.0'},
  page:'home',dialog:null,dialogId:0,toast:null,info:null,audio:null,devices:null,sample:null,history:[],processes:null,clips:[],media:null,tape:null,apps:null,displayRevision:0,shotsRevision:0,asking:false,
  collapsed:localStorage.getItem('compact')==='yes',widgets:visibleWidgets(),loaded:false,problem:''
}

const listeners=new Set<()=>void>()
function listen(fn:()=>void){listeners.add(fn);return ()=>{listeners.delete(fn)}}
export function useHub(){return useSyncExternalStore(listen,()=>current)}
export function snapshot(){return current}
export function update(values:Partial<Store>){current={...current,...values}; listeners.forEach(fn=>fn())}
export function toggleSidebar(){localStorage.setItem('compact',current.collapsed?'no':'yes');update({collapsed:!current.collapsed})}
/** Set while an open form has edits that were not saved yet. */
let unsaved=false
/** Moves a layout kept by an older version into the saved settings, so backups include it. */
function moveLayout(state:Workspace){
  const saved=state.settings
  if(!saved||saved.widgets||saved.tiles||!localStorage.getItem('widgets')&&!localStorage.getItem('tiles'))return
  let tiles:unknown=null
  try{tiles=JSON.parse(localStorage.getItem('tiles')||'null')}catch{ /* damaged, use the default */ }
  rpc('settings',{...saved,widgets:visibleWidgets(),tiles:Array.isArray(tiles)&&tiles.every(t=>typeof t==='string')?tiles:null})
    .then(()=>{localStorage.removeItem('widgets');localStorage.removeItem('tiles')}).catch(()=>{/* tried again next time */})
}
/** Deskori was asked to quit while a form was open. */
let leaving=false
export const markUnsaved=(value:boolean)=>{
  if(value===unsaved)return
  unsaved=value
  if(!isPanel)rpc('unsaved',{value}).catch(()=>{/* only used to ask before quitting */})
}
export const pop = (dialog:Dialog|null)=>{
  const quit=leaving&&(current.asking||!unsaved)
  leaving=false
  markUnsaved(false)
  update({dialog,asking:false,dialogId:current.dialogId+1})
  if(quit&&!dialog)void act('window',{action:'quit'})
}
export const close = ()=>pop(null)
export function keepEditing(){leaving=false;update({asking:false})}
/** Closes the open dialog, or asks first when that would lose typed text. */
export function dismiss(){if(mayLeave())close()}
/** False when an open form has unsaved edits. The form then asks what to do. */
export function mayLeave(){if(unsaved)update({asking:true});return !unsaved}
/** The tray panel runs the same bundle in its own small window. */
export const isPanel=location.hash==='#panel'
export function go(page:Page){
  if(isPanel){void act('panel.open',{page});return}
  markUnsaved(false)
  update({page,dialog:null,asking:false})
  void act('visit',{page})
  document.querySelector('main')?.scrollTo(0,0)
}
export function toast(message:string,detail?:string,error=false,target?:Page,action?:Toast['action']) {
  const id=++serial
  update({toast:{message,detail,error,target,action,id}})
  window.setTimeout(()=>{if(current.toast?.id===id) update({toast:null})},error||detail ? 5600:2700)
}
export function report(error:unknown){toast(error instanceof Error ? error.message:'Action failed. Try again.',undefined,true)}
export async function act(command:string,data:object={},message?:string){
  try{await rpc(command,data);if(message) toast(message);return true}
  catch(e){report(e);return false}
}
export const settings=(change:Partial<Preferences>)=>act('settings',{...current.state.settings,...change})
export const openTool=(key:string)=>act('open',{key})
export const copy=(text:string)=>act('copy',{text},'Copied to clipboard')
export const confirmAction = (title:string,body:string,action:string,ok:()=>Promise<unknown>,destructive=false)=>
  pop({kind:'confirm',title,body,action,ok,destructive})
export function init(){
  bridge?.addEventListener('message',({data:message})=>{
    const {type,data}=message
    switch(type){
      case 'reply': {
        const cb=callbacks.get(message.id)
        if(cb){callbacks.delete(message.id);if(message.error) cb.reject(new Error(message.error));else cb.resolve(message.result)}
        break
      }
      case 'state':if(!current.loaded&&!isPanel)moveLayout(data);update({state:data,loaded:true,widgets:visibleWidgets(data.settings?.widgets)});break
      case 'askClose':if(isPanel)break;void rpc('asked').catch(()=>{});leaving=true;if(mayLeave())pop(null);break
      case 'sample':{
        const sample = data as Sample
        const keep=current.history.filter(s=>+new Date(sample.at)-+new Date(s.at)<120000)
        update({sample,history:[...keep.slice(-79),sample]})
        break
      }
      case 'info':case 'devices':case 'audio':case 'runtime':case 'processes':case 'clips':case 'media':update({[type]:data});break
      case 'mediaTime':if(current.media)update({media:{...current.media,position:data}});break
      case 'displays':if(data==='refresh')update({displayRevision:current.displayRevision+1});else update({displayRevision:current.displayRevision+1,dialog:current.dialog?.kind==='keepMode'?null:current.dialog});break
      case 'shots':update({shotsRevision:current.shotsRevision+1});break
      case 'banner':{ if(isPanel)break; const a=data as AppAlert;toast(a.title,a.body,false,'alerts');break }
      case 'storage':window.dispatchEvent(new CustomEvent('storagemap',{detail:data}));break
      case 'recorder':update({tape:data});break
      case 'recordings':case 'recorderLevel':case 'recorderDone':window.dispatchEvent(new CustomEvent(type,{detail:data}));break
      case 'files':window.dispatchEvent(new CustomEvent('files',{detail:data}));break
      case 'error':toast(data,undefined,true);break
      case 'navigate':
        if(isPanel||current.dialog?.kind==='keepMode')break
        if(!mayLeave())break
        if(data==='search') pop({kind:'search'})
        else if(data==='newReminder') pop({kind:'reminder'})
        else go(data)
        break
    }
  })
  if(!isPanel)void act('visit',{page:'home'}) // after a reload Windows may still remember another page
  rpc('init').catch(e=>update({problem:e.message}))
}

export async function testAlert(){
 const {quiet,banners}=current.state.settings
 try{
   await rpc('banner.test')
   if(quiet||!banners)toast('Test alert added to Notifications','No banner, because '+(quiet?'quiet mode is on.':'banners are turned off in Settings.'))
 }catch(e){report(e)}
}
