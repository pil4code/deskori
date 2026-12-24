import {Music2,Pause,Play,SkipBack,SkipForward} from 'lucide-react'
import {act,useHub} from './bridge'
import {countdown} from './format'
import {BadgeIcon,IconButton} from './shared'

export function MediaCard({compact=false}:{compact?:boolean}){
 const {media:m}=useHub()
 if(!m)return null
 const send=(action:string)=>act('media.control',{action})
 return <section className={'panel mediaCard'+(compact?' compactMedia':'')} aria-label="Now playing">
   {m.art&&<img className="mediaGlow" src={m.art} alt=""/>}
   {m.art?<img className="cover" src={m.art} alt=""/>:<BadgeIcon icon={Music2} color="pink" size={24}/>}
   <div className="grow mediaText">
     <small className="ellipsis">{m.app}</small>
     <h3 className="ellipsis" title={m.title}>{m.title}</h3>
     <p className="ellipsis">{m.artist||'Unknown artist'}</p>
     {!compact&&m.duration>0&&<div className="mediaTime"><span>{countdown(Math.floor(m.position))}</span><div className="usage"><div style={{width:m.position/m.duration*100+'%'}}/></div><span>{countdown(Math.floor(m.duration))}</span></div>}
   </div>
   <div className="row mediaButtons">
     <IconButton icon={SkipBack} label="Previous track" disabled={!m.canPrevious} onClick={()=>send('previous')}/>
     <IconButton className="playButton" icon={m.playing?Pause:Play} size={19} label={m.playing?'Pause media':'Play media'} onClick={()=>send('toggle')}/>
     <IconButton icon={SkipForward} label="Next track" disabled={!m.canNext} onClick={()=>send('next')}/>
   </div>
 </section>
}
