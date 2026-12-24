import {test,expect,type Page} from '@playwright/test'
import {mkdirSync} from 'node:fs'
import {nav,sent,start} from './fixture'

/** A page of black text on white, so every leftover of it is easy to find. */
async function open(page:Page,width=800,height=500,sign=false){
 await page.goto('/')
 const data=await page.evaluate(([w,h,sign])=>{
   const c=document.createElement('canvas');c.width=w;c.height=h
   const g=c.getContext('2d')!
   g.fillStyle='#fff';g.fillRect(0,0,w,h);g.fillStyle='#000';g.font='16px Arial'
   if(sign)g.fillRect(300,100,200,300) // one stroke of a huge letter
   else for(let y=20;y<h;y+=22)g.fillText('Sample text 0123456789 ABCDEFGHIJ abcdefghij '.repeat(6),4,y)
   return c.toDataURL('image/png').split(',')[1]
 },[width,height,+sign])
 await page.route('**/shots/**',r=>r.fulfill({contentType:'image/png',body:Buffer.from(data,'base64')}))
 await page.addInitScript(()=>{
   const parts:string[]=[]
   ;(window as any).parts=parts
   ;(window as any).replies={'shots.save.start':'u1','shots.save.part':(d:any)=>{parts.push(d.data);return null},'shots.save.end':(d:any)=>d.action==='save'?'Copy.png':null,'shots.text':'Room 204','shots.pin.area':true,'shots.recycle':null}
 })
 const errors=await start(page)
 await nav(page,'Captures')
 return errors
}
async function edit(page:Page){
 await page.locator('.shotOpen').first().click()
 await expect(page.locator('.shotPaper canvas')).toBeVisible()
 return (await page.locator('.shotPaper').boundingBox())!
}
async function drag(page:Page,from:[number,number],to:[number,number],keys:string[]=[]){
 for(const k of keys)await page.keyboard.down(k)
 await page.mouse.move(...from);await page.mouse.down();await page.mouse.move((from[0]+to[0])/2,(from[1]+to[1])/2);await page.mouse.move(...to);await page.mouse.up()
 for(const k of keys)await page.keyboard.up(k)
}
/** Decodes what the page sent and reads pixels from it. */
const result=(page:Page,area:[number,number,number,number])=>page.evaluate(async([x,y,w,h])=>{
 const parts=(window as any).parts as string[],bytes=parts.flatMap(p=>[...atob(p)].map(c=>c.charCodeAt(0)))
 const picture=await createImageBitmap(new Blob([new Uint8Array(bytes)],{type:'image/png'}))
 const c=document.createElement('canvas');c.width=picture.width;c.height=picture.height
 const g=c.getContext('2d')!;g.drawImage(picture,0,0)
 const d=g.getImageData(x,y,w,h).data,colors=new Set<string>();let dark=0,white=0
 for(let i=0;i<d.length;i+=4){colors.add(d[i]+','+d[i+1]+','+d[i+2]);if(d[i]<60)dark++;if(d[i]===255&&d[i+1]===255&&d[i+2]===255)white++}
 return {width:picture.width,height:picture.height,colors:colors.size,dark,white,first:[...d.slice(0,3)]}
},area)

test('the gallery groups by day and offers every action',async({page})=>{
 const errors=await open(page)
 await expect(page.locator('.shotDay h2').first()).toBeVisible()
 await expect(page.locator('.shotCard')).toHaveCount(4)
 await expect(page.getByText('Online only')).toBeVisible()
 const card=page.locator('.shotCard').first()
 await card.hover()
 await card.getByRole('button',{name:/^Copy text from/}).click()
 await expect(page.locator('.toast')).toContainText('Room 204')
 await card.getByRole('button',{name:/^Pin to screen/}).click()
 await card.getByRole('button',{name:/^Show in folder/}).click()
 await card.getByRole('button',{name:/^Copy \d/}).click()
 for(const command of ['shots.pin','shots.reveal','shots.copy'])await expect.poll(async()=>(await sent(page,command)).length,command).toBe(1)
 expect((await sent(page,'shots.pin'))[0].name).toMatch(/^Capture [^\\/]*\.png$/)
 await card.getByRole('button',{name:/^Move to Recycle Bin/}).click()
 expect(await sent(page,'shots.recycle')).toHaveLength(0)
 await page.getByRole('dialog').getByRole('button',{name:'Move to Recycle Bin'}).click()
 await expect(page.locator('.shotCard')).toHaveCount(3)
 expect(errors).toEqual([])
})

test('empty, failing and very large folders',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={'shots.list':{items:[],total:0,pins:2}}})
 const errors=await start(page)
 await nav(page,'Captures')
 await expect(page.getByText('No captures yet')).toBeVisible()
 await nav(page,'Close 2 pinned pictures')
 expect(await sent(page,'shots.pins.close')).toHaveLength(1)
 await page.evaluate(()=>{(window as any).fail={'shots.list':'The folder is not available'}})
 await nav(page,'Refresh pictures')
 await expect(page.getByText('The folder is not available')).toBeVisible()
 await page.evaluate(()=>{const w=window as any;w.fail={};const all=Array.from({length:2500},(_,i)=>({name:'p'+i+'.png',at:new Date(Date.now()-i*36e5).toISOString(),size:5e5,online:false,width:100,height:80}));w.all=all;w.replies['shots.list']=(d:any)=>({items:w.all.slice(d.skip,d.skip+d.take),total:w.all.length,pins:0})})
 await nav(page,'Try again')
 await expect(page.locator('.shotCard')).toHaveCount(60)
 await nav(page,'Show more')
 await expect(page.locator('.shotCard')).toHaveCount(120)
 await expect(page.getByText('120 of 2,500 pictures')).toBeVisible()
 // A new screenshot appears on top without losing what was loaded.
 await page.evaluate(()=>{const w=window as any;w.all=[{...w.all[0],name:'new.png',at:new Date(Date.now()+1000).toISOString()},...w.all];w.send('shots',null)})
 await expect(page.locator('.shotCard')).toHaveCount(121)
 await expect(page.locator('.shotCard h3').first()).toHaveText('new')
 expect(errors).toEqual([])
})

test('new screenshots with a delay, and the message offers to edit',async({page})=>{
 const errors=await open(page)
 await page.evaluate(()=>{(window as any).replies['shots.take']={name:'Capture 2026-09-09 14-21-00-000.png',copied:true}})
 await nav(page,'5 sec');await nav(page,'Whole screen')
 expect(await sent(page,'shots.take')).toEqual([{whole:true,delay:5}])
 await expect(page.locator('.toast')).toContainText('Screenshot copied and saved')
 await page.locator('.toast').getByRole('button',{name:'Edit'}).click()
 await expect(page.getByRole('dialog',{name:'Edit picture'})).toBeVisible()
 await page.keyboard.press('Escape')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 await nav(page,'Pin an area')
 expect(await sent(page,'shots.pin.area')).toHaveLength(1)
 expect(errors).toEqual([])
})

test('blurred and covered areas lose their pixels and the size stays right',async({page})=>{
 const errors=await open(page)
 const box=await edit(page),k=box.width/800,at=(x:number,y:number):[number,number]=>[box.x+x*k,box.y+y*k]
 await nav(page,'Blur');await drag(page,at(100,100),at(400,250))
 await nav(page,'Solid cover');await drag(page,at(500,100),at(700,250))
 await nav(page,'Save a copy')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 await expect(page.locator('.toast')).toContainText('Copy.png')
 expect((await sent(page,'shots.save.start'))[0]).toMatchObject({width:800,height:500})
 const hidden=await result(page,[104,104,290,140])
 expect(hidden).toMatchObject({width:800,height:500,dark:0,white:0})
 expect(hidden.colors).toBeLessThanOrEqual(80) // flat tiles, not thousands of blended pixels
 expect(await result(page,[504,104,190,140])).toMatchObject({colors:1,first:[23,24,31]})
 const kept=await result(page,[0,260,800,200])
 expect(kept.dark).toBeGreaterThan(2000);expect(kept.white).toBeGreaterThan(2000)
 expect(errors).toEqual([])
})

test('blur hides letters that are much larger than its tiles',async({page})=>{
 const errors=await open(page,800,500,true)
 const box=await edit(page),k=box.width/800,at=(x:number,y:number):[number,number]=>[box.x+x*k,box.y+y*k]
 await nav(page,'Blur');await drag(page,at(100,80),at(700,420))
 await nav(page,'Save a copy')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 // Average brightness where the letter was and beside it. Only the random part may differ.
 const bright=(area:[number,number,number,number])=>page.evaluate(async([x,y,w,h])=>{
   const bytes=((window as any).parts as string[]).flatMap(p=>[...atob(p)].map(c=>c.charCodeAt(0)))
   const c=document.createElement('canvas');c.width=800;c.height=500
   const g=c.getContext('2d')!;g.drawImage(await createImageBitmap(new Blob([new Uint8Array(bytes)])),0,0)
   const d=g.getImageData(x,y,w,h).data;let sum=0
   for(let i=0;i<d.length;i+=4)sum+=d[i]
   return sum/(d.length/4)
 },area)
 expect(Math.abs(await bright([310,110,180,280])-(await bright([110,110,180,280])+await bright([510,110,180,280]))/2)).toBeLessThan(25)
 expect(errors).toEqual([])
})

test('cropping keeps full resolution of a large picture',async({page})=>{
 const errors=await open(page,3000,1800)
 const box=await edit(page),k=box.width/3000
 expect(k).toBeLessThan(.5)
 await nav(page,'Crop')
 await drag(page,[box.x+300*k,box.y+300*k],[box.x+2100*k,box.y+1500*k])
 await page.keyboard.press('Enter')
 await nav(page,'Save a copy')
 await expect(page.getByRole('dialog')).toHaveCount(0,{timeout:20000}) // slow build machines need longer for this size
 const {width,height}=(await sent(page,'shots.save.start'))[0] as {width:number;height:number}
 expect(Math.abs(width-1800)).toBeLessThan(6);expect(Math.abs(height-1200)).toBeLessThan(6)
 expect(await result(page,[0,0,100,100])).toMatchObject({width,height})
 expect((await page.evaluate(()=>(window as any).calls.filter((c:any)=>c.command==='shots.save.part').map((c:any)=>JSON.stringify(c).length)) as number[]).every(n=>n<240000)).toBe(true)
 expect(errors).toEqual([])
})

test('draw, change, undo and use the keyboard',async({page})=>{
 const errors=await open(page)
 const box=await edit(page),k=box.width/800,at=(x:number,y:number):[number,number]=>[box.x+x*k,box.y+y*k]
 const paper=page.locator('.shotPaper'),count=(n:number)=>expect(paper).toHaveAttribute('aria-label',new RegExp(', '+n+' marks?\\.'))
 await expect(page.getByRole('button',{name:'Save a copy'})).toBeDisabled()
 await drag(page,at(100,80),at(300,200));await count(1)
 await page.keyboard.press('r');await drag(page,at(350,80),at(500,180),['Shift']);await count(2)
 await page.keyboard.press('o');await drag(page,at(520,80),at(700,180));await count(3)
 await page.keyboard.press('p');await drag(page,at(80,300),at(300,330));await count(4)
 await page.keyboard.press('h');await drag(page,at(80,360),at(400,362));await count(5)
 await page.keyboard.press('n');await page.mouse.click(...at(500,300));await page.mouse.click(...at(560,300));await count(7)
 await page.keyboard.press('t');await page.mouse.click(...at(420,380))
 await page.keyboard.type('Look here');await nav(page,'Blue');await page.keyboard.press('Shift+Enter');await page.keyboard.type('Привет 你好')
 await page.keyboard.press('Control+Enter');await count(8)
 await page.keyboard.press('b');await drag(page,at(550,380),at(780,470));await count(9)
 mkdirSync('../artifacts/previews',{recursive:true})
 await page.evaluate(()=>document.fonts.ready);await page.screenshot({path:'../artifacts/previews/editor.png',animations:'disabled'})
 // Select, move, recolor and delete an existing mark.
 await page.keyboard.press('v');await page.mouse.click(...at(200,140))
 await expect(page.locator('.shotPaper circle')).toHaveCount(2)
 const before=await page.locator('.shotPaper circle').first().getAttribute('cx')
 await drag(page,at(200,140),at(230,170))
 await expect(page.locator('.shotPaper circle').first()).not.toHaveAttribute('cx',before!)
 await nav(page,'Green');await expect(page.getByRole('button',{name:'Green'})).toHaveAttribute('aria-pressed','true')
 await page.keyboard.press('Delete');await count(8)
 await page.keyboard.press('Control+z');await count(9)
 for(let i=0;i<3;i++)await page.keyboard.press('Control+z')
 await count(8)
 for(let i=0;i<3;i++)await page.keyboard.press('Control+y')
 await count(9)
 // Without a mouse.
 await page.keyboard.press('a');await paper.focus();await page.keyboard.press('Enter');await count(10)
 const x=await page.locator('.shotPaper circle').first().getAttribute('cx')
 await page.keyboard.press('ArrowRight');await expect(page.locator('.shotPaper circle').first()).not.toHaveAttribute('cx',x!)
 await page.keyboard.press('m');await page.keyboard.press('Control+c')
 await expect(page.locator('.toast')).toContainText('Picture copied')
 expect(await sent(page,'shots.save.end')).toEqual([expect.objectContaining({action:'copy'})])
 await page.keyboard.press('+');await expect(page.locator('.zoomFit')).not.toHaveText('100%')
 await page.keyboard.press('0');await expect(page.locator('.zoomFit')).toHaveText('100%')
 expect(errors).toEqual([])
})

test('edits are never lost without asking',async({page})=>{
 const errors=await open(page)
 const box=await edit(page)
 await drag(page,[box.x+50,box.y+50],[box.x+200,box.y+150])
 await page.keyboard.press('Escape');await expect(page.locator('.shotPaper circle')).toHaveCount(0) // first only lets go of the mark
 await page.keyboard.press('Escape')
 await expect(page.getByRole('alertdialog')).toBeVisible()
 await nav(page,'Keep editing')
 await expect.poll(async()=>(await sent(page,'unsaved')).at(-1)).toEqual({value:true})
 await page.evaluate(()=>(window as any).send('navigate','notes'))
 await expect(page.getByRole('alertdialog')).toBeVisible()
 await nav(page,'Keep editing')
 // Quitting asks as well, and saving then really quits.
 await page.evaluate(()=>(window as any).send('askClose',true))
 await page.getByRole('alertdialog').getByRole('button',{name:'Save a copy'}).click()
 await expect(page.getByRole('dialog')).toHaveCount(0)
 await expect.poll(async()=>(await sent(page,'window')).at(-1)).toEqual({action:'quit'})
 // A failed save keeps everything.
 await page.evaluate(()=>{(window as any).fail={'shots.save.end':'The disk is full'}})
 const again=await edit(page)
 await drag(page,[again.x+50,again.y+50],[again.x+200,again.y+150])
 await page.keyboard.press('Control+s')
 await expect(page.locator('.toast')).toContainText('The disk is full')
 await expect(page.locator('.shotPaper')).toHaveAttribute('aria-label',/1 mark\./)
 expect(errors).toEqual([])
})

test('the editor fits every window, light and dark',async({page})=>{
 const errors=await open(page,2400,1400)
 mkdirSync('../artifacts/previews',{recursive:true})
 await edit(page)
 for(const theme of ['dark','light'])for(const [width,height] of [[850,575],[1100,690],[1360,890]]){
   await page.evaluate(theme=>{const w=(window as any).testWorkspace;w.settings.theme=theme;(window as any).send('state',{...w})},theme)
   await page.setViewportSize({width,height})
   for(const tool of ['Crop','Arrow']){
     await nav(page,tool)
     const over=await page.locator('dialog').evaluate(d=>[d.scrollWidth-d.clientWidth,d.scrollHeight-d.clientHeight,...[...d.querySelectorAll('.shotBar,.formFoot,.shotStage')].map(e=>e.scrollWidth-e.clientWidth)])
     expect(over,theme+width+tool).toEqual([0,0,0,0,0])
     await page.screenshot({path:`../artifacts/previews/editor-${theme}-${width}-${tool}.png`,animations:'disabled'})
   }
 }
 await page.keyboard.press('Escape');await page.setViewportSize({width:1340,height:875})
 await page.screenshot({path:'../artifacts/previews/captures.png',animations:'disabled'})
 expect(errors).toEqual([])
})
