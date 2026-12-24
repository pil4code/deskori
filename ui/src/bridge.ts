import {useSyncExternalStore} from 'react'
import type {AppAlert,Audio,Clip,Dialog,Hardware,Host,NowPlaying,Page,StartApp,Preferences,Runtime,Sample,Task,Widget,Workspace} from './types'

interface WebBridge {
  postMessage(message:unknown):void
  addEventListener(event:'message', cb:(event:MessageEvent)=>void):void
}
const bridge = (window as unknown as {chrome?:{webview?:WebBridge}}).chrome?.webview
const callbacks = new Map<number, {resolve:(value:unknown)=>void;reject:(e:Error)=>void}>()
let serial = 0
export function rpc<T = unknown>(command:string, data:object={}):Promise<T> {
  return new Promise<T>((resolve, reject)=>{
    if(!bridge) return reject(new Error('Open Deskori.exe to connect to Windows.'))
    const id = ++serial
    const timeout = window.setTimeout(()=>{
      callbacks.delete(id)
      reject(new Error('Windows is taking longer than expected. Try refreshing.'))
    }, ['shortcut.add','properties','inbox.request','care.large','care.clean','care.scan','capture.area','color.pick'].includes(command) ? 600000 : 20000)
    callbacks.set(id, {resolve:v=>{clearTimeout(timeout);resolve(v as T)}, reject:e=>{clearTimeout(timeout);reject(e)}})
    bridge.postMessage({id,command,data})
  })
}

type Toast = {id:number;message:string;detail?:string;error?:boolean;target?:Page}
type Store = {
  state:Workspace;runtime:Runtime;page:Page;dialog:Dialog|null; toast:Toast|null
  info:Host|null;audio:Audio|null;devices:Hardware[]|null;sample:Sample|null;history:Sample[]
  clips:Clip[];media:NowPlaying|null;apps:StartApp[]|null;displayRevision:number
  processes:Task[]|null;collapsed:boolean;widgets:Widget[];loaded:boolean;problem:string
}
export const allWidgets:Widget[] = ['metrics','media','sound','focus','controls','reminders','pins']
function visibleWidgets(){
  try{
    const list=JSON.parse(localStorage.getItem('widgets')||'null')
    if(Array.isArray(list) && list.length && list.every(x=>allWidgets.includes(x))) return list as Widget[]
  }catch{ /* reset invalid layout */ }
  return allWidgets
}
let current:Store = {
  state:{} as Workspace, runtime:{awake:false,startup:false,maximized:false,packaged:false,version:'0.1.0'},
  page:'home',dialog:null,toast:null,info:null,audio:null,devices:null,sample:null,history:[],processes:null,clips:[],media:null,apps:null,displayRevision:0,
  collapsed:localStorage.getItem('compact')==='yes',widgets:visibleWidgets(),loaded:false,problem:''
}

const listeners=new Set<()=>void>()
function listen(fn:()=>void){listeners.add(fn);return ()=>{listeners.delete(fn)}}
export function useHub(){return useSyncExternalStore(listen,()=>current)}
export function snapshot(){return current}
export function update(values:Partial<Store>){current={...current,...values}; listeners.forEach(fn=>fn())}
export function toggleSidebar(){localStorage.setItem('compact',current.collapsed?'no':'yes');update({collapsed:!current.collapsed})}
export function showWidgets(widgets:Widget[]){localStorage.setItem('widgets',JSON.stringify(widgets));update({widgets})}
export const pop = (dialog:Dialog|null)=>update({dialog})
export const close = ()=>pop(null)
/** The tray panel runs the same bundle in its own small window. */
export const isPanel=location.hash==='#panel'
export function go(page:Page){
  if(isPanel){void act('panel.open',{page});return}
  update({page,dialog:null})
  void act('visit',{page})
  document.querySelector('main')?.scrollTo(0,0)
}
export function toast(message:string,detail?:string,error=false,target?:Page) {
  const id=++serial
  update({toast:{message,detail,error,target,id}})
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
      case 'state':update({state:data,loaded:true});break
      case 'sample':{
        const sample = data as Sample
        const keep=current.history.filter(s=>+new Date(sample.at)-+new Date(s.at)<120000)
        update({sample,history:[...keep.slice(-79),sample]})
        break
      }
      case 'info':case 'devices':case 'audio':case 'runtime':case 'processes':case 'clips':case 'media':update({[type]:data});break
      case 'displays':update({displayRevision:current.displayRevision+1,dialog:current.dialog?.kind==='keepMode'?null:current.dialog});break
      case 'banner':{ if(isPanel)break; const a=data as AppAlert;toast(a.title,a.body,false,'alerts');break }
      case 'error':toast(data,undefined,true);break
      case 'navigate':
        if(isPanel)break
        if(data==='search') pop({kind:'search'})
        else if(data==='newReminder') pop({kind:'reminder'})
        else go(data)
        break
    }
  })
  rpc('init').catch(e=>update({problem:e.message}))
}
