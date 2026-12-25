export type Box={x:number;y:number;w:number;h:number}

/** Squarified treemap: areas match the values and shapes stay close to squares. Expects the largest first. */
export function squarify(values:number[],box:Box):Box[]{
 const total=values.reduce((s,v)=>s+Math.max(0,v),0),result:Box[]=[]
 if(!(total>0)||!(box.w>0)||!(box.h>0))return values.map(()=>({x:box.x,y:box.y,w:0,h:0}))
 const scale=box.w*box.h/total
 let {x,y,w,h}=box,from=0
 const areas=values.map(v=>Math.max(0,v)*scale)
 while(from<areas.length){
   const side=Math.max(1e-9,Math.min(w,h))
   let to=from,sum=0,worst=Infinity
   for(;to<areas.length;to++){
     const next=sum+areas[to]
     // The longest shape in this row if one more joins. The first is the largest and the new one the smallest.
     const shape=areas[to]>0?Math.max(side*side*areas[from]/(next*next),next*next/(side*side*areas[to])):Infinity
     if(to>from&&shape>worst)break
     sum=next;worst=shape
   }
   const depth=Math.min(sum/side,w>=h?w:h)
   let at=0
   for(let i=from;i<to;i++){
     const long=sum>0?areas[i]/sum*side:0
     result.push(w>=h?{x,y:y+at,w:depth,h:long}:{x:x+at,y,w:long,h:depth})
     at+=long
   }
   if(w>=h){x+=depth;w=Math.max(0,w-depth)}else{y+=depth;h=Math.max(0,h-depth)}
   from=to
 }
 return result
}

/** How many of the largest get a tile of their own. The others are too small to see or hit and share the last tile. */
export function visibleCount(values:number[],rest:number,area:number,least:number){
 const total=values.reduce((s,v)=>s+v,0)+rest
 if(!(total>0))return 0
 const first=values.findIndex(v=>v/total*area<least)
 return first<0?values.length:first
}

/** The next tile in the direction of an arrow key, or the same one at the edge. */
export function neighbor(boxes:Box[],from:number,key:string){
 const a=boxes[from]
 if(!a)return from
 const side=key==='ArrowLeft'||key==='ArrowRight',sign=key==='ArrowRight'||key==='ArrowDown'?1:-1
 const middle=(b:Box)=>[b.x+b.w/2,b.y+b.h/2]
 const [ax,ay]=middle(a)
 let best=from,least=Infinity
 boxes.forEach((b,i)=>{
   if(i===from||!b.w||!b.h)return
   const [bx,by]=middle(b)
   const ahead=side?(sign>0?b.x-(a.x+a.w):a.x-(b.x+b.w)):(sign>0?b.y-(a.y+a.h):a.y-(b.y+b.h))
   if(ahead<-1)return
   const apart=side?Math.max(0,b.y-ay,ay-b.y-b.h):Math.max(0,b.x-ax,ax-b.x-b.w)
   const score=Math.max(0,ahead)+apart*3+(side?Math.abs(by-ay):Math.abs(bx-ax))/1000
   if(score<least){least=score;best=i}
 })
 return best
}
