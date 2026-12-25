import {test,expect,type Page} from '@playwright/test'
import {mkdirSync} from 'node:fs'
import {nav,sent,start} from './fixture'

const idle={phase:'idle',title:'',voice:false,sound:false,mic:false,low:false,locked:false,before:0,since:null,trim:null}
/** Sends the page what the Windows side would. */
const tell=(page:Page,type:string,data:unknown)=>page.evaluate(({type,data})=>(window as any).send(type,data),{type,data})
const sideways=(page:Page)=>page.evaluate(()=>Math.max(0,...[document.documentElement,...document.querySelectorAll('.content,.main,main')].map(e=>e.scrollWidth-e.clientWidth)))

test('a screen, a window or an area is recorded with the chosen options',async({page})=>{
 const errors=await start(page)
 await nav(page,'Recorder')
 await expect(page.getByLabel('Screen to record')).toHaveValue('s1')
 await expect(page.getByRole('switch',{name:'Microphone'})).not.toBeChecked()
 await page.getByLabel('Screen to record').selectOption('s2')
 await nav(page,'Start recording')
 await nav(page,'Window')
 await expect(page.getByRole('button',{name:'Start recording'})).toBeDisabled()
 await page.getByLabel('Window to record').selectOption('12')
 await nav(page,'Start recording')
 await nav(page,'Area')
 await expect(page.getByText('You choose the area with the mouse')).toBeVisible()
 await nav(page,'Start recording')
 await nav(page,'Record a voice memo')
 await expect.poll(()=>sent(page,'recorder.start')).toEqual([{what:'screen',id:'s2'},{what:'window',id:'12'},{what:'area',id:''},{what:'voice'}])
 await page.getByRole('switch',{name:'Microphone'}).click()
 await nav(page,'60');await nav(page,'Best')
 // Only the change itself, so a quick second click cannot switch the microphone back on.
 await expect.poll(()=>sent(page,'recorder.choices')).toEqual([{mic:true},{fps:60},{quality:'high'}])
 expect(errors).toEqual([])
})

test('a running recording can be paused, continued and stopped',async({page})=>{
 const errors=await start(page)
 await nav(page,'Recorder')
 await expect(page.getByRole('button',{name:'Start recording'})).toBeVisible()
 await tell(page,'recorder',{...idle,phase:'starting',title:'Screen 1',sound:true})
 await nav(page,'Cancel')
 await tell(page,'recorder',{...idle,phase:'recording',title:'Screen 1',sound:true,mic:true,before:3723000,since:await page.evaluate(()=>Date.now())})
 await expect(page.getByRole('timer')).toHaveText(/^1:02:0\d$/)
 await expect(page.getByRole('button',{name:'Start recording'})).toHaveCount(0)
 await tell(page,'recorderLevel',50)
 await expect(page.locator('.tapeLevel i')).toHaveAttribute('style',/scaleX\(0\.5\)/)
 await nav(page,'Pause')
 await tell(page,'recorder',{...idle,phase:'paused',title:'Screen 1',before:65000,locked:true,low:true})
 await expect(page.getByRole('timer')).toHaveText('1:05')
 await expect(page.getByText('The lock screen cannot be recorded.')).toBeVisible()
 await expect(page.getByText('The disk is getting full.')).toBeVisible()
 await nav(page,'Continue')
 await tell(page,'recorder',{...idle,phase:'recording',voice:true,title:'Voice memo',mic:true,since:await page.evaluate(()=>Date.now())})
 await page.getByLabel('Name',{exact:true}).fill('  Lines for the play ')
 await nav(page,'Stop and save')
 expect([await sent(page,'recorder.cancel'),await sent(page,'recorder.pause'),await sent(page,'recorder.resume'),await sent(page,'recorder.stop')].map(c=>c.length)).toEqual([1,1,1,1])
 expect(await sent(page,'recorder.stop')).toEqual([{title:'Lines for the play'}])
 // Known to Windows while typing, for a stop in the small window or with the shortcut.
 expect(await sent(page,'recorder.name')).toEqual([{title:'Lines for the play'}])
 await tell(page,'recorder',idle)
 await tell(page,'recorderDone',{name:'Ideas for spring.m4a',trimmed:false})
 await expect(page.getByText('Recording saved',{exact:true}).first()).toBeVisible()
 await expect(page.locator('.tapeMemoRow.fresh')).toContainText('Ideas for spring')
 expect(errors).toEqual([])
})

test('recordings are listed, renamed, trimmed and removed only after asking',async({page})=>{
 const errors=await start(page)
 await nav(page,'Recorder')
 const videos=page.getByRole('region',{name:'Videos'}),memos=page.getByRole('region',{name:'Voice memos'})
 await expect(videos.getByRole('listitem')).toHaveCount(4)
 await expect(videos).toContainText('1:34');await expect(videos).toContainText('1:04:05')
 await expect(videos.getByText('Online only')).toBeVisible();await expect(videos.getByText('Cannot be played')).toBeVisible()
 await expect(memos.getByRole('listitem')).toHaveCount(2)
 await nav(page,'Copy file Ideas for spring')
 await nav(page,'Move to Recycle Bin Ideas for spring')
 expect(await sent(page,'recorder.recycle')).toEqual([])
 await page.getByRole('dialog').getByRole('button',{name:'Move to Recycle Bin'}).click()
 await expect(memos.getByRole('listitem')).toHaveCount(1)
 expect([await sent(page,'recorder.copy'),await sent(page,'recorder.recycle')]).toEqual([[{name:'Ideas for spring.m4a'}],[{name:'Ideas for spring.m4a'}]])
 const film='Garden tour with a rather long name that goes on'
 await nav(page,'Play '+film)
 const box=page.getByRole('dialog')
 await nav(page,'Trim')
 await expect(box.getByRole('button',{name:'Save as new file'})).toBeDisabled()
 await box.getByLabel('Start').fill('10');await box.getByLabel('End').fill('5')
 await expect(box.getByText('Keeps 1 sec')).toBeVisible()
 await box.getByLabel('End').fill('70')
 await expect(box.getByText('Keeps 1 min 0 sec and saves it as a new file.')).toBeVisible()
 await box.getByRole('button',{name:'Save as new file'}).click()
 await expect(box).toHaveCount(0)
 expect(await sent(page,'recorder.trim')).toEqual([{name:film+'.mp4',from:10,to:70}])
 await tell(page,'recorder',{...idle,trim:{name:film+'.mp4',percent:40}})
 await expect(page.getByLabel('Progress')).toHaveAttribute('value','40')
 await nav(page,'Cancel')
 expect(await sent(page,'recorder.trim.cancel')).toHaveLength(1)
 await nav(page,'Rename or trim '+film)
 await box.getByRole('textbox',{name:'Name',exact:true}).fill('Garden');await box.getByRole('textbox',{name:'Name',exact:true}).press('Enter')
 await expect.poll(()=>sent(page,'recorder.rename')).toEqual([{name:film+'.mp4',title:'Garden'}])
 expect(errors.filter(e=>!/ERR_|Failed to load/.test(e))).toEqual([])
})

test('empty, failed and unsupported states explain themselves',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={'recorder.list':{items:[],total:0,leftovers:0},'recorder.sources':{supported:false,screens:[],windows:[]}}})
 await start(page)
 await nav(page,'Recorder')
 await expect(page.getByText('No recordings yet')).toBeVisible()
 await expect(page.getByText('Not possible on this PC')).toBeVisible()
 await expect(page.getByRole('button',{name:'Record a voice memo'})).toBeEnabled()
})

test('the tray panel shows a running recording and stops it',async({page})=>{
 await start(page,'#panel')
 await expect(page.getByRole('region',{name:'Recording'})).toHaveCount(0)
 await tell(page,'recorder',{...idle,phase:'recording',title:'Screen 1',before:61000,since:await page.evaluate(()=>Date.now())})
 await expect(page.getByRole('region',{name:'Recording'})).toContainText('Recording 1:0')
 await expect(page.getByLabel('The microphone is recorded')).toHaveCount(0)
 await tell(page,'recorder',{...idle,phase:'recording',title:'Screen 1',mic:true,before:61000,since:await page.evaluate(()=>Date.now())})
 await expect(page.getByLabel('The microphone is recorded')).toBeVisible()
 await nav(page,'Pause recording');await nav(page,'Stop recording')
 expect(await sent(page,'recorder.stop')).toHaveLength(1)
 if(process.env.SHOTS){mkdirSync('../artifacts/previews/pages',{recursive:true});await page.screenshot({path:'../artifacts/previews/pages/recorder-tray.png'})}
})

test('nothing scrolls sideways at any window size, in each state',async({page})=>{
 await start(page)
 await nav(page,'Recorder')
 await expect(page.locator('.tapeMemoRow').first()).toBeVisible()
 for(const [width,height] of [[850,575],[1100,690],[1360,890]]){
  await page.setViewportSize({width,height})
  for(const state of ['new','now','player']){
   await tell(page,'recorder',state==='now'?{...idle,phase:'recording',title:'Text editor with a long name',voice:true,sound:true,mic:true,low:true,since:await page.evaluate(()=>Date.now())}:idle)
   if(state==='player'){await nav(page,'Rename or trim Voice memo 2026-09-09 11-05-12');await nav(page,'Trim')}
   expect(await sideways(page),width+' '+state).toBe(0)
   if(process.env.SHOTS){mkdirSync('../artifacts/previews/pages',{recursive:true});await page.waitForTimeout(250);await page.screenshot({path:`../artifacts/previews/pages/recorder-${state}-${width}.png`})}
   if(state==='player')await page.keyboard.press('Escape')
  }
 }
 if(process.env.SHOTS){await page.locator('.tapeMemos').scrollIntoViewIfNeeded();await page.screenshot({path:'../artifacts/previews/pages/recorder-list.png'})}
})
