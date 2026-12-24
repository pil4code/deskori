import {useEffect,useRef,useSyncExternalStore,type CSSProperties} from 'react'
import {CloudRain,Flame,Headphones,Pause,Play,Radio,Waves,Wind,AudioLines,type LucideIcon} from 'lucide-react'
import {isPanel,useHub} from './bridge'
import {Button,PanelTitle,Toggle} from './shared'
import {followTimer,listenSounds,playSounds,setLevel,soundState,type SoundName} from './soundscape'
import './sounds.css'

export const useSounds=()=>useSyncExternalStore(listenSounds,soundState)
const list:[SoundName,string,LucideIcon][]=[['rain','Rain',CloudRain],['waves','Waves',Waves],['wind','Wind',Wind],['fire','Fireplace',Flame],['brown','Deep noise',AudioLines],['white','Soft noise',Radio]]

/** Sounds start and pause together with a focus session. Lives in the shell, so it works from every page.
 * The tray panel is a second page with its own speaker, so it stays out of this. */
export function useSoundsFollowTimer(){
 const {state:{clock}}=useHub()
 const running=Boolean(clock?.end&&clock.mode==='focus'),before=useRef(running)
 useEffect(()=>{
   if(isPanel||before.current===running)return
   before.current=running
   const {follow,levels}=soundState()
   if(follow&&Object.keys(levels).length)playSounds(running)
 },[running])
}
export function SoundsPanel(){
 const {levels,playing,follow}=useSounds()
 return <section className="panel soundscape">
  <PanelTitle title="Focus sounds" icon={Headphones}><Button small tone={playing?'normal':'primary'} icon={playing?Pause:Play} onClick={()=>playSounds(!playing)}>{playing?'Pause':'Play'}</Button></PanelTitle>
  <p>Pick one or mix a few. The sounds are made on your PC, so they work offline.</p>
  <div className="soundTiles">{list.map(([key,label,Icon])=>{
    const level=levels[key]??0
    return <div key={key} className={'soundTile'+(level?' on':'')+(level&&playing?' live':'')}>
      <button type="button" aria-pressed={level>0} onClick={()=>setLevel(key,level?0:50)}><Icon size={21}/><span>{label}</span></button>
      <input type="range" className="range" min="0" max="100" step="5" aria-label={label+' volume'} aria-valuetext={level+'%'} value={level} style={{'--value':level+'%'} as CSSProperties} onChange={e=>setLevel(key,+e.target.value)}/>
    </div>})}</div>
  <Toggle label="Follow the focus timer" sub="Your mix starts with a focus session and pauses with it." value={follow} onChange={followTimer}/>
 </section>
}
