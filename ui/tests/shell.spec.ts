import {test,expect,type Page} from '@playwright/test'
import {mkdirSync,readdirSync,readFileSync} from 'node:fs'
import {calculate,convert,parseReminder} from '../src/smart'
import {readTime} from '../src/format'

import {nav,sent,start} from './fixture'

test('overview at four supported window sizes and a clean public preview', async({page})=>{
 const errors=await start(page)
 await page.evaluate(()=>document.fonts.ready)
 for(const [width,height] of [[1340,875],[1180,752],[900,645],[850,575]]){
   await page.setViewportSize({width,height})
   await expect(page.locator('.overviewGrid')).toBeVisible()
   const layout=await page.locator('main').evaluate(el=>({h:el.scrollWidth-el.clientWidth,v:el.scrollHeight-el.clientHeight}))
   expect(layout.h).toBe(0)
   if(height>=750)expect(layout.v).toBe(0)
   if(width===1340){
     mkdirSync('../artifacts/previews',{recursive:true})
     await page.screenshot({path:'../artifacts/previews/overview.png',animations:'disabled'})
   }
 }
 expect(errors).toEqual([])
})

test('navigate every page, change appearance, compact nav, customize',async({page})=>{
 const errors=await start(page)
 for (const [name,key] of Object.entries({'Sound':'sound','Displays':'displays','PC care':'care','Automation':'automation','Clipboard':'clipboard','Tools':'tools','Devices':'devices','Performance':'performance','Network & storage':'network','Game hub':'gaming','Reminders':'reminders','Focus timer':'focus','Notes':'notes','Notifications':'alerts','Settings':'settings'})){
   await nav(page,name)
   await expect(page.locator('.'+key+'Page')).toBeVisible()
   for (const [width,height] of [[850,575],[1100,690],[1360,890]]){
     await page.setViewportSize({width,height})
     expect(await page.locator('main').evaluate(el=>el.scrollWidth-el.clientWidth)).toBe(0)
   }
 }
 await nav(page,'Light')
 await expect(page.locator('html')).toHaveAttribute('data-theme','light')
 await nav(page,'Mint')
 await expect(page.locator('html')).toHaveAttribute('data-accent','aqua')
 await nav(page,'Collapse sidebar')
 await expect(page.locator('.shell')).toHaveClass(/collapsed/)
 await nav(page,'Overview')
 await nav(page,'Customize')
 await page.getByRole('switch',{name:'Sound'}).click()
 await page.getByLabel('Position 1').selectOption('mic')
 await nav(page,'Apply layout')
 await expect(page.getByRole('button',{name:'Mute mic',exact:true})).toBeVisible()
 await expect(page.locator('.soundPanel')).toHaveCount(0)
 expect(errors).toEqual([])
})

test('every sidebar item can be reached at any supported size',async({page})=>{
 await start(page)
 for(const [width,height] of [[850,575],[1100,690],[1340,875]]){
   await page.setViewportSize({width,height})
   for(const key of ['alerts','home']){
     await page.locator('.navLink[data-page='+key+']').focus()
     await page.keyboard.press('Enter')
     await expect(page.locator('.'+key+'Page')).toBeVisible()
     const seen=await page.locator('.navLink[aria-current]').evaluate(el=>{const r=el.getBoundingClientRect(),n=el.closest('nav')!.getBoundingClientRect();return r.top>=n.top-1&&r.bottom<=n.bottom+1})
     expect(seen,key+' '+width+'x'+height).toBe(true)
   }
 }
 // A fade at the edge tells that the list goes on.
 await page.setViewportSize({width:850,height:575})
 await expect(page.locator('nav')).toHaveAttribute('data-below','true')
})

test('sidebar groups fold, stay folded and never hide the open page',async({page})=>{
 await start(page)
 const heading=page.getByRole('button',{name:'System',exact:true})
 await nav(page,'Sound')
 await heading.click()
 await expect(heading).toHaveAttribute('aria-expanded','false')
 await expect(page.locator('.navLink[data-page=sound]')).toBeVisible()
 await expect(page.locator('.navLink[data-page=devices]')).toHaveCount(0)
 await page.reload()
 await expect(heading).toHaveAttribute('aria-expanded','false')
 await nav(page,'Collapse sidebar')
 await expect(page.locator('.navLink[data-page=devices]')).toBeVisible()
 await nav(page,'Expand sidebar')
 await heading.click()
 await expect(page.locator('.navLink[data-page=devices]')).toBeVisible()
})

test('a small window without group headings shows every page, also of folded groups',async({page})=>{
 await start(page)
 await page.getByRole('button',{name:'System',exact:true}).click()
 await expect(page.locator('.navLink[data-page=devices]')).toHaveCount(0)
 await page.setViewportSize({width:850,height:575})
 await expect(page.locator('.navLink[data-page=devices]')).toBeVisible()
 await expect(page.locator('.navHeading').first()).toBeHidden()
 expect(await page.locator('nav').evaluate(el=>el.scrollWidth-el.clientWidth)).toBe(0)
 await page.setViewportSize({width:1340,height:875})
 await expect(page.locator('.navLink[data-page=devices]')).toHaveCount(0)
})

test('an error in a long dialog is shown even when Save was pressed at the top',async({page})=>{
 await start(page)
 await page.setViewportSize({width:850,height:575})
 await nav(page,'Automation');await nav(page,'Create a rule')
 await page.getByPlaceholder('For example, Game time').fill('Evening')
 await page.getByLabel('When',{exact:true}).selectOption('time')
 await page.evaluate(()=>{(window as any).fail={'rule.save':'Choose at least one day.'}})
 for(let i=0;i<2;i++){ // the same message again counts too
   await page.locator('dialog').evaluate(d=>d.scrollTo(0,0))
   await nav(page,'Save rule')
   await expect(page.locator('.formError')).toBeVisible()
   await expect.poll(()=>page.locator('.formError').evaluate(e=>{const r=e.getBoundingClientRect(),f=document.querySelector('dialog .formFoot')!.getBoundingClientRect();return r.top>0&&r.bottom<=f.top})).toBe(true)
 }
})

test('save stays in view in a long dialog',async({page})=>{
 await start(page)
 await page.setViewportSize({width:850,height:575})
 await nav(page,'Automation');await nav(page,'Create a rule')
 await expect(page.getByRole('button',{name:'Save rule'})).toBeInViewport({ratio:1})
 await page.screenshot({path:'../artifacts/previews/rule-small.png',animations:'disabled'})
})

test('unsaved text survives accidental closing and host navigation',async({page})=>{
 const errors=await start(page)
 await nav(page,'Notes')
 await nav(page,'Create a note')
 await page.keyboard.press('Escape')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 await expect(page.getByRole('button',{name:'Create a note'})).toBeFocused()
 await nav(page,'Create a note')
 await page.getByLabel('Note text').fill('Keep me')
 // Selecting text and letting go outside the dialog is not a request to close it.
 const box=(await page.getByLabel('Note text').boundingBox())!
 await page.mouse.move(box.x+40,box.y+20);await page.mouse.down();await page.mouse.move(5,300);await page.mouse.up()
 await expect(page.getByText('Discard your changes?')).toHaveCount(0)
 await page.evaluate(()=>(window as any).send('navigate','clipboard'))
 await expect(page.getByText('Discard your changes?')).toBeVisible()
 await nav(page,'Keep editing')
 await expect(page.getByLabel('Note text')).toHaveValue('Keep me')
 await page.keyboard.press('Escape')
 await nav(page,'Discard')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 expect(await sent(page,'note.save')).toHaveLength(0)
 expect(errors).toEqual([])
})

test('failed requests explain themselves and can be retried',async({page})=>{
 const errors=await start(page)
 await page.evaluate(()=>{(window as any).fail={'apps.list':'Start menu is busy','care.health':'No answer','note.save':'Disk is full'}})
 await nav(page,'Tools')
 await expect(page.getByText('Start menu is busy')).toBeVisible()
 await page.evaluate(()=>{delete (window as any).fail['apps.list']})
 await nav(page,'Try again')
 await expect(page.locator('.appGrid button')).toHaveCount(2)
 await nav(page,'PC care')
 await expect(page.getByText('No answer')).toBeVisible()
 await page.keyboard.press('Control+n')
 await page.getByLabel('Note text').fill('Text')
 await nav(page,'Save note')
 await expect(page.locator('.formError')).toHaveText('Disk is full')
 await expect(page.getByLabel('Note text')).toHaveValue('Text')
 // Messages stay clickable above an open dialog.
 await page.evaluate(()=>(window as any).send('error','Windows said no'))
 await page.locator('dialog').getByRole('button',{name:'Dismiss message'}).click()
 await expect(page.locator('.toast')).toBeHidden()
 expect(errors).toEqual([])
})

test('search ignores word order and hyphens and finds profiles',async({page})=>{
 await start(page)
 await page.keyboard.press('Control+k')
 const input=page.getByLabel('Search commands')
 for(const [query,result] of [['wifi','Network & storage'],['dark theme','Settings'],['work deep','Deep work profile'],['task man','Task Manager'],['to-do','Tasks'],['friday movie','New reminder: Movie']]){
   await input.fill(query)
   await expect(page.getByRole('dialog').getByRole('option').first()).toContainText(result)
 }
})

test('sums and typed reminders are understood, other text is left alone',()=>{
 const sums:[string,number|null][]=[['12*4',48],['(3+4)/2',3.5],['15% of 80',12],['2^10',1024],['-3 + 5',2],['1,250 x 2',2500],['0.1+0.2',0.3],['10 % 3',1],['50%',0.5],
   ['7',null],['wifi',null],['5/0',null],['(2+3',null],['2+',null],['alert(1)',null],['x',null],
   ['100+10%',110],['200 - 15%',170],['1234567*7654321',9449772114007],['9999999*9999999999',null],['100 / 10% of 50',20],['2026-12-24',null],['555-1234',null],['24/12/2026',null],['50%*4',2],['-2^2',-4]]
 for(const [text,value] of sums)expect(calculate(text),text).toBe(value)
 const now=new Date(2026,8,9,14,21,30) // a Wednesday
 const at=(day:number,hour:number,minute=0)=>new Date(2026,8,day,hour,minute)
 const times:[string,string,Date][]=[
   ['Call Sam tomorrow at 5pm','Call Sam',at(10,17)],['remind me to stretch in 10 min','Stretch',at(9,14,31)],['gym friday 18:30','Gym',at(11,18,30)],
   ['water plants at 9am','Water plants',at(10,9)],['pay rent in 2 days at 12 pm','Pay rent',at(11,12)],['nap in an hour','Nap',at(9,15,21)],
   ['call Sam at 5','Call Sam',at(9,17)],['call Sam tomorrow at 3','Call Sam',at(10,15)],['call Sam tomorrow at 5 p.m.','Call Sam',at(10,17)],
   ['dinner tonight at 8','Dinner',at(9,20)],['meeting today at 5','Meeting',at(9,17)],['run tomorrow morning at 7','Run',at(10,7)],['bus tomorrow at 06:15','Bus',at(10,6,15)],
   ['call mom the day after tomorrow at noon','Call mom',at(11,12)],['call Sam in 2 hours 30 minutes','Call Sam',at(9,16,51)],['call Sam in an hour and a half','Call Sam',at(9,15,51)],
   ['tea in half an hour','Tea',at(9,14,51)],['dinner tomorrow evening at 8','Dinner',at(10,20)],
   ['wake up at 6 in the morning','Wake up',at(10,6)],['meeting Friday, 3pm','Meeting',at(11,15)],['dentist Monday, at 9am','Dentist',at(14,9)],['Buy milk, eggs tomorrow at 5pm.','Buy milk, eggs',at(10,17)],['take pills at 9 at night','Take pills',at(9,21)]]
 for(const [text,title,due] of times)expect(parseReminder(text,now),text).toEqual({title,due,exact:true})
 for(const [text,title,due] of [['movie tonight','Movie',at(9,20)],['wednesday review','Review',at(16,9)],['dinner tomorrow evening','Dinner',at(10,19)]] as [string,string,Date][])expect(parseReminder(text,now),text).toEqual({title,due,exact:false})
 for(const text of ['tomorrow','display settings','buy 5 apples','lunch today at 9am','call at 25:00','photos in 3 folders','dentist on 12 March at 3pm','gym every monday at 6pm','trip 12/10 at 5pm','call at 5 and at 6','party tomorrow at midnight','take pills tonight at 1','bus tomorrow night at 1','call Sam Mon at 5pm','call Sam tmrw at 5pm','call Sam in two days at 5pm','call Sam on the 28th at 5pm','pay rent on 1st at 9am','morning run at 7'])expect(parseReminder(text,now),text).toBeNull()
})

test('search creates a typed reminder and copies a result',async({page})=>{
 const errors=await start(page)
 await page.keyboard.press('Control+k')
 await page.getByLabel('Search commands').fill('12 * 4')
 await expect(page.getByRole('dialog').getByRole('option').first()).toContainText('= 48')
 await page.keyboard.press('Enter')
 expect(await sent(page,'copy')).toEqual([{text:'48'}])
 await page.keyboard.press('Control+k')
 await page.getByLabel('Search commands').fill('Call Sam tomorrow at 5pm')
 await page.keyboard.press('Enter')
 await expect.poll(()=>sent(page,'reminder.save')).toEqual([{title:'Call Sam',due:await page.evaluate(()=>new Date(2026,8,10,17).toISOString()),repeat:'none'}])
 expect(errors).toEqual([])
})

test('profile brightness is saved and a backup asks before replacing data',async({page})=>{
 const errors=await start(page)
 await nav(page,'Game hub')
 await nav(page,'New profile')
 await page.getByPlaceholder('For example, Game night').fill('Movie')
 await page.getByRole('switch',{name:'Set display brightness'}).click()
 await nav(page,'Save profile')
 expect((await sent(page,'preset.save'))[0]).toMatchObject({name:'Movie',brightness:60})
 await nav(page,'Settings')
 await nav(page,'Restore')
 await expect(page.getByRole('dialog')).toContainText('is replaced by the file')
 expect(await sent(page,'backup.load')).toHaveLength(0)
 await nav(page,'Choose a file')
 await expect.poll(async()=>(await sent(page,'backup.load')).length).toBe(1)
 expect(errors).toEqual([])
})

test('messages and deleting never throw away edits',async({page})=>{
 const errors=await start(page)
 await page.evaluate(()=>(window as any).send('error','Something failed'))
 await page.keyboard.press('Control+n')
 await page.locator('dialog').getByRole('button',{name:'Dismiss message'}).click()
 await page.getByLabel('Note text').fill('Keep me')
 await page.evaluate(()=>(window as any).send('banner',{title:'Reminder due',body:'Now'}))
 await page.locator('dialog .toast button').first().click()
 await expect(page.getByText('Discard your changes?')).toBeVisible()
 await page.keyboard.press('Enter')
 await expect(page.getByLabel('Note text')).toBeFocused()
 await page.keyboard.press('Escape');await nav(page,'Discard')
 await nav(page,'Game hub');await nav(page,'Edit Gaming')
 await page.getByPlaceholder('For example, Game night').fill('Renamed')
 await nav(page,'Delete profile');await nav(page,'Keep it')
 await expect(page.getByPlaceholder('For example, Game night')).toHaveValue('Renamed')
 expect(await sent(page,'preset.delete')).toHaveLength(0)
 await nav(page,'Delete profile');await page.getByRole('dialog').getByRole('button',{name:'Delete',exact:true}).click()
 await expect.poll(()=>sent(page,'preset.delete')).toEqual([{id:'play'}])
 await expect(page.getByRole('dialog')).toHaveCount(0)
 expect(errors).toEqual([])
})

test('keyboard search opens matching devices, pinning and category filters work',async({page})=>{
 const errors=await start(page)
 await page.keyboard.press('Control+k')
 await page.getByLabel('Search commands').fill('Display 7')
 await page.keyboard.press('Enter')
 await expect(page.getByRole('dialog')).toContainText('Code 39')
 await nav(page,'Pin device')
 await page.keyboard.press('Escape')
 await nav(page,'Devices')
 await nav(page,'Overview')
 await expect(page.locator('.homePage')).toContainText('Display 7')
 await nav(page,'Devices')
 await nav(page,'Pinned 1')
 await expect(page.locator('.deviceRow')).toHaveCount(1)
 await page.getByLabel('Device category').selectOption('All')
 await page.getByLabel('Find devices and drivers').fill('USB audio')
 await expect(page.locator('.deviceRow')).toHaveCount(30)
 expect(errors).toEqual([])
})

test('checklists in notes and images in clipboard history',async({page})=>{
 const errors=await start(page)
 await nav(page,'Notes');await nav(page,'Create a note')
 const text=page.getByLabel('Note text')
 await text.fill('milk')
 await nav(page,'Checklist')
 await expect(text).toHaveValue('- [ ] milk');await expect(text).toBeFocused()
 await page.keyboard.press('Enter');await page.keyboard.type('tea')
 await expect(text).toHaveValue('- [ ] milk\n- [ ] tea')
 await page.keyboard.press('Enter');await page.keyboard.press('Enter')
 await expect(text).toHaveValue('- [ ] milk\n- [ ] tea\n')
 await page.keyboard.press('Control+z')
 await expect(text).not.toHaveValue('- [ ] milk\n- [ ] tea\n')
 await page.keyboard.press('Control+y')
 await expect(text).toHaveValue('- [ ] milk\n- [ ] tea\n')
 await nav(page,'Save note')
 await page.getByRole('checkbox',{name:'tea'}).click()
 await expect.poll(()=>sent(page,'note.check')).toEqual([{id:'note',line:1,text:'- [ ] tea'}])
 await expect(page.getByText('0 of 2 done')).toBeVisible()
 await page.screenshot({path:'../artifacts/previews/notes.png',animations:'disabled'})
 await page.evaluate(()=>(window as any).send('clips',[{id:'p1',text:'',length:0,at:new Date().toISOString(),pinned:false,app:'Snip',image:{width:800,height:600,preview:'data:image/svg+xml,%3Csvg xmlns=%22http://www.w3.org/2000/svg%22 width=%22160%22 height=%22120%22%3E%3Crect width=%22160%22 height=%22120%22 fill=%22teal%22/%3E%3C/svg%3E'}}]))
 await nav(page,'Clipboard')
 await expect(page.getByAltText('Copied image, 800 by 600')).toBeVisible()
 await page.getByRole('switch',{name:'Keep images too'}).click()
 await expect.poll(async()=>(await sent(page,'settings')).at(-1)?.clipboardImages).toBe(true)
 await nav(page,'Copy image')
 await expect.poll(()=>sent(page,'clip.copy')).toEqual([{id:'p1'}])
 await page.screenshot({path:'../artifacts/previews/clipboard.png',animations:'disabled'})
 expect(errors).toEqual([])
})

test('notes to reminders and repeat interval payload',async({page})=>{
 const errors=await start(page)
 await page.keyboard.press('Control+n')
 await page.getByLabel('Note title').fill('Call the team')
 await page.getByLabel('Note text').fill('Check in')
 await page.getByRole('switch',{name:'Pin to top'}).click()
 await nav(page,'Save note')
 await nav(page,'Notes')
 await expect(page.locator('.noteCard')).toHaveClass(/pinned/)
 await nav(page,'Turn into a reminder')
 await expect(page.getByPlaceholder('What should I remind you about?')).toHaveValue('Call the team')
 await nav(page,'In 1 hour')
 await page.getByLabel('Repeat').selectOption('weekly')
 await nav(page,'Set reminder')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 const data=await sent(page,'reminder.save')
 expect(data[0]).toMatchObject({title:'Call the team',repeat:'weekly'})
 expect(Date.parse(data[0].due)-await page.evaluate(()=>Date.now())).toBe(60*60*1000)
 expect(errors).toEqual([])
})

test('timer pause, navigation, resume and explicit stop',async({page})=>{
 const errors=await start(page)
 await nav(page,'Start focus')
 await nav(page,'Pause')
 await nav(page,'Focus timer')
 await nav(page,'Resume')
 await nav(page,'End timer')
 await page.getByRole('dialog').getByRole('button',{name:'End timer'}).click()
 await expect(page.getByRole('button',{name:'Start focus'})).toBeVisible()
 await nav(page,'Break')
 await nav(page,'Start break')
 expect((await sent(page,'timer')).map((d:any)=>d.action)).toEqual(['start','pause','resume','stop','start'])
 expect(errors).toEqual([])
})

test('mixer controls send correct IDs and no Windows mutations run on load',async({page})=>{
 const errors=await start(page)
 expect(await sent(page,'audio.set')).toHaveLength(0)
 await nav(page,'Mute microphone')
 await page.locator('select[aria-label="Default output"]').selectOption('speakers')
 await nav(page,'Sound')
 await nav(page,'Mute Music')
 await page.getByRole('slider',{name:'Music volume'}).press('ArrowRight')
 expect(await sent(page,'audio.set')).toEqual(expect.arrayContaining([
   {target:'device',id:'mic',muted:true},{target:'session',id:'m',muted:true},{target:'session',id:'m',volume:73}
 ]))
 expect(await sent(page,'audio.default')).toEqual([{id:'speakers'}])
 expect(errors).toEqual([])
})

test('profile editor, notification consent and quick access',async({page})=>{
 const errors=await start(page)
 await nav(page,'Game hub')
 await nav(page,'Steam')
 await page.getByLabel('Demo game').check()
 await nav(page,'Add selected (1)')
 expect((await sent(page,'steam.add'))[0]).toEqual({ids:[42]})
 await nav(page,'New profile')
 await page.getByPlaceholder('For example, Game night').fill('Test')
 await page.getByRole('switch',{name:'Mute default microphone'}).click()
 await nav(page,'Save profile')
 expect((await sent(page,'preset.save'))[0]).toMatchObject({name:'Test',micMute:true,keepAwake:true})
 await nav(page,'Notifications')
 await nav(page,'Windows')
 await expect(page.getByRole('button',{name:'Request access'})).toBeVisible()
 expect(await sent(page,'inbox.request')).toHaveLength(0)
 await nav(page,'Quick add')
 await page.getByRole('dialog').getByText('New reminder').click()
 await expect(page.getByRole('dialog')).toContainText('Set reminder')
 expect(errors).toEqual([])
})

test('times follow the 24-hour setting and focus moves on after deleting',async({page})=>{
 for(const [text,value] of [['17:30','17:30'],['5:30 pm','17:30'],['5pm','17:00'],['12 am','00:00'],['0930','09:30'],['25:00',null],['5',null],['13 pm',null],['noon',null]] as [string,string|null][])expect(readTime(text),text).toBe(value)
 const errors=await start(page)
 await page.keyboard.press('Control+r')
 const field=page.getByLabel('Time',{exact:true})
 await field.fill('half past');await page.getByPlaceholder('What should').fill('Tea')
 await nav(page,'Set reminder')
 expect(await sent(page,'reminder.save')).toHaveLength(0)
 await field.fill('5:30')
 await nav(page,'Set reminder')
 expect(await sent(page,'reminder.save')).toHaveLength(0)
 await field.fill('11:45 pm');await field.press('ArrowUp')
 await expect(field).toHaveValue('11:50 PM')
 await nav(page,'Set reminder')
 await expect.poll(async()=>new Date((await sent(page,'reminder.save'))[0]?.due).getMinutes()).toBe(50)
 await nav(page,'Clipboard')
 await page.getByRole('button',{name:'Delete text'}).first().focus()
 await page.evaluate(()=>(window as any).send('clips',[{id:'c1',text:'left',length:4,at:new Date().toISOString(),pinned:false,app:null}]))
 await expect.poll(()=>page.evaluate(()=>document.activeElement?.tagName+' '+(document.activeElement?.closest('.clipRow')?'row':''))).toBe('BUTTON row')
 const many=Array.from({length:60},(_,i)=>({id:'m'+i,text:'item '+i,length:7,at:new Date().toISOString(),pinned:false,app:null}))
 await page.evaluate(v=>(window as any).send('clips',v),many)
 await page.getByRole('button',{name:'Copy text'}).last().click()
 await page.locator('main').evaluate(m=>{for(let e:Element|null=m;e;e=e.parentElement)e.scrollTop=0})
 await page.waitForTimeout(100)
 await page.evaluate(v=>(window as any).send('clips',v),many.slice(0,59))
 await page.waitForTimeout(150)
 expect(await page.locator('main').evaluate(m=>{let top=0;for(let e:Element|null=m;e;e=e.parentElement)top+=e.scrollTop;return top})).toBe(0)
 expect(errors).toEqual([])
})

test('first start explains the basics once, and screen text is copied',async({page})=>{
 const errors=await start(page)
 await page.evaluate(()=>(window as any).send('runtime',{awake:false,startup:false,maximized:false,packaged:false,version:'1',firstRun:true}))
 await expect(page.getByRole('dialog')).toContainText('Welcome to Deskori')
 await expect(page.getByRole('button',{name:'Get started'})).toBeFocused()
 await page.screenshot({path:'../artifacts/previews/welcome.png',animations:'disabled'})
 await page.evaluate(()=>(window as any).send('navigate','newReminder'))
 await expect(page.getByRole('dialog')).not.toContainText('Welcome to Deskori')
 await page.keyboard.press('Escape')
 await expect(page.getByRole('dialog')).toContainText('Welcome to Deskori')
 await page.getByRole('switch',{name:'Save clipboard history'}).click()
 await expect.poll(async()=>(await sent(page,'settings')).at(-1)?.clipboardHistory).toBe(false)
 await nav(page,'Get started')
 await page.evaluate(()=>{(window as any).send('runtime',{awake:false,startup:false,maximized:false,packaged:false,version:'1'});(window as any).send('runtime',{awake:false,startup:false,maximized:false,packaged:false,version:'1',firstRun:true})})
 await expect(page.getByRole('dialog')).toHaveCount(0)
 await nav(page,'Tools');await nav(page,'Copy text')
 await expect.poll(async()=>(await sent(page,'capture.text')).length).toBe(1)
 await expect(page.locator('.toast')).toContainText('Text copied')
 await page.screenshot({path:'../artifacts/previews/tools.png',animations:'disabled'})
 expect(errors).toEqual([])
})

test('sleep timer starts the chosen action and can be canceled',async({page})=>{
 const errors=await start(page)
 await nav(page,'Tools')
 await nav(page,'Shut down');await nav(page,'Shut down in 30 min')
 await expect.poll(()=>sent(page,'sleep.start')).toEqual([{minutes:30,action:'shutdown'}])
 await page.evaluate(()=>(window as any).send('runtime',{awake:false,startup:false,maximized:false,packaged:false,version:'1',sleepTimer:{action:'shutdown',at:new Date(Date.now()+90000).toISOString()}}))
 await expect(page.getByRole('timer')).toContainText(/shuts down in 01:\d\d/)
 await page.screenshot({path:'../artifacts/previews/sleep.png',animations:'disabled'})
 await nav(page,'Cancel timer')
 await expect.poll(async()=>(await sent(page,'sleep.cancel')).length).toBe(1)
 expect(errors).toEqual([])
})

for(const theme of ['light','dark'])test('every page fits and stays readable, '+theme,async({page})=>{
 test.setTimeout(60000)
 const errors=await start(page)
 await page.evaluate(theme=>{const w=(window as any).testWorkspace;w.settings.theme=theme;(window as any).send('state',w)},theme)
 await expect(page.locator('html')).toHaveAttribute('data-theme',theme)
 await page.evaluate(()=>document.fonts.ready)
 const problems:string[]=[]
 const names=await page.locator('.navLink').evaluateAll(all=>all.map(e=>e.getAttribute('aria-label')!))
 const few=['Overview','Tools','Game hub','Settings']
 for(const [width,height,accent] of [[1340,875,'iris'],[850,575,'iris'],[1340,875,'aqua'],[1340,875,'blue'],[1340,875,'pink'],[1340,875,'peach']] as const){
   await page.setViewportSize({width,height})
   await page.evaluate(accent=>{const w=(window as any).testWorkspace;w.settings.accent=accent;(window as any).send('state',w)},accent)
   for(const name of accent==='iris'?names:few){
     await page.locator('.navLink[aria-label="'+name+'"]').click()
     await page.mouse.move(0,0)
     await page.waitForTimeout(120)
     const found=await page.evaluate(()=>{
       const list:string[]=[]
       const main=document.querySelector('.shell')!
       if(main.scrollWidth>main.clientWidth+1)list.push('scrolls sideways by '+(main.scrollWidth-main.clientWidth))
       const parse=(c:string)=>{const n=c.match(/[\d.]+/g)?.map(Number)??[0,0,0,0];const k=c.startsWith('color(')?255:1;return [n[0]*k,n[1]*k,n[2]*k,n[3]??1]}
       const over=(a:number[],b:number[])=>[0,1,2].map(i=>a[i]*a[3]+b[i]*(1-a[3])).concat(1)
       const light=(c:number[])=>{const [r,g,b]=c.map(v=>{v/=255;return v<=.03928?v/12.92:((v+.055)/1.055)**2.4});return .2126*r+.7152*g+.0722*b}
       for(const el of main.querySelectorAll<HTMLElement>('*')){
         const style=getComputedStyle(el)
         if(!el.checkVisibility({opacityProperty:true,visibilityProperty:true}))continue
         if(el.matches('button,input,select,textarea,a[href]')&&!el.innerText?.trim()&&!el.getAttribute('aria-label')&&!el.getAttribute('aria-labelledby')&&!(el as HTMLInputElement).labels?.length)list.push('no name: '+el.outerHTML.slice(0,90))
         const text=[...el.childNodes].filter(n=>n.nodeType===3).map(n=>n.textContent!.trim()).join('')
         if(!text)continue
         if(style.overflowX==='hidden'&&style.textOverflow!=='ellipsis'&&el.scrollWidth>el.clientWidth+2)list.push('cut off: '+text.slice(0,40))
         if(el.closest(':disabled,[aria-disabled=true]'))continue
         const layers:number[][]=[];let picture=false,fade=1
         for(let e:HTMLElement|null=el;e;e=e.parentElement){const s=getComputedStyle(e);fade*=Number(s.opacity);if(s.backgroundImage.includes('gradient')||s.backgroundImage.includes('url')){if(e!==document.body&&e!==document.documentElement&&!e.classList.contains('shell'))picture=true}layers.push(parse(s.backgroundColor));if(layers.at(-1)![3]===1)break}
         if(picture||el.closest('.focusCard'))continue
         let back=document.documentElement.dataset.theme==='light'?[245,245,248,1]:[15,15,20,1]
         for(const layer of layers.reverse())back=over(layer,back)
         const ink=parse(style.color);ink[3]*=fade
         const a=light(over(ink,back)),b=light(back),ratio=(Math.max(a,b)+.05)/(Math.min(a,b)+.05)
         const size=parseFloat(style.fontSize),large=size>=24||size>=18.6&&Number(style.fontWeight)>=700
         if(ratio<(large?3:4.5))list.push('contrast '+ratio.toFixed(1)+': '+text.slice(0,40)+' ('+el.className+')')
       }
       return [...new Set(list)]
     })
     problems.push(...found.map(p=>name+' '+width+' '+accent+': '+p))
     if(process.env.SHOTS)await page.screenshot({path:'../artifacts/previews/pages/'+theme+'-'+width+(accent==='iris'?'':accent)+'-'+name.replace(/\W+/g,'')+'.png',animations:'disabled'})
   }
 }
 expect(problems).toEqual([])
 expect(errors).toEqual([])
})

test('every command the page sends is known to the Windows side',()=>{
 const read=(folder:string,ext:string)=>readdirSync(folder).filter(f=>f.endsWith(ext)).map(f=>readFileSync(folder+'/'+f,'utf8')).join('\n')
 const page=read('src','.ts')+read('src','.tsx'),bridge=read('../src/Deskori','.cs'),host=bridge+read('../src/Deskori/Core','.cs')
 const commands=[...new Set([...page.matchAll(/\b(?:rpc|act)(?:<[^(]*>)?\(\s*(?:area\?)?'([a-z.A-Z]+)'/g)].map(m=>m[1]))]
 expect(commands.length).toBeGreaterThan(50)
 const prefixes=bridge.match(/Split\('\.'\)\[0\] is ([^|]*)\|\|/)![1]
 const features=readFileSync('../src/Deskori/MainWindow.Features.cs','utf8')
 const lost=commands.filter(c=>!host.includes('"'+c+'"')||features.includes('case "'+c+'"')&&c!=='color.pick'&&!prefixes.includes('"'+c.split('.')[0]+'"'))
 expect(lost).toEqual([])
})

test('quitting with an open form asks first, then quits',async({page})=>{
 await start(page)
 await page.keyboard.press('Control+n')
 await page.getByRole('dialog').getByRole('textbox').first().fill('Long note')
 await expect.poll(()=>sent(page,'unsaved')).toEqual([{value:true}])
 const quits=async()=>(await sent(page,'window')).filter((w:any)=>w.action==='quit').length
 await page.evaluate(()=>(window as any).send('askClose',true))
 await expect(page.getByRole('alertdialog')).toContainText('Discard your changes?')
 expect(await quits()).toBe(0)
 // Keep editing calls the quit off, so discarding later only closes the form.
 await nav(page,'Keep editing')
 await page.keyboard.press('Escape')
 await nav(page,'Discard')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 await page.waitForTimeout(150)
 expect(await quits()).toBe(0)
 await page.keyboard.press('Control+n')
 await page.getByRole('dialog').getByRole('textbox').first().fill('Another note')
 await page.evaluate(()=>(window as any).send('askClose',true))
 await nav(page,'Discard')
 await expect.poll(quits).toBe(1)
})

test('a layout from an older version moves into the saved settings',async({page})=>{
 await page.addInitScript(()=>{if(!sessionStorage.getItem('once')){sessionStorage.setItem('once','1');localStorage.setItem('widgets','["sound","focus"]')}})
 await start(page)
 await expect.poll(async()=>(await sent(page,'settings')).map((s:any)=>s.widgets)).toEqual([['sound','focus']])
 await expect.poll(()=>page.evaluate(()=>localStorage.getItem('widgets'))).toBe(null)
})

test('focus moves on when a button has nothing left to do',async({page})=>{
 await start(page)
 await nav(page,'Clipboard')
 await page.getByRole('button',{name:'Clear',exact:true}).focus()
 await page.keyboard.press('Enter')
 await page.getByRole('button',{name:'Clear history',exact:true}).click()
 await page.evaluate(()=>(window as any).send('clips',[]))
 await expect(page.getByRole('button',{name:'Clear',exact:true})).toBeDisabled()
 await expect.poll(()=>page.evaluate(()=>document.activeElement!==document.body&&!!document.activeElement!.closest('main'))).toBe(true)
})

test('search converts units and rules set levels',async({page})=>{
 for(const [text,value,label] of [['10 km in miles',6.21371192237,'mi'],['72f to c',22.2222222222,'°C'],['1 mile in mm',1609344,'mm'],['24 hours in days',1,'day'],['-40 c in f',-40,'°F'],['1,500 g to kg',1.5,'kg'],['6 ft in cm',182.88,'cm'],['100 km/h to mph',62.1371192237,'mph'],['90 min in hours',1.5,'h'],['5 in in cm',12.7,'cm']] as [string,number,string][])expect(convert(text),text).toEqual({value,label})
 for(const text of ['10 km in kg','10 km','call in 10 min','-5 km in m','5 constructor in m','movie in 2 hours'])expect(convert(text),text).toBeNull()
 const errors=await start(page)
 await page.keyboard.press('Control+k');await page.keyboard.type('10 km in miles')
 await expect(page.getByRole('dialog').getByRole('option').first()).toContainText('= 6.2137 mi')
 await page.keyboard.press('Escape')
 await nav(page,'Automation');await nav(page,'Create a rule')
 await page.getByPlaceholder('For example, Game time').fill('Evening')
 await page.getByLabel('When',{exact:true}).selectOption('time')
 await page.getByLabel('Do this').selectOption('brightness')
 await page.getByLabel('Level in percent').fill('30')
 await nav(page,'Save rule')
 await expect.poll(async()=>(await sent(page,'rule.save'))[0]).toMatchObject({when:'time',value:'20:00',do:'brightness',target:'30'})
 await expect(page.getByText('set the brightness to 30%')).toBeVisible()
 expect(errors).toEqual([])
})

test('automation rules save the right trigger, action and undo choice',async({page})=>{
 const errors=await start(page)
 await nav(page,'Automation')
 await nav(page,'Create a rule')
 await page.getByPlaceholder('For example, Game time').fill('Game time')
 await page.getByPlaceholder('steam.exe').fill('game.exe')
 await page.screenshot({path:'../artifacts/previews/rule.png',animations:'disabled'})
 await nav(page,'Save rule')
 expect((await sent(page,'rule.save'))[0]).toMatchObject({name:'Game time',when:'app',value:'game.exe',do:'profile',target:'play',undo:true})
 await expect(page.getByText('When game.exe opens, apply Gaming, then undo it when the app closes')).toBeVisible()
 await page.getByRole('switch',{name:'Run Game time'}).click()
 expect(await sent(page,'rule.toggle')).toEqual([{id:'r1'}])
 await nav(page,'Edit Game time')
 await page.getByLabel('When',{exact:true}).selectOption('time')
 await page.getByLabel('Do this').selectOption('quiet')
 await nav(page,'Save rule')
 expect((await sent(page,'rule.save'))[1]).toMatchObject({when:'time',value:'20:00',do:'quiet',days:[1,2,3,4,5]})
 await expect(page.getByText('on weekdays, turn on quiet mode')).toBeVisible()
 expect(errors).toEqual([])
})

test('PC care confirms before deleting and leaves unselected items alone',async({page})=>{
 const errors=await start(page)
 await nav(page,'PC care')
 await nav(page,'Clean 1.9 GB')
 await expect(page.getByRole('dialog')).toContainText('permanently deleted')
 expect(await sent(page,'care.clean')).toHaveLength(0)
 await page.getByRole('dialog').getByRole('button',{name:'Clean up'}).click()
 await expect.poll(()=>sent(page,'care.clean')).toEqual([{keys:['temp']}])
 await page.getByRole('button',{name:'Startup',exact:true}).click()
 await expect(page.getByRole('switch',{name:'Start Driver with Windows'})).toBeDisabled()
 await page.getByRole('switch',{name:'Start Chat with Windows'}).click()
 expect(await sent(page,'care.startup.set')).toEqual([{id:'user|Run|Chat',value:false}])
 await page.getByRole('button',{name:'Large files',exact:true}).click()
 expect(await sent(page,'care.large')).toHaveLength(0)
 await nav(page,'Scan')
 await nav(page,'Move clip.mp4 to Recycle Bin')
 await page.getByRole('dialog').getByRole('button',{name:'Move to Recycle Bin'}).click()
 await expect(page.getByText('No files over 50 MB here')).toBeVisible()
 await page.getByRole('button',{name:'Apps',exact:true}).click()
 await expect(page.locator('.listRow h3').first()).toHaveText('Big game')
 expect(errors).toEqual([])
})

test('display changes ask to be kept, brightness and clipboard send the right item',async({page})=>{
 const errors=await start(page)
 await nav(page,'Displays')
 await page.getByLabel('Refresh rate').first().selectOption('60')
 expect(await sent(page,'display.mode')).toEqual([{id:'d1',mode:{width:2560,height:1440,hz:60}}])
 await expect(page.getByRole('dialog')).toContainText('Keep this display mode?')
 await page.keyboard.press('Escape')
 await expect.poll(async()=>(await sent(page,'display.revert')).length).toBe(1)
 await page.getByRole('slider',{name:'Studio display brightness'}).press('ArrowRight')
 expect(await sent(page,'display.brightness')).toEqual([{id:'d1',level:61}])
 await expect(page.getByText('does not share its brightness')).toBeVisible()
 await nav(page,'Clipboard')
 await expect(page.locator('.clipRow').first()).toContainText('#34C759')
 await page.getByLabel('Find copied items').fill('example')
 await expect(page.locator('.clipRow')).toHaveCount(1)
 await page.locator('.clipText').click()
 expect(await sent(page,'clip.copy')).toEqual([{id:'c1'}])
 await nav(page,'Tools')
 await page.getByLabel('Find an app').fill('calc')
 await page.locator('.appGrid button').click()
 expect(await sent(page,'apps.launch')).toEqual([{id:'calc'}])
 expect(errors).toEqual([])
})

test('tray panel fits, controls media and opens pages in the main window',async({page})=>{
 await page.setViewportSize({width:384,height:604})
 const errors=await start(page,'#panel')
 await expect(page.locator('aside')).toHaveCount(0)
 expect(await page.locator('.trayView').evaluate(el=>el.scrollWidth-el.clientWidth)).toBe(0)
 // The app sizes its window to this report, so the picture uses it too.
 await expect.poll(async()=>(await sent(page,'panel.size')).at(-1)?.height??0).toBeGreaterThan(604)
 // Every later report counts too, as in the app.
 await expect.poll(async()=>{
   await page.setViewportSize({width:384,height:(await sent(page,'panel.size')).at(-1).height})
   return page.locator('.trayView').evaluate(el=>el.scrollHeight-el.clientHeight)
 }).toBe(0)
 await page.screenshot({path:'../artifacts/previews/panel.png',animations:'disabled'})
 await page.evaluate(()=>{const html=document.documentElement;html.dataset.theme='light'})
 await page.screenshot({path:'../artifacts/previews/panel-light.png',animations:'disabled'})
 await expect(page.getByRole('region',{name:'Coming up'}).getByRole('timer').first()).toBeVisible()
 await page.getByRole('region',{name:'Coming up'}).getByRole('button',{name:/^Pause /}).first().click()
 expect(await sent(page,'clock.pause')).toHaveLength(1)
 await page.locator('.habitChips button').first().click()
 expect(await page.locator('.habitChips button').count()).toBeLessThanOrEqual(2)
 await nav(page,'Pause media')
 await expect(page.getByRole('button',{name:'Previous track'})).toBeDisabled()
 expect(await sent(page,'media.control')).toEqual([{action:'toggle'}])
 await nav(page,'Quiet')
 expect((await sent(page,'settings'))[0]).toMatchObject({quiet:true})
 await nav(page,'See all')
 expect(await sent(page,'panel.open')).toEqual([{page:'clipboard'}])
 expect(await sent(page,'visit')).toHaveLength(0)
 expect(errors).toEqual([])
})

test('the tray panel shows running timers before old ones and marks a late reminder',async({page})=>{
 await page.setViewportSize({width:384,height:700})
 await page.addInitScript(()=>{(window as any).replies={}})
 await start(page,'#panel')
 const names=()=>page.locator('.glance [role=timer]').evaluateAll(all=>all.map(e=>e.getAttribute('aria-label')!.split(',')[0]))
 await page.evaluate(()=>{
   const w=window as any,s=w.testWorkspace,at=(m:number)=>new Date(Date.now()+m*60000).toISOString(),timer=(name:string,more:object)=>({id:name,name,seconds:600,remaining:600,end:null,repeat:false,finished:null,...more})
   s.clocks.timers=[timer('Old',{finished:at(-3000)}),timer('Eggs',{finished:at(-2)}),timer('Paused',{remaining:90}),timer('Long',{end:at(50)}),timer('Short',{end:at(5)})]
   s.reminders=[{id:'x',title:'Late one',due:at(-60),repeat:'none',done:false,fired:true}]
   w.send('state',{...s})
 })
 await expect.poll(names).toEqual(['Short','Long','Eggs'])
 await page.evaluate(()=>{const w=window as any,s=w.testWorkspace;s.clocks.timers[4].name='A very long timer name that keeps going and going and going';w.send('state',{...s})})
 await expect(page.locator('.glanceRow').first()).toContainText('A very long')
 expect(await page.locator('.glance').evaluate(g=>[...g.querySelectorAll('.glanceRow>*')].filter(e=>e.getBoundingClientRect().right>g.getBoundingClientRect().right).length)).toBe(0)
 const color=(name:string)=>page.evaluate(n=>{const probe=document.body.appendChild(document.createElement('i'));probe.style.color='var(--'+n+')';const c=getComputedStyle(probe).color;probe.remove();return c},name)
 expect(await page.locator('.glance small').evaluate(e=>getComputedStyle(e).color)).toBe(await color('peach'))
 await page.evaluate(()=>{const w=window as any,s=w.testWorkspace;s.clocks.timers=s.clocks.timers.slice(0,1);s.reminders=[];w.send('state',{...s})})
 await expect(page.locator('.glance')).toHaveCount(0)
})

test('pages with tabs share one place and size for them, and a long profile name stays in its shortcut',async({page})=>{
 await start(page)
 const seen:object[]=[]
 for(const [name,group] of [['PC care',''],['Clock','Clock view'],['Text tools','Text tools'],['File tools','']]){
   await nav(page,name)
   seen.push(await page.locator('main .toolbar .segments').first().evaluate(el=>{const r=el.getBoundingClientRect();return {x:Math.round(r.x),height:Math.round(r.height)}}))
   if(group)await expect(page.locator('main .toolbar').getByRole('group',{name:group})).toBeVisible()
 }
 expect(new Set(seen.map(s=>JSON.stringify(s))).size).toBe(1)
 await page.evaluate(()=>{const w=window as any,s=w.testWorkspace;s.presets[0].name='W'.repeat(60);s.shortcuts=[{id:'g',name:'Game',target:'C:\\Games\\Game.exe',profileId:s.presets[0].id,icon:null}];w.send('state',{...s})})
 await nav(page,'Game hub')
 expect(await page.locator('.shortcut').evaluate(el=>el.scrollWidth-el.clientWidth)).toBe(0)
 expect(await page.locator('.shortcut small').evaluate(el=>el.getBoundingClientRect().right<=el.closest('.shortcut')!.getBoundingClientRect().right)).toBe(true)
})

test('a failed clean up check does not claim there is nothing to clean',async({page})=>{
 await start(page)
 await page.evaluate(()=>{(window as any).fail={'care.scan':'Try again later.'}})
 await nav(page,'PC care')
 await expect(page.getByText('Could not load this').first()).toBeVisible()
 await expect(page.getByRole('button',{name:'Nothing to clean'})).toHaveCount(0)
})
