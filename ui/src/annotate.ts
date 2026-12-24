/** The marks of the picture editor: how they are drawn, found and moved. Everything is in pixels of the original picture. */
export type Kind='arrow'|'line'|'box'|'oval'|'pen'|'marker'|'text'|'step'|'blur'|'cover'
export type Point=[number,number]
export type Weight=0|1|2
export type Mark={id:number;kind:Kind;points:Point[];color:string;weight:Weight;text?:string}
export type Area={x:number;y:number;w:number;h:number}
export type Drawing={marks:Mark[];crop:Area|null}
export type Handle={x:number;y:number}

export const font="600 SIZEpx 'Inter Variable','Segoe UI Variable','Segoe UI',sans-serif"
const thickness=[3,6,11],letters=[20,32,50],circles=[14,20,30]
export const freehand=(k:Kind)=>k==='pen'||k==='marker'
export const spot=(k:Kind)=>k==='text'||k==='step'
export const straight=(k:Kind)=>k==='arrow'||k==='line'
/** Lines look the same on a small area and on a picture of three screens. */
export const unit=(width:number,height:number)=>Math.min(5,Math.max(.8,Math.max(width,height)/1500))
export const letterSize=(weight:Weight,u:number)=>Math.round(letters[weight]*u)
const stroke=(m:Mark,u:number)=>thickness[m.weight]*u*(m.kind==='marker'?4:1)

export function boundsOf(points:Point[]):Area{
 let x=Infinity,y=Infinity,r=-Infinity,b=-Infinity
 for(const [px,py] of points){x=Math.min(x,px);y=Math.min(y,py);r=Math.max(r,px);b=Math.max(b,py)}
 return {x,y,w:r-x,h:b-y}
}
let ruler:CanvasRenderingContext2D|null=null
export function textBox(text:string,size:number){
 ruler??=document.createElement('canvas').getContext('2d')!
 ruler.font=font.replace('SIZE',String(size))
 const lines=text.split('\n')
 return {w:Math.max(size*.4,...lines.map(l=>ruler!.measureText(l).width)),h:lines.length*size*1.25}
}
export function frame(m:Mark,u:number):Area{
 const b=boundsOf(m.points)
 if(m.kind==='text')return {...b,...textBox(m.text||'',letterSize(m.weight,u))}
 if(m.kind==='step'){const r=circles[m.weight]*u;return {x:b.x-r,y:b.y-r,w:2*r,h:2*r}}
 if(m.kind==='blur'||m.kind==='cover')return b
 const s=stroke(m,u)/2
 return {x:b.x-s,y:b.y-s,w:b.w+2*s,h:b.h+2*s}
}
/** Which point each handle changes, separately for left/right and up/down. */
export const handles=(m:{kind?:Kind;points:Point[]}):Handle[]=>m.points.length!==2||m.kind&&(freehand(m.kind)||spot(m.kind))?[]:m.kind&&straight(m.kind)?[{x:0,y:0},{x:1,y:1}]:[{x:0,y:0},{x:1,y:0},{x:1,y:1},{x:0,y:1}]
export const handleAt=(points:Point[],h:Handle):Point=>[points[h.x][0],points[h.y][1]]
export const pull=(points:Point[],h:Handle,to:Point)=>points.map(([x,y],i):Point=>[i===h.x?to[0]:x,i===h.y?to[1]:y])
export const shift=(points:Point[],dx:number,dy:number)=>points.map(([x,y]):Point=>[x+dx,y+dy])
/** With Shift: straight lines snap to 45 degrees, shapes get equal sides. */
export function tidy(kind:Kind,[ax,ay]:Point,[bx,by]:Point):Point{
 const dx=bx-ax,dy=by-ay
 if(straight(kind)){const l=Math.hypot(dx,dy),a=Math.round(Math.atan2(dy,dx)/(Math.PI/4))*Math.PI/4;return [ax+Math.cos(a)*l,ay+Math.sin(a)*l]}
 const side=Math.max(Math.abs(dx),Math.abs(dy))
 return [ax+(dx<0?-side:side),ay+(dy<0?-side:side)]
}
function near([px,py]:Point,[ax,ay]:Point,[bx,by]:Point){
 const dx=bx-ax,dy=by-ay,l=dx*dx+dy*dy,t=l?Math.min(1,Math.max(0,((px-ax)*dx+(py-ay)*dy)/l)):0
 return Math.hypot(px-ax-t*dx,py-ay-t*dy)
}
const inside=([x,y]:Point,a:Area,grow=0)=>x>=a.x-grow&&y>=a.y-grow&&x<=a.x+a.w+grow&&y<=a.y+a.h+grow
/** The mark under the pointer, the top one first. Lines and edges win over the empty middle of a shape. */
export function hit(marks:Mark[],at:Point,u:number,slack:number):Mark|undefined{
 const list=[...marks].reverse()
 return list.find(m=>{
   const reach=stroke(m,u)/2+slack
   if(straight(m.kind))return near(at,m.points[0],m.points[1])<=reach
   if(freehand(m.kind))return m.points.some((p,i)=>near(at,p,m.points[Math.max(0,i-1)])<=reach)
   if(m.kind==='box'||m.kind==='oval'){const b=boundsOf(m.points);return inside(at,b,reach)&&!inside(at,b,-reach*(m.kind==='oval'?2:1))}
   return inside(at,frame(m,u),slack)
 })??list.find(m=>(m.kind==='box'||m.kind==='oval')&&inside(at,boundsOf(m.points)))
}
/** Whole pixels inside the picture, or null when nothing is left. */
export function pixels(points:Point[],width:number,height:number):Area|null{
 const b=boundsOf(points)
 const x=Math.max(0,Math.floor(b.x)),y=Math.max(0,Math.floor(b.y)),w=Math.min(width,Math.ceil(b.x+b.w))-x,h=Math.min(height,Math.ceil(b.y+b.h))-y
 return w>0&&h>0?{x,y,w,h}:null
}

const grains=new Map<number,Uint8Array<ArrayBuffer>>()
/** The same random numbers each time a mark is drawn, so it does not flicker while moving. */
function grain(id:number,count:number){
 let list=grains.get(id)
 if(!list||list.length<count){
   const next=new Uint8Array(Math.max(count,512))
   for(let i=0;i<next.length;i+=65536)crypto.getRandomValues(next.subarray(i,i+65536))
   if(list)next.set(list)
   grains.set(id,list=next)
 }
 return list
}
/**
 * Replaces an area with a few flat tiles. Each tile is larger than letters, half of its contrast is thrown away and
 * random noise is added on top, so the text cannot be worked out again from the tile colors.
 */
function pixelate(ctx:CanvasRenderingContext2D,id:number,a:Area,u:number){
 const cell=Math.ceil(Math.max(24*Math.max(1,u),Math.min(a.w,a.h)/8))
 const cols=Math.max(1,Math.round(a.w/cell)),rows=Math.max(1,Math.round(a.h/cell)),step=Math.max(1,Math.floor(cell/16))
 const data=ctx.getImageData(a.x,a.y,a.w,a.h).data,sums=new Float64Array(cols*rows*4),whole=[0,0,0,0]
 for(let y=0;y<a.h;y+=step)for(let x=0;x<a.w;x+=step){
   const from=(y*a.w+x)*4,to=(Math.min(rows-1,Math.floor(y*rows/a.h))*cols+Math.min(cols-1,Math.floor(x*cols/a.w)))*4
   for(let c=0;c<3;c++){sums[to+c]+=data[from+c];whole[c]+=data[from+c]}
   sums[to+3]++;whole[3]++
 }
 const noise=grain(id,cols*rows)
 for(let r=0;r<rows;r++)for(let c=0;c<cols;c++){
   const at=(r*cols+c)*4,n=(noise[r*cols+c]/255-.5)*44
   const color=[0,1,2].map(i=>{
     const mean=whole[i]/whole[3],own=sums[at+3]?sums[at+i]/sums[at+3]:mean
     return Math.round(Math.min(255,Math.max(0,Math.min(224,Math.max(32,(own+mean)/2))+n))/8)*8
   })
   const x=Math.round(c*a.w/cols),y=Math.round(r*a.h/rows)
   ctx.fillStyle='rgb('+color.join(',')+')'
   ctx.fillRect(a.x+x,a.y+y,Math.round((c+1)*a.w/cols)-x,Math.round((r+1)*a.h/rows)-y)
 }
}
function bright(hex:string){const n=parseInt(hex.slice(1),16);return (.299*(n>>16)+.587*(n>>8&255)+.114*(n&255))>160}

function drawMark(ctx:CanvasRenderingContext2D,m:Mark,u:number,number:number){
 const [a,b]=m.points,{width,height}=ctx.canvas,line=stroke(m,u)
 ctx.save()
 ctx.strokeStyle=ctx.fillStyle=m.color;ctx.lineWidth=line;ctx.lineCap=ctx.lineJoin='round'
 ctx.beginPath()
 switch(m.kind){
  case 'blur':case 'cover':{
    const area=pixels(m.points,width,height)
    if(!area)break
    if(m.kind==='blur')pixelate(ctx,m.id,area,u);else ctx.fillRect(area.x,area.y,area.w,area.h)
    break
  }
  case 'line':ctx.moveTo(...a);ctx.lineTo(...b);ctx.stroke();break
  case 'arrow':{
    const length=Math.hypot(b[0]-a[0],b[1]-a[1]),angle=Math.atan2(b[1]-a[1],b[0]-a[0]),head=Math.min(length,line*2.4+10*u)
    const corner=(turn:number):Point=>[b[0]-Math.cos(angle+turn)*head,b[1]-Math.sin(angle+turn)*head]
    ctx.moveTo(...a);ctx.lineTo(b[0]-Math.cos(angle)*head*.7,b[1]-Math.sin(angle)*head*.7);ctx.stroke()
    ctx.lineWidth=line*.6
    ctx.beginPath();ctx.moveTo(...b);ctx.lineTo(...corner(.5));ctx.lineTo(...corner(-.5));ctx.closePath();ctx.fill();ctx.stroke()
    break
  }
  case 'box':ctx.lineJoin='miter';ctx.roundRect(a[0],a[1],b[0]-a[0],b[1]-a[1],Math.min(line,Math.abs(b[0]-a[0])/2,Math.abs(b[1]-a[1])/2));ctx.stroke();break
  case 'oval':ctx.ellipse((a[0]+b[0])/2,(a[1]+b[1])/2,Math.abs(a[0]-b[0])/2,Math.abs(a[1]-b[1])/2,0,0,Math.PI*2);ctx.stroke();break
  case 'marker':ctx.globalAlpha=.42 // falls through
  case 'pen':{
    ctx.moveTo(...a)
    for(let i=1;i<m.points.length-1;i++){const [x,y]=m.points[i],[nx,ny]=m.points[i+1];ctx.quadraticCurveTo(x,y,(x+nx)/2,(y+ny)/2)}
    const end=m.points[m.points.length-1]
    ctx.lineTo(end[0]+(m.points.length===1?.01:0),end[1]);ctx.stroke()
    break
  }
  case 'text':{
    const size=letterSize(m.weight,u)
    ctx.font=font.replace('SIZE',String(size));ctx.textBaseline='middle'
    ctx.strokeStyle=bright(m.color)?'rgba(0,0,0,.6)':'rgba(255,255,255,.85)';ctx.lineWidth=size*.16
    const lines=(m.text??'').split('\n')
    for(const pass of ['strokeText','fillText'] as const)lines.forEach((text,i)=>ctx[pass](text,a[0],a[1]+(i+.5)*size*1.25))
    break
  }
  case 'step':{
    const r=circles[m.weight]*u,light=bright(m.color)
    ctx.arc(a[0],a[1],r-r*.06,0,Math.PI*2);ctx.fill()
    ctx.strokeStyle=light?'rgba(0,0,0,.55)':'white';ctx.lineWidth=r*.12;ctx.stroke()
    ctx.fillStyle=light?'#17181f':'white';ctx.textAlign='center';ctx.textBaseline='middle'
    ctx.font=font.replace('SIZE',String(Math.round(r*(number>99?.8:number>9?1:1.15))));ctx.fillText(String(number),a[0],a[1]+r*.07)
  }
 }
 ctx.restore()
}

export function sheet(width:number,height:number){
 const canvas=document.createElement('canvas')
 canvas.width=width;canvas.height=height
 return canvas
}
/** Draws the marks in order. Marks below the one being changed are kept in a second canvas, so dragging stays smooth. */
export class Painter{
 private layer:HTMLCanvasElement|null=null
 private kept:Mark[]=[]
 constructor(readonly image:HTMLImageElement,readonly width=image.naturalWidth,readonly height=image.naturalHeight){}
 private draw(ctx:CanvasRenderingContext2D,marks:Mark[],from:number,to:number){
   const u=unit(this.width,this.height)
   for(let i=from;i<to;i++)drawMark(ctx,marks[i],u,marks.slice(0,i+1).filter(m=>m.kind==='step').length)
 }
 paint(canvas:HTMLCanvasElement,marks:Mark[],changing=marks.length){
   const ctx=canvas.getContext('2d')!
   ctx.clearRect(0,0,this.width,this.height)
   if(!changing)ctx.drawImage(this.image,0,0,this.width,this.height)
   else{
     this.layer??=sheet(this.width,this.height)
     const back=this.layer.getContext('2d')!
     let same=this.kept.length<=changing&&this.kept.length>0&&this.kept.every((m,i)=>m===marks[i])?this.kept.length:0
     if(!same){back.clearRect(0,0,this.width,this.height);back.drawImage(this.image,0,0,this.width,this.height)}
     this.draw(back,marks,same,changing)
     this.kept=marks.slice(0,changing)
     ctx.drawImage(this.layer,0,0)
   }
   this.draw(ctx,marks,changing,marks.length)
 }
 /** The finished picture in its original resolution, or the cropped part of it. */
 async export({marks,crop}:Drawing):Promise<{blob:Blob;width:number;height:number}>{
   const full=sheet(this.width,this.height)
   this.paint(full,marks)
   let out=full
   if(crop){out=sheet(crop.w,crop.h);out.getContext('2d')!.drawImage(full,crop.x,crop.y,crop.w,crop.h,0,0,crop.w,crop.h)}
   const {width,height}=out
   const blob=await new Promise<Blob|null>(done=>out.toBlob(done,'image/png'))
   full.width=out.width=0 // frees the memory right away
   if(!blob)throw new Error('There is not enough memory to save this picture.')
   return {blob,width,height}
 }
 release(){if(this.layer)this.layer.width=0;this.layer=null;this.kept=[]}
}
