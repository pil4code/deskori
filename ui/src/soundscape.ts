/** Calm background sounds, made on this PC. Nothing is downloaded and no recordings are used. */
export const sounds=['rain','waves','wind','fire','brown','white'] as const
export type SoundName=typeof sounds[number]

const fade=.5 // seconds the end of a loop blends into its start
const target:Record<SoundName,number>={rain:.09,waves:.12,wind:.1,fire:.09,brown:.13,white:.06}
const length:Record<SoundName,number>={rain:9,waves:24,wind:20,fire:14,brown:9,white:5}

/** One seamless loop for one ear. `random` is only replaced in tests. */
export function makeLoop(name:SoundName,rate:number,random:()=>number=Math.random){
 const size=Math.round(length[name]*rate),over=Math.round(fade*rate),raw=new Float32Array(size+over)
 const turn=2*Math.PI/size
 let low=0,slow=0,last=0,band=0
 for(let i=0;i<raw.length;i++){
   const white=random()*2-1
   // Whole numbers of turns per loop, so slow swells also meet at the seam.
   const phase=i*turn
   if(name==='white'){low+=(white-low)*.55;raw[i]=low}
   else if(name==='brown'){slow=slow*.996+white*.05;raw[i]=slow}
   else if(name==='rain'){low+=(white-low)*.35;slow+=(low-slow)*.03;raw[i]=(low-slow)*.55}
   else if(name==='waves'){
     const swell=(.5+.5*Math.sin(phase*3-Math.PI/2))**2
     slow=slow*.993+white*.05;low+=(white-low)*(.06+.3*swell)
     raw[i]=slow*(.35+.35*swell)+low*.55*swell
   }
   else if(name==='wind'){
     const gust=.5+.28*Math.sin(phase*2)+.14*Math.sin(phase*5+1)+.08*Math.sin(phase*9+2)
     const pitch=.018+.05*gust
     band+=pitch*last;last+=pitch*(white-band-last*.35)
     raw[i]=last*(.25+gust*.75)
   }
   else{slow=slow*.99+white*.04;raw[i]=slow*.35*(1+.25*Math.sin(phase*7))}
 }
 if(name==='rain')sprinkle(raw,rate,60,random,(t,r)=>Math.sin(t*(2600+r*3800)*6.283)*Math.exp(-t*(260+r*300))*.35,.02)
 if(name==='fire')sprinkle(raw,rate,9,random,(t,r)=>(random()*2-1)*Math.exp(-t*(180+r*900))*(.3+r*r*1.6),.03)
 const out=raw.slice(0,size)
 for(let i=0;i<over;i++){const part=i/over*Math.PI/2;out[i]=raw[i]*Math.sin(part)+raw[size+i]*Math.cos(part)}
 let sum=0,mean=0
 for(const v of out)mean+=v
 mean/=size
 for(const v of out)sum+=(v-mean)**2
 const gain=target[name]/Math.sqrt(sum/size)
 for(let i=0;i<size;i++)out[i]=Math.max(-1,Math.min(1,(out[i]-mean)*gain))
 return out
}
/** Short drops or crackles at random moments. */
function sprinkle(to:Float32Array,rate:number,perSecond:number,random:()=>number,shape:(t:number,r:number)=>number,seconds:number){
 const count=Math.round(to.length/rate*perSecond),span=Math.round(seconds*rate)
 for(let n=0;n<count;n++){
   const at=Math.floor(random()*to.length),r=random(),loud=.3+random()*.7
   for(let i=0;i<span&&at+i<to.length;i++)to[at+i]+=shape(i/rate,r)*loud*Math.min(1,i/12)
 }
}

type Mix={levels:Partial<Record<SoundName,number>>;follow:boolean}
function saved():Mix{
 try{
   const m=JSON.parse(localStorage.getItem('sounds')||'null'),levels:Mix['levels']={}
   for(const s of sounds){const v=m?.levels?.[s];if(typeof v==='number'&&v>0&&v<=100)levels[s]=v}
   return {levels,follow:m?.follow!==false}
 }catch{return {levels:{},follow:true}}
}
type Player=Mix&{playing:boolean}
let state:Player={levels:{},follow:true,playing:false},ready=false
const listeners=new Set<()=>void>()
export const listenSounds=(fn:()=>void)=>{listeners.add(fn);return ()=>{listeners.delete(fn)}}
export function soundState(){if(!ready){ready=true;state={...saved(),playing:false}}return state}
function set(change:Partial<Player>){
 state={...soundState(),...change}
 localStorage.setItem('sounds',JSON.stringify({levels:state.levels,follow:state.follow}))
 listeners.forEach(fn=>fn())
}

let context:AudioContext|null=null,master:GainNode|null=null,resting=0
const voices=new Map<SoundName,{source:AudioBufferSourceNode;gain:GainNode}>()
const loudness=(level:number)=>(level/100)**1.6*2
function sync(){
 const {levels,playing}=soundState()
 clearTimeout(resting) // always, or an older one could silence the next start
 if(playing){
   context??=new AudioContext()
   master??=(()=>{const g=context!.createGain();g.gain.value=0;const guard=context!.createDynamicsCompressor();g.connect(guard);guard.connect(context!.destination);return g})()
   void context.resume()
   for(const name of sounds)if(levels[name]&&!voices.has(name)){
     const buffer=context.createBuffer(2,Math.round(length[name]*context.sampleRate),context.sampleRate)
     for(const ear of [0,1])buffer.copyToChannel(makeLoop(name,context.sampleRate),ear)
     const source=context.createBufferSource(),gain=context.createGain()
     source.buffer=buffer;source.loop=true;gain.gain.value=0
     source.connect(gain);gain.connect(master);source.start()
     voices.set(name,{source,gain})
   }
 }
 if(!context||!master)return
 for(const [name,voice] of voices){
   voice.gain.gain.setTargetAtTime(loudness(levels[name]??0),context.currentTime,.12)
   if(!levels[name]){voices.delete(name);voice.source.stop(context.currentTime+1)}
 }
 master.gain.setTargetAtTime(playing?1:0,context.currentTime,playing?.5:.25)
 // Once faded out, let the audio device sleep.
 if(!playing)resting=window.setTimeout(()=>{for(const v of voices.values())v.source.stop();voices.clear();void context?.suspend()},1800)
}
export function setLevel(name:SoundName,level:number){
 const levels={...soundState().levels}
 if(level>0)levels[name]=Math.min(100,Math.round(level));else delete levels[name]
 set({levels,playing:Object.keys(levels).length>0&&(state.playing||level>0)});sync()
}
export function playSounds(on:boolean){
 if(on&&!Object.keys(soundState().levels).length)set({levels:{rain:50}})
 if(state.playing!==on){set({playing:on});sync()}
}
export const followTimer=(follow:boolean)=>set({follow})
export const soundsActive=()=>context?.state==='running'
