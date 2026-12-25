import {test,expect,type Page} from '@playwright/test'
import {audit} from './audit'
import {nav,start} from './fixture'

const shots=process.env.SHOTS
const picture=async(page:Page,name:string)=>{if(shots)await page.screenshot({path:'../artifacts/previews/look/'+name+'.png',animations:'disabled'})}
const change=(page:Page,run:string)=>page.evaluate(run=>{const w=window as any,s=w.testWorkspace;new Function('s','w',run)(s,w);w.send('state',{...s,settings:{...s.settings}})},run)
const pageNames=(page:Page)=>page.locator('.navRow:not([data-favorite]) .navLink').evaluateAll(all=>all.map(e=>e.getAttribute('aria-label')!))
const open=(page:Page,name:string)=>page.locator('.navRow:not([data-favorite]) .navLink[aria-label="'+name+'"]').click()

/** Every dialog: where it is, and the button that opens it. */
const dialogs:[string,string,string|RegExp,string?][]=[
 ['reminder','Reminders','New reminder'],['reminder-edit','Reminders',/Review game clips/],['note','Notes','New note'],['task','Tasks','New task'],['task-edit','Tasks',/^Prepare the team/],['habit','Habits','New habit'],['habit-edit','Habits',/^Edit Drink/],
 ['bill','Bills','New bill'],['bill-edit','Bills',/Car insurance/],['snippet','Text tools','New snippet'],['snippet-edit','Text tools',/^Edit Meeting|^Edit$/],['profile','Game hub','New profile'],['profile-edit','Game hub','Edit Gaming'],['steam','Game hub','Steam'],['shortcut','Game hub',/^Edit shortcut/],
 ['rule','Automation','New rule'],['layout','Window layout','Save current layout'],['layout-edit','Window layout','Edit Work'],['device','Devices',/^Display 7/],['customize','Overview','Customize'],['licenses','Settings','Third-party notices'],['restore','Settings','Restore'],['quit','Settings','Quit app'],
 ['clear','Clipboard','Clear'],['clean','PC care',/^Clean 1/],['city','Clock','World clock','Add city'],['add','Overview','Quick add'],['tidyRule','Tidy up','My rules']
]
for(const theme of ['light','dark'])test('every dialog fits and stays readable, '+theme,async({page})=>{
 test.setTimeout(90000)
 const errors=await start(page),problems:string[]=[]
 await change(page,"s.settings.theme='"+theme+"';s.shortcuts=[{id:'g',name:'Game',target:'C:\\\\Games\\\\Game.exe',profileId:'play',icon:null}]")
 for(const [width,height] of [[850,575],[1360,890]])for(const [name,where,button,then] of dialogs){
   await page.setViewportSize({width,height})
   await open(page,where)
   const main=page.locator(name==='add'?'.titlebar':'main')
   await main.getByRole('button',{name:button,exact:typeof button==='string'}).first().click()
   if(typeof then==='string')await main.getByRole('button',{name:then}).first().click()
   if(name==='tidyRule')await main.getByRole('button',{name:/rule/i}).last().click()
   await page.getByRole('dialog').waitFor({timeout:1500}).catch(()=>{})
   if(!await page.getByRole('dialog').count()){problems.push(name+': did not open');continue}
   await page.waitForTimeout(60)
   problems.push(...(await audit(page)).map(p=>name+' '+width+': '+p))
   const box=await page.getByRole('dialog').evaluate(d=>{const r=d.getBoundingClientRect(),f=d.querySelector('.formFoot')?.getBoundingClientRect();return {top:r.top,bottom:innerHeight-r.bottom,foot:f?innerHeight-f.bottom:1,focus:d.contains(document.activeElement)}})
   if(box.top<0||box.bottom<0||box.foot<0)problems.push(name+' '+width+': outside the window')
   if(!box.focus)problems.push(name+' '+width+': has no focus')
   await picture(page,theme+'-'+width+'-'+name)
   await page.keyboard.press('Escape')
   if(await page.getByRole('dialog').count())problems.push(name+' '+width+': Escape did not close it')
 }
 expect(problems).toEqual([]);expect(errors).toEqual([])
})

for(const [state,theme] of [['tabs','light'],['tabs','dark'],['empty','light'],['failed','dark'],['waiting','light'],['long','dark'],['long','light']])test('every page stays right: '+state+', '+theme,async({page})=>{
 test.setTimeout(90000)
 const errors=await start(page),problems:string[]=[]
 await change(page,"s.settings.theme='"+theme+"';s.settings.use24Hour="+(theme==='light'))
 if(state==='empty'){
   await change(page,"for(const k of ['reminders','layouts','snippets','rules','colors','notes','pins','shortcuts','alerts','presets','habits'])s[k]=[];s.tasks={items:[]};s.bills={items:[],currency:'EUR'};s.clocks={timers:[],cities:[],watch:{since:null,before:0,laps:[]}};s.tidy.rules=[]")
   await page.evaluate(()=>{const w=window as any,none:any[]=[];w.send('clips',none);w.send('devices',none);w.send('processes',none);w.send('audio',{devices:none,sessions:none});Object.assign(w.replies,{'display.list':none,'apps.list':none,'care.scan':none,'care.health':none,'care.startup':none,'care.large':none,'care.installed':none,'wins.list':{undo:false,screens:[{id:'s1',name:'Screen 1',primary:true,bounds:{x:0,y:0,width:2560,height:1440},work:{x:0,y:0,width:2560,height:1392}}],windows:none},'shots.list':{items:none,total:0,pins:0},'steam.list':none,'trends.get':{points:none,days:none},
     'files.state':{busy:null,renames:0,undo:null,pictures:none,check:null,formats:['jpeg'],folder:'C:\\Pictures',scan:null,converted:false},'tidy.state':{busy:null,undo:null,folder:null,shelf:none},'storage.state':{drives:none,folder:null,busy:null,progress:null,shown:null}})})
 }
 if(state==='failed'||state==='waiting')await page.evaluate(state=>{
   const w=window as any,wv=w.chrome.webview,old=wv.postMessage.bind(wv)
   wv.postMessage=(m:any)=>{if(/\.(list|state|get|scan|health|startup|installed|view|plan|running|read)$/.test(m.command)){if(state==='failed'){w.fail[m.command]='Windows did not answer, because another program is using this right now.'}else return}old(m)}
 },state)
 if(state==='long')await change(page,`const W='Extraordinarily'.repeat(9),J='とても長い名前のものです'.repeat(9),A='اسم طويل جدا '.repeat(12),n=[W,J,A],now=new Date().toISOString()
   s.reminders=n.map((title,i)=>({id:'r'+i,title,due:now,repeat:'weekdays',done:i===2,fired:true}));s.notes=n.map((title,i)=>({id:'n'+i,title,body:title+'\\n- [ ] '+title,pinned:!i,updated:now}));s.alerts=n.map((title,i)=>({id:'a'+i,kind:'reminder',title,body:title,at:now,read:i===2}))
   s.snippets=n.map((name,i)=>({id:'s'+i,name,text:name,group:name.slice(0,30),pinned:!i}));s.presets.forEach((p,i)=>p.name=n[i].slice(0,64));s.habits.forEach((h,i)=>h.name=n[i%3].slice(0,60));s.tasks.items.forEach((t,i)=>{t.title=n[i%3];t.list=n[i%3].slice(0,30);t.steps.forEach(x=>x.text=n[0])})
   s.bills.items.forEach((b,i)=>{b.name=n[i%3].slice(0,60);b.amount=9999999.99});s.rules=n.map((name,i)=>({id:'u'+i,name:name.slice(0,64),enabled:true,when:'app',value:W.slice(0,60)+'.exe',do:'profile',target:'play',undo:true,days:null}));s.layouts=[{id:'l',name:W.slice(0,50),saved:now,windows:n.map(name=>({app:'x',name,title:name}))}];s.shortcuts=n.map((name,i)=>({id:'x'+i,name,target:'C:\\\\'+name+'.exe',profileId:'play',icon:null}))
   s.clocks.timers.forEach((t,i)=>t.name=n[i%3].slice(0,40));s.tidy.rules.forEach((r,i)=>{r.value=W;r.to=n[i%3].slice(0,60)})
   w.send('clips',n.map((text,i)=>({id:'c'+i,text,length:text.length,at:now,pinned:!i,app:text.slice(0,60)})));w.send('devices',n.map((name,i)=>({id:'d'+i,name,group:'Audio',driver:W,className:W,maker:J,location:A,problem:i?0:39})))
   w.send('audio',{devices:n.map((name,i)=>({id:'e'+i,name,primary:i!==1,input:i===2,volume:50,muted:false})),sessions:n.map((name,i)=>({id:'q'+i,name,active:true,volume:10,muted:!i}))});w.send('media',{app:W,title:J,artist:A,playing:true,canNext:true,canPrevious:true,position:1,duration:9,art:null});w.send('processes',n.map(name=>({name,instances:2,cpu:1,memory:4e8})));w.send('info',{computer:W,os:'Windows 11',cpu:W,threads:9,gpus:[W],disks:[{root:'C:\\\\',name:W,total:1e12,free:4e11,type:'Fixed',format:'NTFS'}],plans:[{id:'one',name:W,current:true}]})`)
 for(const [width,height] of ([[1100,690],[850,575]] as const).slice(shots||state==='tabs'?0:1)){
   await page.setViewportSize({width,height})
   for(const name of await pageNames(page)){
     await open(page,name);await page.mouse.move(0,0)
     const tabs=page.locator('main .toolbar').first().locator('.segments').first().getByRole('button'),count=Math.max(1,await tabs.count())
     for(let i=0;i<count;i++){
       if(count>1){await tabs.nth(i).click();await page.mouse.move(0,0)}
       await page.waitForTimeout(state==='tabs'?170:90)
       problems.push(...(await audit(page)).map(p=>name+' '+i+' '+width+': '+p))
       if(state!=='tabs'||i||width===1100){
         await picture(page,state+'-'+theme+'-'+width+'-'+name.replace(/\W+/g,'')+i)
         if(shots&&width===1100&&await page.locator('main').evaluate(m=>m.scrollHeight>m.clientHeight+60)){await page.locator('main').evaluate(m=>m.scrollTo(0,m.scrollHeight));await picture(page,state+'-'+theme+'-'+width+'-'+name.replace(/\W+/g,'')+i+'b')}
       }
     }
   }
 }
 expect(problems).toEqual([]);expect(errors).toEqual([])
})

for(const theme of ['light','dark'])test('overview with everything, search, welcome and the tray panel stay right, '+theme,async({page,browser})=>{
 test.setTimeout(60000)
 await page.addInitScript(()=>{(window as any).withMedia=true})
 const errors=await start(page),problems:string[]=[]
 const look=async(on:Page,name:string)=>{await on.waitForTimeout(90);problems.push(...(await audit(on)).map(p=>name+': '+p));await picture(on,theme+'-'+name)}
 await change(page,"s.settings.theme='"+theme+"';s.settings.use24Hour=true;s.settings.widgets=['metrics','media','sound','focus','controls','reminders','habits','tasks','pins'];s.settings.favorites=['tasks','sound','notes','clock'];s.pins=['dev-1','dev-7','gone'];s.pinNames={gone:'Old headset with a name that is much too long for a small card on the overview'};s.clock={mode:'focus',seconds:1500,remaining:700,end:null};s.alerts=[{id:'a',kind:'x',title:'Test',body:'',at:new Date().toISOString(),read:false}]")
 for(const [width,height] of [[850,575],[1100,690],[1360,890]]){
   await page.setViewportSize({width,height});await look(page,'everything-'+width)
   await page.locator('main').evaluate(m=>m.scrollTo(0,m.scrollHeight));await look(page,'everything-'+width+'-end')
   await page.keyboard.press('Control+k');await look(page,'search-'+width)
   await page.keyboard.type('sound');await look(page,'search-sound-'+width);await page.keyboard.press('Escape')
   await page.locator('main').evaluate(m=>m.scrollTo(0,0))
 }
 await page.setViewportSize({width:850,height:575})
 await page.evaluate(()=>(window as any).send('runtime',{awake:true,startup:false,maximized:false,packaged:false,version:'1',firstRun:true}))
 await expect(page.getByRole('dialog')).toContainText('Welcome')
 await look(page,'welcome')
 expect(await page.getByRole('dialog').evaluate(d=>d.scrollHeight-d.clientHeight)).toBeLessThanOrEqual(1)
 const tray=await browser.newPage({viewport:{width:384,height:900}})
 await start(tray,'#panel');await change(tray,"s.settings.theme='"+theme+"'");await look(tray,'tray');await tray.close()
 expect(problems).toEqual([]);expect(errors).toEqual([])
})

test('small promises: time labels in a row, timer defaults opened, one error, no early verdict',async({page})=>{
 await start(page)
 await nav(page,'Performance')
 const tops=await page.locator('.trendAxis').first().locator('span').evaluateAll(all=>all.map(e=>Math.round(e.getBoundingClientRect().top)))
 expect(tops.length).toBeGreaterThan(2);expect(new Set(tops).size).toBe(1)
 await nav(page,'Focus timer');await page.getByRole('button',{name:'Timer defaults'}).click()
 await expect(page.locator('#timerDefaults input').first()).toBeFocused()
 await expect(page.locator('#timerDefaults')).toBeInViewport()
 await page.evaluate(()=>{(window as any).fail={'inbox.read':'Windows did not answer.'}})
 await nav(page,'Notifications');await page.locator('.toolbar').getByRole('button',{name:'Windows'}).click()
 await expect(page.locator('main').getByText('Windows did not answer.')).toBeVisible()
 await expect(page.locator('.toast')).not.toContainText('Windows did not answer')
 await page.evaluate(()=>{const w=(window as any).chrome.webview,post=w.postMessage;w.postMessage=(m:any)=>{if(m.command!=='care.scan')post.call(w,m)}})
 await nav(page,'PC care')
 await expect(page.getByText('Measuring')).toBeVisible();await expect(page.getByText('Nothing to clean')).toHaveCount(0)
})
