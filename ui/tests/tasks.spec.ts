import {test,expect,type Page} from '@playwright/test'
import {nav,sent,start} from './fixture'
import {dayName,forToday,fullDay,parseTask} from '../src/todo'
import type {Todo} from '../src/types'

const items=(page:Page,change:string)=>page.evaluate(code=>{const w=window as any;w.testWorkspace.tasks={items:new Function('items','return '+code)(w.testWorkspace.tasks.items)};w.send('state',{...w.testWorkspace})},change)
const row=(page:Page,id:string)=>page.locator('[data-task="'+id+'"]')
const order=(page:Page)=>page.locator('[data-task]').evaluateAll(all=>all.map(e=>(e as HTMLElement).dataset.task))

test('plain words become a day, a list, a repeat and importance',()=>{
 const now=new Date(2026,8,9,14,21) // a Wednesday
 const read=(text:string,at=now)=>{const t=parseTask(text,['Side project','Home'],at);return t&&[t.title,t.due,t.important?'!':'',t.list,t.repeat].join('|')}
 for(const [text,want] of [
  ['pay rent friday','Pay rent|2026-09-11|||none'],['call Sam tomorrow','Call Sam|2026-09-10|||none'],['! pay rent friday #home','Pay rent|2026-09-11|!|Home|none'],['pay rent ! #garden today','Pay rent|2026-09-09|!|Garden|none'],
  ['!book a table','Book a table||!||none'],['sketch #side-project','Sketch|||Side project|none'],['sketch #SideProject','Sketch|||Side project|none'],['prüfen #Büro','Prüfen|||Büro|none'],
  ['pay rent by friday','Pay rent|2026-09-11|||none'],['walk in 3 days','Walk|2026-09-12|||none'],['trip wednesday','Trip|2026-09-16|||none'],
  ['water plants every day','Water plants|2026-09-09|||daily'],['standup every weekday','Standup|2026-09-09|||weekdays'],['bins every wednesday','Bins|2026-09-09|||weekly'],['bins every friday','Bins|2026-09-11|||weekly'],
  ['report every month on the 31st','Report|2026-10-31|||monthly'],['review weekly','Review|2026-09-09|||weekly'],['Daily standup notes','Daily standup notes||||none'],['call every month from 5 October','Call from|2026-10-05|||monthly'],
  ['party 5 March','Party|2027-03-05|||none'],['party on Sep 9','Party|2026-09-09|||none'],['party dec 24th','Party|2026-12-24|||none'],['trip 2026-10-02','Trip|2026-10-02|||none'],['trip 3 oct 2028','Trip|2028-10-03|||none'],['leap 29 feb','Leap|2028-02-29|||none'],
  ['odd 31 april','Odd 31 april||||none'],['pay on the 5th','Pay|2026-10-05|||none'],
  // Things that only look special stay in the title.
  ['Call mom!','Call mom!||||none'],['Fix bug #123','Fix bug #123||||none'],['Learn C#','Learn C#||||none'],['Dinner by 2 chefs','Dinner by 2 chefs||||none'],['Plan for next week','Plan for next week||||none'],['Read next week’s menu','Read next week’s menu||||none'],
  // Next week is its Monday, or the day named with it.
  ['Buy milk next week','Buy milk|2026-09-14|||none'],['next week call Sam','Call Sam|2026-09-14|||none'],['send it by next week !','Send it|2026-09-14|!||none'],['call Sam friday next week','Call Sam|2026-09-18|||none'],['call Sam next week on sunday','Call Sam|2026-09-20|||none'],['bins every friday next week','Bins|2026-09-18|||weekly'],
  ['water plants every other day','Water plants|2026-09-09|||days2'],['water plants every 2 days','Water plants|2026-09-09|||days2'],['water plants every second day #home','Water plants|2026-09-09||Home|days2'],
  ['bins every 2 weeks','Bins|2026-09-09|||weeks2'],['bins every other friday','Bins|2026-09-11|||weeks2'],['bins every two weeks on friday','Bins|2026-09-11|||weeks2'],['report fortnightly','Report|2026-09-09|||weeks2'],
  ['bins every 3 weeks','Bins every 3 weeks||||none'],['pay every other month','Pay every other month||||none'],['walk every second monday','Walk every second monday||||none'],
  // A time stays readable.
  ['call Sam tomorrow at 5pm','Call Sam at 5pm|2026-09-10|||none'],['meet at 9:30','Meet at 9:30|2026-09-09|||none'],['meet at 9:30 am','Meet at 9:30 am|2026-09-10|||none']
 ])expect(read(text),text).toBe(want)
 expect([13,14].map(d=>parseTask('call Sam next week',[],new Date(2026,8,d,9))!.due)).toEqual(['2026-09-14','2026-09-21']) // a Sunday and a Monday
 expect(['bins every 3 weeks','pay tax every year','run each morning','read every day','pay insurance yearly','a yearly plan','Everyday things'].map(t=>parseTask(t,[],now)!.unread)).toEqual(['every 3 weeks','every year','each morning','','yearly','',''])
 expect(read('pay rent today',new Date(2026,8,9,23,50))).toBe('Pay rent|2026-09-09|||none')
 expect(read('pay rent tomorrow',new Date(2026,11,31,0,5))).toBe('Pay rent|2027-01-01|||none')
 expect(read('standup every weekday',new Date(2026,8,12,9))).toBe('Standup|2026-09-14|||weekdays')
 expect(read('report on the 31st',new Date(2026,11,31,9))).toBe('Report|2026-12-31|||none')
 expect(read('report on the 30th',new Date(2027,0,31,9))).toBe('Report|2027-03-30|||none')
 for(const empty of ['','  ','#home','!','! #home every day'])expect(read(empty),empty).toBeNull()
 expect(parseTask('call Sam tomorrow at 5pm',[],now)!.timed).toEqual({title:'Call Sam',due:new Date(2026,8,10,17)})
 expect(parseTask('call Sam tomorrow',[],now)!.timed).toBeNull()
 expect([dayName('2026-09-08','2026-09-09'),dayName('2026-09-15','2026-09-09'),dayName('2026-09-16','2026-09-09'),dayName('2027-01-02','2026-09-09'),fullDay('2026-09-10','2026-09-09')]).toEqual(['Yesterday','Tuesday','Sep 16','Jan 2, 2027','Tomorrow, Sep 10'])
 const t={due:null,planned:'2026-09-08',done:null} as Todo
 expect([forToday(t,'2026-09-09'),forToday(t,'2026-09-07'),forToday({...t,done:'x'},'2026-09-09')]).toEqual([true,false,false])
})

test('quick add shows what it understood, adds it and offers a reminder for a time',async({page})=>{
 const errors=await start(page)
 await nav(page,'Tasks')
 const box=page.getByLabel('Add a task'),read=page.locator('.taskRead')
 await expect(page.getByRole('button',{name:'Add',exact:true})).toBeDisabled()
 await box.fill('pay rent friday ! #home')
 await expect(read).toHaveText(/Pay rent\s*Friday\s*Important\s*Home/)
 expect(await sent(page,'tasks.save')).toHaveLength(0)
 await page.keyboard.press('Enter')
 await expect(box).toHaveValue('');await expect(box).toBeFocused()
 await expect(page.locator('.toast')).toContainText('Friday')
 await box.fill('think')
 await expect(read).toContainText('For today')
 await page.keyboard.press('Enter')
 const empty={note:'',steps:[],repeat:'none'}
 await expect.poll(()=>sent(page,'tasks.save')).toEqual([{...empty,title:'Pay rent',due:'2026-09-11',important:true,list:'Home',today:false},{...empty,title:'Think',due:'',important:false,list:'',today:true}])
 await nav(page,'All')
 await box.fill('#home')
 await expect(read).toContainText('Add a few words')
 await box.fill('call Sam tomorrow at 5pm')
 await expect(read).toContainText('Call Sam at 5pm')
 await page.evaluate(()=>{(window as any).fail['tasks.save']='You can keep up to 500 open tasks.'})
 await page.keyboard.press('Enter')
 await expect(page.locator('.toast.error')).toContainText('up to 500')
 await expect(box).toHaveValue('call Sam tomorrow at 5pm')
 await nav(page,'Set a reminder')
 await expect(page.getByRole('dialog').getByLabel('Reminder',{exact:true})).toHaveValue('Call Sam')
 await expect(page.getByRole('dialog').getByLabel('Time')).toHaveValue('5:00 PM')
 expect(errors).toEqual([])
})

test('today, upcoming, all and done show the right tasks, also after midnight',async({page})=>{
 const errors=await start(page)
 await nav(page,'Tasks')
 await expect(page.getByText('4 tasks for today, 1 overdue')).toBeVisible()
 expect(await order(page)).toEqual(['k1','k2','k3','k4'])
 await expect(row(page,'k1')).toContainText('Due Sep 7')
 await nav(page,'Upcoming')
 expect(await order(page)).toEqual(['k5','k6','k7'])
 await expect(page.getByRole('group',{name:'Tomorrow, Sep 10'})).toContainText('Call the dentist')
 await nav(page,'All')
 expect(await order(page)).toEqual(['k1','k4','k7','k2','k6','k8','k3','k5'])
 await page.getByLabel('Search tasks').fill('slides')
 expect(await order(page)).toEqual(['k3'])
 await nav(page,'Done')
 await page.getByRole('checkbox',{name:'Reopen Renew the passport'}).click()
 await expect.poll(()=>sent(page,'tasks.done')).toEqual([{id:'k9',value:false}])
 await nav(page,'Clear')
 await expect(page.getByRole('dialog')).toContainText('cannot be undone')
 expect(await sent(page,'tasks.clear')).toHaveLength(0)
 await page.getByRole('dialog').getByRole('button',{name:'Clear',exact:true}).click()
 await expect.poll(()=>sent(page,'tasks.clear')).toHaveLength(1)
 await nav(page,'Today')
 await page.clock.setFixedTime(new Date(2026,8,10,0,0,1))
 await expect(page.getByText('5 tasks for today, 3 overdue')).toBeVisible()
 expect(await order(page)).toEqual(['k1','k2','k3','k4','k5'])
 expect(errors).toEqual([])
})

test('complete and delete can be undone, from the message and with Ctrl+Z',async({page})=>{
 const errors=await start(page)
 await nav(page,'Tasks')
 await page.getByRole('checkbox',{name:'Complete Pay rent'}).click()
 await expect(page.locator('.toast')).toContainText('Task completed')
 await page.locator('.toast').getByRole('button',{name:'Undo'}).click()
 await expect.poll(()=>sent(page,'tasks.done')).toEqual([{id:'k2',value:true},{id:'k2',value:false}])
 await row(page,'k4').hover()
 await row(page,'k4').getByRole('button',{name:'Delete task'}).click()
 await expect(page.locator('.toast')).toContainText('Task deleted')
 await page.locator('main').focus()
 await page.keyboard.press('Control+z')
 await expect.poll(async()=>(await sent(page,'tasks.restore')).map((d:any)=>[d.task.id,d.index])).toEqual([['k4',3]])
 await page.keyboard.press('Control+z')
 await page.waitForTimeout(100)
 expect(await sent(page,'tasks.restore')).toHaveLength(1)
 expect(errors).toEqual([])
})

test('put tasks in order with the keyboard and by dragging',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={'tasks.move':({id,to,after}:any,w:any,send:any)=>{const all=w.tasks.items,item=all.find((t:any)=>t.id===id),list=all.filter((t:any)=>t.id!==id);list.splice(list.findIndex((t:any)=>t.id===to)+(after?1:0),0,item);w.tasks={items:list};send('state',{...w});return null}}})
 const errors=await start(page)
 await nav(page,'Tasks')
 const grip=(name:string)=>page.getByRole('button',{name:'Move '+name})
 await grip('Pay rent').focus()
 await page.keyboard.press('ArrowDown')
 await expect.poll(()=>order(page)).toEqual(['k1','k3','k2','k4'])
 await expect(grip('Pay rent')).toBeFocused()
 await expect(page.getByText('Pay rent is now 2 of 3')).toBeAttached()
 await page.keyboard.press('ArrowDown')
 await expect.poll(()=>order(page)).toEqual(['k1','k3','k4','k2'])
 await expect(grip('Pay rent')).toBeFocused()
 await page.keyboard.press('ArrowDown')
 expect(await sent(page,'tasks.move')).toHaveLength(2)
 const middle=async(id:string)=>{const b=(await row(page,id).boundingBox())!;return b.y+b.height/2}
 await row(page,'k2').hover()
 const from=(await grip('Pay rent').boundingBox())!
 await page.mouse.move(from.x+from.width/2,from.y+from.height/2);await page.mouse.down()
 await page.mouse.move(from.x,await middle('k3')-12,{steps:5})
 await expect(row(page,'k3')).toHaveClass(/dropBefore/)
 await page.keyboard.press('Escape')
 await page.mouse.up()
 expect(await sent(page,'tasks.move')).toHaveLength(2)
 await page.mouse.move(from.x+from.width/2,from.y+from.height/2);await page.mouse.down()
 await page.mouse.move(from.x,await middle('k3')-12,{steps:5});await page.mouse.up()
 await expect.poll(()=>order(page)).toEqual(['k1','k2','k3','k4'])
 expect((await sent(page,'tasks.move')).at(-1)).toEqual({id:'k2',to:'k3',after:false})
 expect(errors).toEqual([])
})

test('steps, importance, today, focus and reminder from a task',async({page})=>{
 const errors=await start(page)
 await nav(page,'Tasks')
 await page.getByRole('button',{name:'Steps of Prepare the team presentation, 1 of 3 done'}).click()
 await page.getByRole('checkbox',{name:'Draft the slides'}).click()
 await expect.poll(()=>sent(page,'tasks.step')).toEqual([{id:'k3',step:'b',value:true}])
 await expect(row(page,'k2').getByRole('button',{name:'Already in Today'})).toBeDisabled()
 await row(page,'k4').getByRole('button',{name:'Remove from Today'}).click()
 await row(page,'k2').getByRole('button',{name:'Not important'}).click()
 await expect.poll(()=>sent(page,'tasks.today')).toEqual([{id:'k4',value:false}])
 await expect.poll(()=>sent(page,'tasks.important')).toEqual([{id:'k2',value:false}])
 await row(page,'k3').getByRole('button',{name:'Start focus timer'}).click()
 await expect.poll(()=>sent(page,'timer')).toEqual([{action:'start',mode:'focus',minutes:25}])
 await expect(page.locator('.miniTimer')).toBeVisible()
 await row(page,'k3').getByRole('button',{name:'Start focus timer'}).click()
 await expect(page.locator('.toast')).toContainText('already running')
 expect(await sent(page,'timer')).toHaveLength(1)
 await nav(page,'Upcoming')
 await row(page,'k6').getByRole('button',{name:'Set a reminder'}).click()
 const dialog=page.getByRole('dialog')
 await expect(dialog.getByLabel('Reminder',{exact:true})).toHaveValue('Water the plants')
 await expect(dialog.getByLabel('Date')).toHaveValue('2026-09-11');await expect(dialog.getByLabel('Time')).toHaveValue('9:00 AM')
 await nav(page,'Set reminder')
 await expect.poll(async()=>(await sent(page,'reminder.save'))[0]).toMatchObject({title:'Water the plants',due:new Date(2026,8,11,9).toISOString()})
 expect(errors).toEqual([])
})

test('the dialog edits everything, also from search',async({page})=>{
 const errors=await start(page)
 await page.keyboard.press('Control+k');await page.keyboard.type('new task');await page.keyboard.press('Enter')
 const dialog=page.getByRole('dialog',{name:'New task'})
 await expect(dialog.getByLabel('Task',{exact:true})).toBeFocused()
 await page.keyboard.type('Send the invoices')
 await dialog.getByRole('button',{name:'Next Monday'}).click()
 await expect(dialog.getByLabel('Day',{exact:true})).toHaveValue('2026-09-14')
 await dialog.getByLabel('Day',{exact:true}).fill('2026-10-31')
 await dialog.getByLabel('Repeat').selectOption('monthly')
 await expect(dialog).toContainText('Shorter months use their last day.')
 await dialog.getByLabel('List').fill('Work')
 await dialog.getByRole('button',{name:'Add a step'}).click()
 await expect(dialog.getByRole('textbox',{name:'Step 1'})).toBeFocused()
 await page.keyboard.type('Write');await page.keyboard.press('Enter')
 await expect(dialog.getByRole('textbox',{name:'Step 2'})).toBeFocused()
 await page.keyboard.type('Send');await page.keyboard.press('Enter');await expect(dialog.getByRole('textbox',{name:'Step 3'})).toBeFocused()
 await page.keyboard.press('Backspace')
 await expect(dialog.getByRole('textbox',{name:'Step 3'})).toHaveCount(0);await expect(dialog.getByRole('textbox',{name:'Step 2'})).toBeFocused()
 await dialog.getByRole('switch',{name:'Important'}).click()
 if(process.env.SHOTS)await page.screenshot({path:'../artifacts/previews/pages/task-dialog.png',animations:'disabled'})
 await dialog.getByRole('button',{name:'Add task'}).click()
 await expect.poll(()=>sent(page,'tasks.save')).toEqual([{title:'Send the invoices',note:'',due:'2026-10-31',repeat:'monthly',list:'Work',important:true,steps:[{id:'',text:'Write',done:false},{id:'',text:'Send',done:false}]}])
 await nav(page,'Tasks')
 await row(page,'k3').getByText('Prepare the team presentation').click()
 await nav(page,'Remove step 2');await nav(page,'No day');await nav(page,'Save changes')
 await expect.poll(async()=>(await sent(page,'tasks.save'))[1]).toEqual({id:'k3',title:'Prepare the team presentation',note:'Keep it under ten minutes.',due:'',repeat:'none',list:'Work',important:false,steps:[{id:'a',text:'Collect the numbers',done:true},{id:'c',text:'Practice once',done:false}]})
 expect(errors).toEqual([])
})

test('a list can be renamed, and joining another one is told first',async({page})=>{
 const errors=await start(page)
 await nav(page,'Tasks');await nav(page,'All');await nav(page,'Rename list Home')
 const dialog=page.getByRole('dialog',{name:'Rename list'}),name=dialog.getByLabel('Name')
 await expect(name).toBeFocused();await expect(name).toHaveValue('Home')
 await name.fill('home');await expect(dialog.locator('.hint')).toHaveCount(0)
 await name.fill('work ')
 await expect(dialog).toContainText('There is already a list named Work.');await expect(dialog.getByRole('button',{name:'Join lists'})).toBeVisible()
 await name.fill('House')
 if(process.env.SHOTS)await page.screenshot({path:'../artifacts/previews/pages/task-list.png',animations:'disabled'})
 await dialog.getByRole('button',{name:'Rename',exact:true}).click()
 await expect.poll(()=>sent(page,'tasks.list')).toEqual([{list:'Home',name:'House'}])
 await expect(page.locator('.toast')).toContainText('List renamed')
 expect(errors).toEqual([])
})

test('a repeat that is not understood is said plainly, and search finds tasks and bills',async({page})=>{
 const errors=await start(page)
 await nav(page,'Tasks')
 await page.getByLabel('Add a task').fill('descale the kettle every 3 months')
 await expect(page.locator('.taskRead')).toContainText('Deskori cannot repeat a task “every 3 months”. The words stay in the title.')
 if(process.env.SHOTS)await page.screenshot({path:'../artifacts/previews/pages/task-unread.png',animations:'disabled'})
 await page.getByLabel('Add a task').fill('descale the kettle every 2 weeks')
 await expect(page.locator('.taskRead')).toHaveText(/Descale the kettle\s*Today\s*Every 2 weeks/)
 for(const [query,title,field] of [['dentist','Edit task','Task'],['music stream','Edit bill','Name']]){
   await page.keyboard.press('Control+k');await page.getByLabel('Search commands').fill(query);await page.keyboard.press('Enter')
   await expect(page.getByRole('dialog',{name:title}).getByLabel(field,{exact:true})).toHaveValue(/dentist|Music/)
   await page.keyboard.press('Escape');await expect(page.getByRole('dialog')).toHaveCount(0)
 }
 expect(errors).toEqual([])
})

test('your day brings reminders, habits and tasks together',async({page})=>{
 const errors=await start(page)
 await page.evaluate(()=>{const w=window as any;w.testWorkspace.reminders=[{id:'1',title:'Review game clips',due:new Date(2026,8,9,15,30).toISOString(),repeat:'none',done:false,fired:false},{id:'2',title:'Back up project files',due:new Date(2026,8,9,17,30).toISOString(),repeat:'daily',done:false,fired:false}];w.testWorkspace.reminders.push({id:'old',title:'Send the parcel',due:new Date(2026,8,8,9).toISOString(),repeat:'none',done:false,fired:true},{id:'far',title:'Next week',due:new Date(2026,8,16,9).toISOString(),repeat:'none',done:false,fired:false});w.send('state',{...w.testWorkspace})})
 await nav(page,'Tasks')
 const day=page.getByRole('region',{name:'Your day'})
 expect(await day.locator('.moments').first().locator('strong,.nowLine').evaluateAll(all=>all.map(e=>e.textContent||'now'))).toEqual(['Send the parcel','2:21 PM','Review game clips','Back up project files','Drink water'])
 await expect(day.getByRole('button',{name:/Send the parcel/})).toContainText('Yesterday')
 await expect(day).not.toContainText('Next week')
 await expect(day.getByRole('button',{name:/Pay rent/})).toBeVisible()
 await day.getByRole('button',{name:/Read a few pages/}).click()
 await expect(page.locator('.habitsPage')).toBeVisible()
 await nav(page,'Tasks');await day.getByRole('button',{name:/Review game clips/}).click()
 await expect(page.locator('.remindersPage')).toBeVisible()
 await page.evaluate(()=>{const w=window as any;Object.assign(w.testWorkspace,{habits:[],reminders:[],tasks:{items:[]}});w.send('state',{...w.testWorkspace})})
 await nav(page,'Tasks')
 await expect(day).toContainText('A free day');await expect(page.getByText('What needs to be done?')).toBeVisible()
 if(process.env.SHOTS)await page.screenshot({path:'../artifacts/previews/pages/tasks-empty.png',animations:'disabled'})
 expect(errors).toEqual([])
})

test('the overview row completes tasks, never scrolls and stays off for a layout made earlier',async({page})=>{
 const errors=await start(page)
 const strip=page.getByRole('region',{name:'Tasks'})
 await expect(strip).toContainText('4 left')
 await strip.getByRole('checkbox',{name:'Pay rent'}).click()
 await expect.poll(()=>sent(page,'tasks.done')).toEqual([{id:'k2',value:true}])
 await items(page,"Array.from({length:9},(_,i)=>({...items[1],id:'n'+i,title:'A task with quite a long name '+i}))")
 await expect(strip.getByRole('button',{name:'5 more'})).toBeVisible()
 for(const [width,height] of [[1340,875],[1180,752],[1100,750],[1000,700],[850,575]]){
   await page.setViewportSize({width,height})
   const l=await page.locator('main').evaluate(el=>({h:el.scrollWidth-el.clientWidth,v:el.scrollHeight-el.clientHeight}))
   expect(l.h,width+' sideways').toBe(0)
   if(height>=750)expect(l.v,width+'x'+height).toBe(0)
 }
 await items(page,"items.slice(0,1).map(t=>({...t,due:'2026-12-01',planned:null}))")
 await expect(strip).toContainText('Nothing left for today')
 await page.evaluate(()=>{const w=window as any;w.testWorkspace.settings.widgets=['metrics','sound','habits'];w.send('state',{...w.testWorkspace})})
 await expect(strip).toHaveCount(0)
 expect(errors).toEqual([])
})

test('long names, 500 tasks and new PC readings stay smooth',async({page})=>{
 await start(page)
 await items(page,"Array.from({length:500},(_,i)=>({...items[2],id:'n'+i,title:i%2?'W'.repeat(160):'Task '+i,list:'L'.repeat(40),due:'2026-09-01'}))")
 await nav(page,'Tasks')
 await expect(page.locator('[data-task]')).toHaveCount(500)
 for(const [width,height] of [[1340,875],[1100,690],[850,575]]){
   await page.setViewportSize({width,height})
   expect(await page.locator('main').evaluate(el=>el.scrollWidth-el.clientWidth),width+' sideways').toBe(0)
 }
 // Every late row makes a date text while it is drawn.
 const drawn=await page.evaluate(async()=>{const w=window as any,real=Date.prototype.toLocaleDateString;let n=0
   Date.prototype.toLocaleDateString=function(...a:any){n++;return (real as any).apply(this,a)}
   for(let i=0;i<5;i++){w.send('sample',{cpu:i,gpu:1,ram:3e10,available:1e10,uplink:0,down:1,up:1,uptime:1,scheme:'one',battery:null,plugged:true,adapters:[],at:new Date().toISOString()});await new Promise(r=>setTimeout(r,20))}
   Date.prototype.toLocaleDateString=real;return n})
 expect(drawn).toBeLessThan(50)
})
