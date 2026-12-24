import {useEffect,useLayoutEffect,useRef,useState,type CSSProperties,type KeyboardEvent,type PointerEvent} from 'react'
import {ArrowUpRight,Circle,Copy,Crop,Grid3x3,Highlighter,ListOrdered,LoaderCircle,Minus,MousePointer2,PaintBucket,Pencil,Pin,Plus,Redo2,Save,Slash,Square,Trash2,Type,Undo2,type LucideIcon} from 'lucide-react'
import {close,dismiss,keepEditing,markUnsaved,report,rpc,toast,useHub} from './bridge'
import {Button,Failed,IconButton,Loading,Modal} from './shared'
import {font,frame,freehand,handleAt,handles,hit,letterSize,Painter,pixels,pull,shift,spot,textBox,tidy,unit,type Area,type Drawing,type Handle,type Kind,type Mark,type Point,type Weight} from './annotate'

type Tool=Kind|'select'|'crop'
const tools:[Tool,string,LucideIcon,string,string][]=[
 ['select','Select and move','V','Click a mark to move or change it. Delete removes it.'],
 ['crop','Crop','C','Drag over the part you want to keep, then press Enter.'],
 ['arrow','Arrow','A','Drag to where the arrow should point. Shift keeps it straight.'],
 ['line','Line','L','Drag to draw a line. Shift keeps it straight.'],
 ['box','Rectangle','R','Drag to draw a rectangle. Shift makes a square.'],
 ['oval','Ellipse','O','Drag to draw an ellipse. Shift makes a circle.'],
 ['pen','Pen','P','Draw freely.'],
 ['marker','Highlighter','H','Draw over what should stand out.'],
 ['text','Text','T','Click where the text should start.'],
 ['step','Numbered step','N','Click to place 1, 2, 3 and so on.'],
 ['blur','Blur','B','Drag over what to hide. The saved picture no longer contains it.'],
 ['cover','Solid cover','K','Drag over what to hide. Best for passwords and card numbers.'],
].map(([key,label,letter,hint])=>[key as Tool,label,{select:MousePointer2,crop:Crop,arrow:ArrowUpRight,line:Slash,box:Square,oval:Circle,pen:Pencil,marker:Highlighter,text:Type,step:ListOrdered,blur:Grid3x3,cover:PaintBucket}[key as Tool],letter,hint])
const colors:[string,string][]=[['#ff3b30','Red'],['#ff9500','Orange'],['#ffd60a','Yellow'],['#30b856','Green'],['#0a84ff','Blue'],['#af52de','Purple'],['#17181f','Black'],['#ffffff','White']]
const weights:[Weight,string][]=[[0,'Thin'],[1,'Medium'],[2,'Thick']]
const zooms=[.1,.25,.5,.75,1,1.5,2,3,4,6,8]
type History={past:Drawing[];now:Drawing;future:Drawing[];tag:string}
type Drag={kind:'new'|'move'|'pull';start:Point;points:Point[];handle?:Handle;mark?:Mark;crop?:boolean}
const corners=(a:Area):Point[]=>[[a.x,a.y],[a.x+a.w,a.y+a.h]]
let serial=0

async function send(painter:Painter,drawing:Drawing,name:string,action:'save'|'copy'|'pin'){
 const {blob,width,height}=await painter.export(drawing)
 const id=await rpc<string>('shots.save.start',{length:blob.size,width,height}),piece=135000
 try{
   for(let index=0;index*piece<blob.size;index++){
     const data=await new Promise<string>((done,fail)=>{const r=new FileReader();r.onload=()=>done(String(r.result).split(',')[1]);r.onerror=()=>fail(new Error('Could not read the picture.'));r.readAsDataURL(blob.slice(index*piece,(index+1)*piece))})
     await rpc('shots.save.part',{id,index,data})
   }
   return await rpc<string|null>('shots.save.end',{id,name,action})
 }catch(e){void rpc('shots.save.cancel').catch(()=>{});throw e}
}

export function ShotEditor({name}:{name:string}){
 const [image,setImage]=useState<HTMLImageElement|null>(null),[failed,setFailed]=useState(false),[turn,setTurn]=useState(0)
 useEffect(()=>{
   let live=true
   const picture=new Image()
   setFailed(false);setImage(null)
   picture.onload=async()=>{await document.fonts.load(font.replace('SIZE','20')).catch(()=>{});if(live)setImage(picture)}
   picture.onerror=()=>{if(live)setFailed(true)}
   picture.src='shots/full/'+encodeURIComponent(name)+'?v='+turn
   return ()=>{live=false}
 },[name,turn])
 return <Modal title="Edit picture"><div className="shotEditor">{failed?<Failed error="It may have been moved, or it is too large or damaged." retry={()=>setTurn(n=>n+1)}/>:!image?<Loading label="Opening your picture"/>:<Editor key={turn} image={image} name={name}/>}</div></Modal>
}

function Editor({image,name}:{image:HTMLImageElement;name:string}){
 const {asking}=useHub()
 const [painter]=useState(()=>new Painter(image))
 const {width,height}=painter,u=unit(width,height),whole:Area={x:0,y:0,w:width,h:height}
 const [history,setHistory]=useState<History>({past:[],now:{marks:[],crop:null},future:[],tag:''})
 const {marks,crop}=history.now
 const [tool,setTool]=useState<Tool>('arrow'),[picked,pick]=useState<number|null>(null)
 const [inks,setInks]=useState({main:'#ff3b30',marker:'#ffd60a',cover:'#17181f'}),[weight,setWeight]=useState<Weight>(1)
 const [live,redraw]=useState<Mark|null>(null) // the mark being drawn or changed right now
 const latest=useRef<Mark|null>(null) // the same, up to date even when the mouse is let go before the next frame
 const setLive=(mark:Mark|null)=>{latest.current=mark;redraw(mark)}
 const [frameDraft,setFrameDraft]=useState<Point[]>(corners(whole))
 const [draft,setDraft]=useState<Mark|null>(null) // text being typed
 const [zoom,setZoom]=useState<number|null>(null),[room,setRoom]=useState({w:0,h:0})
 const [busy,setBusy]=useState(''),[said,say]=useState('')
 const canvas=useRef<HTMLCanvasElement>(null),stage=useRef<HTMLDivElement>(null),paper=useRef<HTMLDivElement>(null),drag=useRef<Drag|null>(null)
 const typing=useRef<Mark|null>(null)
 typing.current=draft

 // The newest state also lives in a ref, because saving can follow in the same click that finishes a text.
 const newest=useRef(history)
 const store=(h:History)=>{newest.current=h;setHistory(h)}
 function change(next:Partial<Drawing>,tag=''){
   const h=newest.current,now={...h.now,...next}
   store(tag&&tag===h.tag?{...h,now}:{past:[...h.past,h.now].slice(-200),now,future:[],tag})
 }
 function travel(back:boolean){
   finishText()
   const h=newest.current,from=back?h.past:h.future
   if(!from.length)return
   const now=from[from.length-1]
   store(back?{past:h.past.slice(0,-1),now,future:[...h.future,h.now],tag:''}:{past:[...h.past,h.now],now,future:h.future.slice(0,-1),tag:''})
   pick(null)
 }
 const dirty=marks.length>0||!!crop||!!draft?.text?.trim()
 useEffect(()=>{markUnsaved(dirty)},[dirty])
 useEffect(()=>()=>{markUnsaved(false);painter.release()},[])

 // What is on screen: the kept marks, with the one being changed in its new place.
 const chosen=marks.find(m=>m.id===picked)??null
 const shown=(live?marks.some(m=>m.id===live.id)?marks.map(m=>m.id===live.id?live:m):[...marks,live]:marks).filter(m=>m.id!==draft?.id)
 const changing=live?shown.indexOf(live):shown.length
 useLayoutEffect(()=>{if(canvas.current)painter.paint(canvas.current,shown,changing<0?shown.length:changing)},[marks,live,draft?.id])

 const view=tool==='crop'||!crop?whole:crop
 const fit=room.w?Math.min(1,(room.w-44)/view.w,(room.h-44)/view.h):0
 const scale=zoom??Math.max(.02,fit)
 useLayoutEffect(()=>{
   const box=stage.current!
   const size=new ResizeObserver(()=>setRoom({w:box.clientWidth,h:box.clientHeight}))
   size.observe(box);setRoom({w:box.clientWidth,h:box.clientHeight})
   return ()=>size.disconnect()
 },[])
 const zoomBy=(up:boolean)=>setZoom(z=>{const now=z??fit;return (up?zooms.find(v=>v>now*1.01):[...zooms].reverse().find(v=>v<now*.99))??now})
 const zoomRef=useRef(zoomBy);zoomRef.current=zoomBy
 useEffect(()=>{
   const box=stage.current!
   const wheel=(e:WheelEvent)=>{if(e.ctrlKey){e.preventDefault();zoomRef.current(e.deltaY<0)}}
   box.addEventListener('wheel',wheel,{passive:false})
   return ()=>box.removeEventListener('wheel',wheel)
 },[])

 const inkOf=(k:Tool)=>k==='marker'?'marker':k==='cover'?'cover':'main'
 const activeKind=chosen?.kind??tool,color=chosen?.color??inks[inkOf(tool)],size=chosen?.weight??weight
 const colorful=activeKind!=='blur'&&activeKind!=='crop'&&(activeKind!=='select'),weighty=colorful&&activeKind!=='cover'
 function choose(next:Tool){
   finishText();pick(null)
   if(next==='crop')setFrameDraft(corners(crop??whole))
   setTool(next)
 }
 function update(id:number,values:Partial<Mark>,tag=''){change({marks:newest.current.now.marks.map(m=>m.id===id?{...m,...values}:m)},tag)}
 function setColor(value:string){
   setInks(i=>({...i,[inkOf(chosen?.kind??tool)]:value}))
   if(draft)setDraft({...draft,color:value})
   else if(chosen)update(chosen.id,{color:value},'color'+chosen.id)
 }
 function setSize(value:Weight){
   setWeight(value)
   if(draft)setDraft({...draft,weight:value})
   else if(chosen)update(chosen.id,{weight:value},'weight'+chosen.id)
 }
 function remove(){if(chosen){change({marks:marks.filter(m=>m!==chosen)});pick(null);say('Removed');paper.current?.focus()}}
 function add(mark:Mark){change({marks:[...newest.current.now.marks,mark]});if(!freehand(mark.kind))pick(mark.id);say(tools.find(t=>t[0]===mark.kind)![1]+' added')}
 const make=(kind:Kind,points:Point[]):Mark=>({id:++serial,kind,points,color:inks[inkOf(kind)],weight})

 /** Keeps the typed text as a mark. Empty text goes away. */
 function finishText(){
   const mark=typing.current
   if(!mark)return
   typing.current=null;setDraft(null)
   const text=(mark.text??'').replace(/\s+$/,''),old=newest.current.now.marks.find(m=>m.id===mark.id)
   if(!text.trim()){if(old)change({marks:newest.current.now.marks.filter(m=>m!==old)});pick(null)}
   else if(old){if(old.text!==text||old.color!==mark.color||old.weight!==mark.weight)update(mark.id,{text,color:mark.color,weight:mark.weight})}
   else add({...mark,text})
 }
 function applyCrop(points=frameDraft){
   const area=pixels(points.map(([x,y]):Point=>[Math.round(x),Math.round(y)]),width,height)
   const next=!area||area.w<4||area.h<4||area.w===width&&area.h===height?null:area
   if(JSON.stringify(next)!==JSON.stringify(crop))change({crop:next})
   setTool('select');say(next?'Cropped to '+next.w+' by '+next.h:'Whole picture');paper.current?.focus()
 }

 const at=(e:{clientX:number;clientY:number}):Point=>{const r=paper.current!.getBoundingClientRect();return [view.x+(e.clientX-r.x)/r.width*view.w,view.y+(e.clientY-r.y)/r.height*view.h]}
 const grab=(m:{kind?:Kind;points:Point[]},p:Point)=>handles(m).find(h=>{const [x,y]=handleAt(m.points,h);return Math.hypot(x-p[0],y-p[1])<=11/scale})
 function down(e:PointerEvent){
   if(e.button||busy||drag.current||(e.target as Element).tagName==='TEXTAREA')return
   if(draft){finishText();return}
   const p=at(e)
   paper.current!.setPointerCapture(e.pointerId)
   if(tool==='crop'){
     const handle=grab({points:frameDraft},p),a=pixels(frameDraft,width,height),full=!a||a.w===width&&a.h===height
     const within=a&&p[0]>a.x&&p[1]>a.y&&p[0]<a.x+a.w&&p[1]<a.y+a.h
     drag.current={kind:handle?'pull':within&&!full?'move':'new',start:p,points:frameDraft,handle,crop:true}
     return
   }
   const handle=chosen&&grab(chosen,p)
   if(handle){drag.current={kind:'pull',start:p,points:chosen.points,handle,mark:chosen};return}
   if(tool==='select'){
     const found=hit(marks,p,u,7/scale)
     pick(found?.id??null)
     if(found)drag.current={kind:'move',start:p,points:found.points,mark:found}
     return
   }
   pick(null)
   if(tool==='text'){e.preventDefault();setDraft({...make('text',[[p[0],p[1]-letterSize(weight,u)*.62]]),text:''});return}
   const mark=make(tool,spot(tool)?[p]:freehand(tool)?[p]:[p,p])
   drag.current={kind:'new',start:p,points:mark.points,mark}
   if(tool==='step'||freehand(tool))setLive(mark)
 }
 function move(e:PointerEvent){
   const d=drag.current
   if(!d)return
   let p=at(e)
   if(d.crop){
     p=[Math.min(width,Math.max(0,p[0])),Math.min(height,Math.max(0,p[1]))]
     if(d.kind==='move'){const a=pixels(d.points,width,height)!;setFrameDraft(shift(d.points,Math.min(width-a.x-a.w,Math.max(-a.x,p[0]-d.start[0])),Math.min(height-a.y-a.h,Math.max(-a.y,p[1]-d.start[1]))))}
     else setFrameDraft(d.kind==='pull'?pull(d.points,d.handle!,p):[d.start,p])
     return
   }
   const m=d.mark!
   if(d.kind==='move'||m.kind==='step')setLive({...m,points:shift(d.points,p[0]-d.start[0],p[1]-d.start[1])})
   else if(freehand(m.kind)){
     const points=latest.current!.points,last=points[points.length-1]
     if(Math.hypot(last[0]-p[0],last[1]-p[1])>=1.5/scale)setLive({...m,points:[...points,p]})
   }else if(d.kind==='pull'){
     const other=d.points[d.handle!.x===0?1:0]
     setLive({...m,points:pull(d.points,d.handle!,e.shiftKey&&d.handle!.x===d.handle!.y?tidy(m.kind,other,p):p)})
   }else setLive({...m,points:[d.start,e.shiftKey?tidy(m.kind,d.start,p):p]})
 }
 function up(e:PointerEvent){
   const d=drag.current
   if(!d)return
   move(e)
   drag.current=null
   const small=Math.hypot(...at(e).map((v,i)=>v-d.start[i]) as Point)<4/scale
   if(d.crop){if(d.kind==='new'&&small)setFrameDraft(d.points);return}
   const result=latest.current
   setLive(null)
   if(d.kind==='new'){
     if(result&&(spot(result.kind)||freehand(result.kind)||!small))add(result)
     else{const found=hit(marks,d.start,u,7/scale);if(found)pick(found.id)} // a click on a mark selects it with any tool
   }else if(result&&!small)update(d.mark!.id,{points:result.points})
 }
 function stop(){const d=drag.current;drag.current=null;setLive(null);if(d?.crop)setFrameDraft(d.points);return !!d}
 function edit(mark?:Mark|null){if(mark?.kind==='text'){pick(mark.id);setDraft(mark)}}

 async function run(action:'save'|'copy'|'pin'){
   if(busy)return
   finishText()
   setBusy(action==='save'?'Saving your copy':action==='copy'?'Copying':'Pinning')
   try{
     const saved=await send(painter,newest.current.now,name,action)
     if(action==='save'){close();toast('Saved a copy',saved??undefined);return}
     toast(action==='copy'?'Picture copied':'Pinned. Press Esc on it to close it.')
   }catch(e){report(e)}
   setBusy('')
 }

 function escape(){
   if(asking){keepEditing();paper.current?.focus()}
   else if(stop()){/* only the unfinished drag */}
   else if(draft){finishText();paper.current?.focus()}
   else if(tool==='crop')choose('select')
   else if(picked!==null)pick(null)
   else dismiss()
 }
 function key(e:KeyboardEvent){
   const typed=(e.target as Element).matches('textarea,input'),k=e.key.toLowerCase(),onPaper=e.target===paper.current
   if(e.key==='Escape'){e.preventDefault();e.stopPropagation();escape();return}
   if(asking||busy||drag.current)return
   if(e.ctrlKey&&!e.altKey){
     if(k==='s'){e.preventDefault();if(dirty)void run('save')}
     else if(typed){if(e.key==='Enter'){e.preventDefault();finishText();paper.current?.focus()}}
     else if(k==='z'||k==='y'){e.preventDefault();travel(k==='z'&&!e.shiftKey)}
     else if(k==='c'){e.preventDefault();void run('copy')}
     return
   }
   if(typed||e.altKey&&!e.key.startsWith('Arrow'))return
   const arrow={arrowleft:[-1,0],arrowright:[1,0],arrowup:[0,-1],arrowdown:[0,1]}[k]
   if(arrow&&onPaper){
     const by=(e.shiftKey?10:1)*Math.max(1,Math.round(1/scale)),[dx,dy]=[arrow[0]*by,arrow[1]*by]
     if(tool==='crop'){
       e.preventDefault()
       setFrameDraft(f=>{const [a,b]=corners(pixels(f,width,height)??whole);return e.altKey?[a,[Math.min(width,Math.max(a[0]+4,b[0]+dx)),Math.min(height,Math.max(a[1]+4,b[1]+dy))]]:a[0]+dx<0||b[0]+dx>width||a[1]+dy<0||b[1]+dy>height?f:shift([a,b],dx,dy)})
     }else if(chosen){e.preventDefault();update(chosen.id,{points:e.altKey&&handles(chosen).length?pull(chosen.points,{x:1,y:1},[chosen.points[1][0]+dx,chosen.points[1][1]+dy]):shift(chosen.points,dx,dy)},'nudge'+chosen.id)}
     return
   }
   if((k==='delete'||k==='backspace')&&chosen){e.preventDefault();remove();return}
   if(k==='enter'&&onPaper){
     e.preventDefault()
     if(tool==='crop')applyCrop()
     else if(chosen?.kind==='text')edit(chosen)
     else if(tool!=='select'){
       // For the keyboard: a mark in the middle, which the arrow keys then move and Alt with arrow keys resizes.
       const x=view.x+view.w/2,y=view.y+view.h/2,w=view.w/8,h=view.h/8
       if(tool==='text')setDraft({...make('text',[[x,y]]),text:''})
       else add(make(tool,spot(tool)?[[x,y]]:[[x-w,y-h],[x+w,y+h]]))
     }
     return
   }
   if(k==='m'&&marks.length){pick(marks[(marks.findIndex(m=>m.id===picked)+1)%marks.length].id);paper.current?.focus()}
   else if('123'.includes(k))setSize(Number(k)-1 as Weight)
   else if(k==='+'||k==='=')zoomBy(true)
   else if(k==='-')zoomBy(false)
   else if(k==='0')setZoom(null)
   else{const next=tools.find(t=>t[3].toLowerCase()===k);if(next)choose(next[0]);else return}
   e.preventDefault()
 }

 const cropArea=pixels(frameDraft,width,height)??whole,shape=live??chosen
 const outline=tool!=='crop'&&!draft&&shape&&(live?!freehand(shape.kind)&&drag.current?.kind!=='new':true)?shape:null,box=outline&&frame(outline,u)
 const letters=draft?letterSize(draft.weight,u):0,typedBox=draft?textBox(draft.text+' ',letters):null
 const hint=tools.find(t=>t[0]===tool)![4]
 return <div className="shotTools" onKeyDown={key} aria-busy={!!busy}>
  <div className="shotBar">
   <div className="toolSet" role="group" aria-label="Tools">{tools.map(([id,label,Icon,letter])=><IconButton key={id} icon={Icon} label={label} title={label+' ('+letter+')'} aria-pressed={tool===id} onClick={()=>choose(id)}/>)}</div>
   {tool==='crop'?<div className="toolSet"><small className="shotSize">{Math.round(cropArea.w)} × {Math.round(cropArea.h)}</small><Button small onClick={()=>{setFrameDraft(corners(whole));applyCrop(corners(whole))}}>Whole picture</Button><Button small tone="primary" onClick={()=>applyCrop()}>Crop</Button></div>:<>
   <div className="toolSet inks" role="group" aria-label="Color" data-off={!colorful||undefined}>{colors.map(([hex,label])=><button key={hex} type="button" className="ink" style={{'--dot':hex} as CSSProperties} title={label} aria-label={label} disabled={!colorful} aria-pressed={colorful&&color===hex} onMouseDown={e=>draft&&e.preventDefault()} onClick={()=>setColor(hex)}/>)}</div>
   <div className="toolSet" role="group" aria-label="Thickness">{weights.map(([w,label])=><button key={w} type="button" className="iconButton weight" title={label+' ('+(w+1)+')'} aria-label={label} disabled={!weighty} aria-pressed={weighty&&size===w} onMouseDown={e=>draft&&e.preventDefault()} onClick={()=>setSize(w)}><i style={{height:[2,4,7][w]}}/></button>)}</div></>}
   <span className="grow"/>
   <div className="toolSet"><IconButton icon={Trash2} label="Remove selected mark" disabled={!chosen||!!draft} onClick={remove}/><IconButton icon={Undo2} label="Undo" title="Undo (Ctrl Z)" disabled={!history.past.length} onClick={()=>travel(true)}/><IconButton icon={Redo2} label="Redo" title="Redo (Ctrl Y)" disabled={!history.future.length} onClick={()=>travel(false)}/></div>
  </div>
  <div className="shotStage" ref={stage}>
   <div className="shotPaper" ref={paper} data-focus data-tool={tool} tabIndex={0} role="application" aria-label={'Picture, '+view.w+' by '+view.h+' pixels, '+(marks.length===1?'1 mark':marks.length+' marks')+'. Enter adds a mark, M selects the next one, arrow keys move it.'}
     style={{width:view.w*scale,height:view.h*scale}} onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={stop} onDoubleClick={e=>{if(!draft)edit(hit(marks,at(e),u,7/scale))}}>
    <div className="shotClip"><canvas ref={canvas} width={width} height={height} style={{left:-view.x*scale,top:-view.y*scale,width:width*scale,height:height*scale}}/></div>
    <svg viewBox={[view.x,view.y,view.w,view.h].join(' ')} aria-hidden="true">
     {tool==='crop'&&<><path className="shade" fillRule="evenodd" d={`M0 0H${width}V${height}H0ZM${cropArea.x} ${cropArea.y}V${cropArea.y+cropArea.h}H${cropArea.x+cropArea.w}V${cropArea.y}Z`}/>
      <path className="thirds" d={[1,2].map(i=>`M${cropArea.x+cropArea.w*i/3} ${cropArea.y}v${cropArea.h}M${cropArea.x} ${cropArea.y+cropArea.h*i/3}h${cropArea.w}`).join('')}/><rect className="edge" x={cropArea.x} y={cropArea.y} width={cropArea.w} height={cropArea.h}/></>}
     {box&&!handles(outline!).length&&<rect className="edge" x={box.x-4/scale} y={box.y-4/scale} width={box.w+8/scale} height={box.h+8/scale}/>}
     {(tool==='crop'?handles({points:frameDraft}).map(h=>handleAt(frameDraft,h)):outline?handles(outline).map(h=>handleAt(outline.points,h)):[]).map(([x,y],i)=><circle key={i} cx={x} cy={y} r={6/scale}/>)}
    </svg>
    {draft&&<textarea autoFocus aria-label="Text on the picture" spellCheck={false} maxLength={2000} value={draft.text} onChange={e=>setDraft({...draft,text:e.target.value})} onBlur={e=>{if(!e.relatedTarget||!(e.relatedTarget as Element).closest('.shotBar'))finishText()}}
      style={{left:(draft.points[0][0]-view.x)*scale,top:(draft.points[0][1]-view.y)*scale,fontSize:letters*scale,width:(typedBox!.w+letters)*scale,height:typedBox!.h*scale,color:draft.color}}/>}
   </div>
  </div>
  <span className="srOnly" role="status">{said}</span>
  {asking?<div className="formFoot" role="alertdialog" aria-label="Discard your changes?"><strong className="grow">Discard your changes?</strong><Button autoFocus onClick={()=>{keepEditing();paper.current?.focus()}}>Keep editing</Button><Button disabled={!!busy} icon={busy?LoaderCircle:undefined} className={busy?'busy':''} onClick={()=>run('save')}>Save a copy</Button><Button tone="danger" disabled={!!busy} onClick={close}>Discard</Button></div>:
  <div className="formFoot">
   <div className="row shotZoom"><IconButton icon={Minus} label="Zoom out" onClick={()=>zoomBy(false)}/><button type="button" className="zoomFit" aria-label={'Zoom '+Math.round(scale*100)+'%. Fit to window'} title="Fit to window (0)" onClick={()=>setZoom(null)}>{Math.round(scale*100)}%</button><IconButton icon={Plus} label="Zoom in" onClick={()=>zoomBy(true)}/></div>
   <p className="grow shotHint">{busy?busy+'…':draft?'Press Ctrl Enter or click elsewhere when you are done.':hint}</p>
   <Button icon={Pin} disabled={!!busy} onClick={()=>run('pin')}>Pin</Button><Button icon={Copy} disabled={!!busy} onClick={()=>run('copy')}>Copy</Button>
   <Button tone="primary" icon={busy?LoaderCircle:Save} className={busy?'busy':''} disabled={!!busy||!dirty} title="The original stays as it is" onClick={()=>run('save')}>Save a copy</Button>
  </div>}
 </div>
}
