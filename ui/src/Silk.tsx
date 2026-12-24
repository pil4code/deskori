import {memo, useEffect, useRef} from 'react'

// A family of cubic curves forms a folded, illuminated ribbon. Draw once at screen resolution.
export const Silk=memo(function Silk({variant='violet'}:{variant?:'violet'|'ocean'|'rose'}){
 const ref=useRef<HTMLCanvasElement>(null)
 useEffect(()=>{
   const canvas=ref.current!,ctx=canvas.getContext('2d')!
   function paint(){
     const w=canvas.clientWidth,h=canvas.clientHeight,scale=Math.min(2,window.devicePixelRatio)
     if(!w||!h)return
     canvas.width=Math.round(w*scale);canvas.height=Math.round(h*scale)
     ctx.setTransform(w*scale/520,0,0,h*scale/260,0,0)
     ctx.clearRect(0,0,520,260)
     const glow=(x:number,y:number,r:number,color:string)=>{
        const grad=ctx.createRadialGradient(x,y,0,x,y,r)
        grad.addColorStop(0,color);grad.addColorStop(1,'transparent')
        ctx.fillStyle=grad;ctx.fillRect(0,0,520,260)
     }
     ctx.globalCompositeOperation='screen'
     glow(460,80,265,'#3926bd99')
     glow(319,245,200,'#5854fa85')
     glow(425,219,140,'#d858f66e')
     function ribbon(count:number,points:(u:number)=>number[],colors:string[],intensity:number){
       const g=ctx.createLinearGradient(100,250,520,75)
       colors.forEach((c,i)=>g.addColorStop(i/(colors.length-1),c))
       ctx.strokeStyle=g
       for(let i=0;i<count;i++){
         const u=i/(count-1),coords=points(u)
         ctx.beginPath();ctx.moveTo(coords[0],coords[1])
         for(let j=2;j+5<coords.length;j+=6)ctx.bezierCurveTo(coords[j],coords[j+1],coords[j+2],coords[j+3],coords[j+4],coords[j+5])
         ctx.lineWidth=i%8===0?.85:1.05
         const edge=Math.pow(Math.abs(u-.5)*2,6)
         ctx.globalAlpha=Math.min(.99,intensity*(.07+.38*edge+(i%8===0?.06:0)))
         ctx.stroke()
       }
     }
     ribbon(100,u=>[120,300,280,280-145*u,332,236+110*u,390,110+55*u,443,0+150*u,485,102+110*u,560,-20+30*u],
       ['#14135f','#443bf8','#6c93ff','#8492ff','#4687fa'],.57)
     ribbon(176,u=>[32,315,200,290-70*u,286,136+120*u,356,168+44*u,442,207-35*u,426,12+180*u,564,-45+20*u],
       ['#112592','#437cff','#68bbff','#9474ff','#dc9eff'],.7)
     ribbon(112,u=>[106,330,247,219+110*u,269,164+60*u,364,214-30*u,440,254-75*u,472,119-180*u,575,146-100*u],
       ['#132586','#455adb','#7852ff','#ec72e9','#b882ff'],.57)
     ctx.globalAlpha=1
   }
   const observer=new ResizeObserver(paint);observer.observe(canvas);paint()
   return ()=>observer.disconnect()
 },[])
 return <canvas aria-hidden="true" ref={ref} className={'silk '+variant}/>
})
