import {test,expect} from '@playwright/test'
import {mkdirSync} from 'node:fs'
import {nav,sent,start} from './fixture'
import {heatmap,shift,stats} from '../src/streaks'
import type {Habit} from '../src/types'

const habit=(change:Partial<Habit>={}):Habit=>({id:'h',name:'Read',icon:'book',accent:'iris',plans:[{from:'2026-03-01',days:[0,1,2,3,4,5,6],target:1}],log:{},nudge:null,archived:false,...change})
const log=(...days:string[])=>Object.fromEntries(days.map(d=>[d,1]))

test('streaks forgive days off and an open today',()=>{
 expect(shift('2026-03-29',1)).toBe('2026-03-30') // clocks change in Europe
 expect(shift('2024-03-01',-1)).toBe('2024-02-29')
 const h=habit({log:log('2026-03-02','2026-03-03','2026-03-04','2026-03-06','2026-03-07')})
 expect(stats(h,'2026-03-08')).toEqual({streak:2,best:3,rate:71}) // 5 of 7, today is open
 expect(stats(h,'2026-03-09').streak).toBe(0)
 const work=habit({plans:[{from:'2026-03-02',days:[1,3,5],target:1}],log:log('2026-03-02','2026-03-04','2026-03-06')})
 expect(stats(work,'2026-03-09')).toEqual({streak:3,best:3,rate:100})
 expect(stats(work,'2026-03-10').streak).toBe(0)
 const raised=habit({plans:[{from:'2026-03-02',days:[0,1,2,3,4,5,6],target:1},{from:'2026-03-04',days:[0,1,2,3,4,5,6],target:8}],log:{'2026-03-02':1,'2026-03-03':1,'2026-03-04':8,'2026-03-05':3}})
 expect(stats(raised,'2026-03-05')).toMatchObject({streak:3,best:3})
 const paused=habit({plans:[{from:'2026-03-01',days:[0,1,2,3,4,5,6],target:1},{from:'2026-03-03',days:[],target:1},{from:'2026-03-20',days:[0,1,2,3,4,5,6],target:1}],log:log('2026-03-01','2026-03-02','2026-03-20')})
 expect(stats(paused,'2026-03-20').streak).toBe(3)
 expect(stats(habit(),'2026-03-01')).toEqual({streak:0,best:0,rate:null})
 const map=heatmap(raised,'2026-03-05')
 expect(map).toHaveLength(17)
 expect(map.at(-1)!.map(c=>c.state)).toEqual(['done','done','done','part'])
 expect(map[0][0].state).toBe('before')
})

test('tick, count, fix a past day, edit, reorder, archive and delete',async({page})=>{
 const errors=await start(page)
 await nav(page,'Habits')
 await expect(page.getByText('1 of 3 done today')).toBeVisible()
 await nav(page,'One more for Drink water')
 await page.getByRole('checkbox',{name:'Evening walk today'}).click()
 await page.getByRole('region',{name:'Read a few pages'}).getByRole('checkbox',{name:'Thursday, September 3'}).click()
 await expect.poll(()=>sent(page,'habit.tick')).toEqual([{id:'h1',date:'2026-09-09',by:1},{id:'h3',date:'2026-09-09',done:true},{id:'h2',date:'2026-09-03',done:false}])
 await expect(page.getByRole('region',{name:'Drink water'}).locator('.habitDays button')).toHaveCount(8)
 await expect(page.getByRole('button',{name:'Move Drink water up'})).toBeDisabled()
 await nav(page,'Move Drink water down');await nav(page,'Archive Evening walk');await nav(page,'Restore Practice guitar')
 expect(await sent(page,'habit.move')).toEqual([{id:'h1',by:1}])
 expect(await sent(page,'habit.archive')).toEqual([{id:'h3',value:true},{id:'h4',value:false}])
 await nav(page,'Delete Practice guitar')
 await expect(page.getByRole('dialog')).toContainText('cannot be undone')
 expect(await sent(page,'habit.delete')).toHaveLength(0)
 await page.getByRole('dialog').getByRole('button',{name:'Delete',exact:true}).click()
 await expect.poll(()=>sent(page,'habit.delete')).toEqual([{id:'h4'}])
 await nav(page,'Edit Drink water')
 await page.getByLabel('Times a day').fill('6')
 await page.getByRole('dialog').getByRole('button',{name:'Sunday',exact:true}).click()
 await nav(page,'Save changes')
 await expect.poll(()=>sent(page,'habit.save')).toEqual([{id:'h1',name:'Drink water',icon:'water',accent:'blue',days:[1,2,3,4,5,6],target:6,nudge:'18:00'}])
 expect(errors).toEqual([])
})

test('a first habit from the empty page, and the page moves on at midnight',async({page})=>{
 const errors=await start(page)
 await page.evaluate(()=>{const w=window as any;w.testWorkspace.habits=[];w.send('state',{...w.testWorkspace})})
 await expect(page.locator('.habitStrip')).toHaveCount(0)
 await nav(page,'Habits');await nav(page,'Add a habit')
 await page.getByPlaceholder('For example, Drink water').fill('Stretch')
 for(const day of ['Monday','Tuesday','Wednesday','Thursday','Friday','Saturday','Sunday'])await page.getByRole('dialog').getByRole('button',{name:day,exact:true}).click()
 await page.getByRole('dialog').getByRole('button',{name:'Add habit'}).click()
 await expect(page.locator('.formError')).toHaveText('Choose at least one day.')
 await page.getByRole('dialog').getByRole('button',{name:'Wednesday',exact:true}).click()
 await page.getByRole('switch',{name:'Nudge me'}).click()
 await page.getByLabel('Nudge at').fill('1:00 PM')
 await expect(page.getByText('has passed today')).toBeVisible()
 mkdirSync('../artifacts/previews/pages',{recursive:true})
 await page.screenshot({path:'../artifacts/previews/pages/habit-dialog.png',animations:'disabled'})
 await page.getByRole('dialog').getByRole('button',{name:'Add habit'}).click()
 await expect.poll(async()=>(await sent(page,'habit.save'))[0]).toMatchObject({name:'Stretch',days:[3],target:1,nudge:'13:00'})
 await page.evaluate(()=>{const w=window as any;w.testWorkspace.habits=[{id:'x',name:'Stretch',icon:'flame',accent:'pink',plans:[{from:'2026-09-01',days:[0,1,2,3,4,5,6],target:1}],log:{'2026-09-09':1},nudge:null,archived:false}];w.send('state',{...w.testWorkspace})})
 await expect(page.getByText('All done for today')).toBeVisible()
 await page.clock.setFixedTime(new Date(2026,8,10,0,0,1))
 await expect(page.getByText('0 of 1 done today')).toBeVisible()
 expect(errors).toEqual([])
})

test('the overview row ticks habits, can be hidden and never makes the page scroll',async({page})=>{
 const errors=await start(page)
 const row=page.getByRole('region',{name:'Habits'})
 await expect(row).toContainText('1 of 3')
 await row.getByRole('button',{name:'One more for Drink water, 3 of 8'}).click()
 await row.getByRole('checkbox',{name:'Read a few pages'}).click()
 await expect.poll(()=>sent(page,'habit.tick')).toEqual([{id:'h1',date:'2026-09-09',by:1},{id:'h2',date:'2026-09-09',done:false}])
 await page.evaluate(()=>{const w=window as any;w.testWorkspace.habits=Array.from({length:9},(_,i)=>({...w.testWorkspace.habits[i%3],id:'n'+i,name:'A habit with quite a long name '+i}));w.send('state',{...w.testWorkspace})})
 await expect(row.getByRole('button',{name:'4 more'})).toBeVisible()
 for(const [width,height] of [[1340,875],[1180,752],[1100,750],[850,575]]){
   await page.setViewportSize({width,height})
   const l=await page.locator('main').evaluate(el=>({h:el.scrollWidth-el.clientWidth,v:el.scrollHeight-el.clientHeight}))
   expect(l.h,width+' sideways').toBe(0)
   if(height>=750)expect(l.v,width+'x'+height).toBe(0)
 }
 await nav(page,'Customize');await page.getByRole('switch',{name:'Habits'}).click();await nav(page,'Apply layout')
 await expect(row).toHaveCount(0)
 expect(errors).toEqual([])
})

test('one long habit name leaves room for the others on the overview',async({page})=>{
 await start(page)
 await page.evaluate(()=>{const w=window as any,base=w.testWorkspace.habits[0];w.testWorkspace.habits=['L'.repeat(60),'Walk','Read','Tea','Yoga'].map((name,i)=>({...base,id:'n'+i,name}));w.send('state',{...w.testWorkspace})})
 for(const [width,height] of [[1340,875],[1180,752],[1000,700]]){
   await page.setViewportSize({width,height})
   const cut=await page.locator('.habitChips button:not(:first-child) .ellipsis').evaluateAll(all=>all.filter(e=>{const r=document.createRange();r.selectNodeContents(e);return r.getBoundingClientRect().width>e.getBoundingClientRect().width+.02}).map(e=>e.textContent))
   expect(cut,width+' wide').toEqual([])
 }
})

test('new PC readings do not draw every habit again',async({page})=>{
 await start(page)
 await page.evaluate(()=>{const w=window as any,all=w.testWorkspace.habits;w.testWorkspace.habits=Array.from({length:12},(_,i)=>({...all[i%2],id:'n'+i}));w.send('state',{...w.testWorkspace})})
 await nav(page,'Habits')
 // Every square of a heatmap makes a date text while it is drawn.
 const drawn=await page.evaluate(async()=>{const w=window as any,real=Date.prototype.toLocaleDateString;let n=0
   Date.prototype.toLocaleDateString=function(...a:any){n++;return (real as any).apply(this,a)}
   for(let i=0;i<5;i++){w.send('sample',{cpu:i,gpu:1,ram:3e10,available:1e10,uplink:0,down:1,up:1,uptime:1,scheme:'one',battery:null,plugged:true,adapters:[],at:new Date().toISOString()});await new Promise(r=>setTimeout(r,20))}
   Date.prototype.toLocaleDateString=real;return n})
 expect(drawn).toBeLessThan(50)
})
