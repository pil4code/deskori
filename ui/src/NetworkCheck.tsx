import {useState} from 'react'
import {CircleCheck,CircleX,Globe2,Router,Search,TriangleAlert} from 'lucide-react'
import {rpc} from './bridge'
import {Button,PanelTitle} from './shared'
import './network.css'

type Result={reading:{connected:boolean;hasRouter:boolean;router:number|null;lost:number;lookup:number|null;internet:number|null;signIn:boolean};verdict:{state:'good'|'warn'|'bad';title:string;advice:string}}
const icons={good:CircleCheck,warn:TriangleAlert,bad:CircleX}
const ms=(n:number)=>n<1?'under 1 ms':n+' ms'
export function NetworkCheckPanel(){
 const [result,setResult]=useState<Result|null>(null),[busy,setBusy]=useState(false),[error,setError]=useState('')
 async function run(){
   setBusy(true);setError('')
   try{setResult(await rpc<Result>('net.check'))}
   catch(e){setResult(null);setError(e instanceof Error?e.message:'The check did not finish.')}
   finally{setBusy(false)}
 }
 const r=result?.reading,v=result?.verdict,Icon=v&&icons[v.state]
 const steps=r?.connected?[
   {name:'Router',icon:Router,value:!r.hasRouter?'Not found':r.router===null?'Does not answer':ms(r.router)+(r.lost?', '+r.lost+'% lost':'')},
   {name:'Finding websites',icon:Search,value:r.lookup===null?r.internet===null?'Failed':'Through a proxy':ms(r.lookup)},
   {name:'Internet',icon:Globe2,value:r.internet===null?'Failed':r.signIn?'Sign-in needed':ms(r.internet)},
 ]:[]
 return <section className="panel netCheck" aria-label="Connection check">
  <PanelTitle title="Connection check" icon={Globe2}><Button small disabled={busy} aria-busy={busy||undefined} onClick={run}>{busy?'Checking…':result||error?'Check again':'Check now'}</Button></PanelTitle>
  <div aria-live="polite" aria-busy={busy}>
   {error?<p className="errorText" role="alert">{error}</p>:v&&Icon?<div className={busy?'netResult old':'netResult'}>
     <div className={'netVerdict '+v.state}><Icon size={24}/><div><h3>{v.title}</h3><p>{v.advice}</p></div></div>
     {steps.length>0&&<dl className="netSteps">{steps.map(({name,icon:I,value})=><div key={name}><dt><I size={15}/>{name}</dt><dd>{value}</dd></div>)}</dl>}
   </div>:<p className="hint">Finds out where a slow or broken connection gets stuck. It contacts your router and the Microsoft test page that Windows uses, only when you press the button.</p>}
  </div>
 </section>
}
