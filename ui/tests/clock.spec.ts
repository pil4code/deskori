import {test,expect,type Page} from '@playwright/test'
import {mkdirSync} from 'node:fs'
import {nav,sent,start as open} from './fixture'
import {parseReminder,parseTimer,readLength} from '../src/smart'
import {aheadText,cities,compare,findCities,offset} from '../src/cities'
import {lapList,lapTime} from '../src/format'

test.use({timezoneId:'Europe/Berlin'})
/** The same moment for the page and its sample data, wherever the tests run. */
async function start(page:Page){const errors=await open(page);await page.clock.setFixedTime('2026-09-09T14:21:00+02:00');return errors}

test('typed timers and lengths are understood, other text is left alone',()=>{
 for(const [text,seconds] of [['10',600],['1.5',90],['1:30',90],['1:05:00',3900],['90 sec',90],['1h30m',5400],['1 h 20 min',4800],['2 hours, 5 minutes and 10 seconds',7510],['half an hour',1800],['an hour and a half',5400],['1.5 hours',5400],['24 h',86400],
   ['0',null],['25 h',null],['1:75',null],['abc',null],['',null],['10 apples',null],['5 min 2 h',null],['-5',null]] as [string,number|null][])expect(readLength(text),text).toBe(seconds)
 for(const [text,name,seconds] of [['timer 10 min tea','Tea',600],['timer 10 min','',600],['timer 10','',600],['Timer 1:30','',90],['tea timer 5 min','Tea',300],['10 minute timer','',600],['set a timer for an hour','',3600],['start a 20 min timer for the oven','Oven',1200],
   ['set timer for pasta 9 minutes','Pasta',540],['timer 1h 30m slow roast','Slow roast',5400],['timer half an hour nap','Nap',1800],['timer 45 sec plank','Plank',45],['timer 3 min Ünal çay','Ünal çay',180]] as [string,string,number][])expect(parseTimer(text),text).toEqual({name,seconds})
 for(const text of ['timer','focus timer','sleep timer','sleep timer 30 min','focus timer 25 min','timer 5 pm meeting','timer in 10 min tea','set a timer at 5','timer tomorrow 10 min','10 min tea','timers 10 min','timer 90 hours','timer 10 min 5 min 3 min 2 min'])expect(parseTimer(text),text).toBeNull()
 expect(parseReminder('timer 10 min tea')).toBeNull()
})

test('every city has a known zone, and offsets follow summer time',()=>{
 expect(cities.length).toBeGreaterThanOrEqual(120)
 expect(new Set(cities.map(c=>c.name)).size).toBe(cities.length)
 for(const c of cities)expect(Number.isFinite(offset(Date.UTC(2026,0,1),c.zone)),c.name).toBe(true)
 const zone=(name:string)=>cities.find(c=>c.name===name)!.zone
 expect(offset(Date.UTC(2026,0,15),zone('New York'))).toBe(-300)
 expect(offset(Date.UTC(2026,6,15),zone('New York'))).toBe(-240)
 expect(offset(Date.UTC(2026,0,15),zone('Kathmandu'))).toBe(345)
 expect(offset(Date.UTC(2026,0,15),zone("St. John's"))).toBe(-210)
 // Between the American and the European change, New York is one hour closer to Berlin.
 expect(compare(Date.UTC(2026,2,20,14),zone('New York'),60)).toEqual({ahead:-300,days:0,hour:10})
 expect(compare(Date.UTC(2026,3,20,13),zone('New York'),120)).toEqual({ahead:-360,days:0,hour:9})
 expect(compare(Date.UTC(2026,8,9,20),zone('Tokyo'),120)).toEqual({ahead:420,days:1,hour:5})
 expect(compare(Date.UTC(2026,8,9,2),zone('Honolulu'),120).days).toBe(-1)
 expect([aheadText(0),aheadText(60),aheadText(-330),aheadText(45)]).toEqual(['Same time as here','1 hour ahead','5 hours 30 min behind','45 min ahead'])
 expect(findCities('sao')[0].name).toBe('São Paulo')
 expect(findCities('japan').map(c=>c.name)).toEqual(['Tokyo'])
})

test('laps mark the fastest and slowest',()=>{
 expect(lapList([1000,3000,3500]).map(l=>[l.ms,l.mark])).toEqual([[1000,''],[2000,'Slowest'],[500,'Fastest']])
 expect(lapList([1000]).map(l=>l.mark)).toEqual([''])
 expect([lapTime(0),lapTime(61239),lapTime(3723450)]).toEqual(['00:00.00','01:01.23','1:02:03.45'])
})

test('timers start from presets, typed lengths and search, and can be changed',async({page})=>{
 const errors=await start(page)
 await nav(page,'Clock')
 await expect(page.getByRole('timer',{name:'Tea, time left'})).toHaveText('7:00')
 await expect(page.getByRole('region',{name:'5 min timer'})).toContainText('Done at')
 await nav(page,'5 min')
 await nav(page,'Start')
 await expect(page.getByRole('alert').filter({hasText:'Type a time'})).toBeVisible()
 await page.getByLabel('Name').fill('Bread');await page.getByLabel('Time',{exact:true}).fill('1 h 20 min')
 await expect(page.getByText('Runs for 1 h 20 min.')).toBeVisible()
 await page.getByRole('switch',{name:'Repeat'}).click()
 await page.getByLabel('Time',{exact:true}).press('Enter')
 await expect.poll(()=>sent(page,'clock.start')).toEqual([{name:'',seconds:300,repeat:false},{name:'Bread',seconds:4800,repeat:true}])
 await nav(page,'Pause Tea');await nav(page,'Add a minute to Tea');await nav(page,'Resume Pasta');await nav(page,'Stop repeating Stretch');await nav(page,'Start again: 5 min timer');await nav(page,'Delete 5 min timer')
 await nav(page,'Delete Tea')
 await expect(page.getByRole('dialog')).toContainText('has not finished yet')
 expect(await sent(page,'clock.delete')).toEqual([{id:'t4'}])
 await page.keyboard.press('Escape')
 expect([await sent(page,'clock.pause'),await sent(page,'clock.minute'),await sent(page,'clock.resume'),await sent(page,'clock.repeat')]).toEqual([[{id:'t1'}],[{id:'t1'}],[{id:'t3'},{id:'t4'}],[{id:'t2',value:false}]])
 await page.keyboard.press('Control+k')
 await page.getByLabel('Search commands').fill('timer 10 min tea')
 await expect(page.getByRole('dialog').getByRole('option').first()).toContainText('Start timer: Tea')
 await page.keyboard.press('Enter')
 await expect.poll(async()=>(await sent(page,'clock.start')).at(-1)).toEqual({name:'Tea',seconds:600})
 expect(errors).toEqual([])
})

test('the stopwatch is right after leaving the page, and laps can be copied',async({page})=>{
 const errors=await start(page)
 await nav(page,'Clock');await nav(page,'Stopwatch')
 await expect(page.getByRole('timer',{name:'Stopwatch'})).toHaveText('03:24.38')
 await expect(page.locator('.laps .slowest')).toContainText('01:25.48')
 await expect(page.locator('.laps .fastest')).toContainText('Fastest')
 await nav(page,'Copy laps')
 expect((await sent(page,'copy'))[0].text.split('\n')[1]).toBe('1\t01:01.20\t01:01.20')
 await nav(page,'Continue')
 expect(await sent(page,'clock.watch')).toEqual([{action:'start'}])
 await page.evaluate(()=>{const w=window as any;w.testWorkspace.clocks={...w.testWorkspace.clocks,watch:{since:new Date(Date.now()).toISOString(),before:1000,laps:null}};w.send('state',{...w.testWorkspace})})
 await nav(page,'Notes')
 await page.clock.setFixedTime(new Date(await page.evaluate(()=>Date.now())+65000))
 await nav(page,'Clock')
 await expect(page.getByRole('timer',{name:'Stopwatch'})).toHaveText('01:06.00')
 await nav(page,'Lap');await nav(page,'Stop')
 expect((await sent(page,'clock.watch')).slice(1)).toEqual([{action:'lap'},{action:'stop'}])
 expect(errors).toEqual([])
})

test('the world clock plans a meeting and keeps the city list',async({page})=>{
 const errors=await start(page)
 await nav(page,'Clock');await nav(page,'World clock')
 const row=(name:string)=>page.locator('.cityRow').filter({hasText:name})
 const now=await page.evaluate(()=>Date.now())
 await expect(row('Tokyo').locator('.cityTime')).toHaveText(new Date(now).toLocaleTimeString('en-US',{timeZone:'Asia/Tokyo',hour:'numeric',minute:'2-digit'}))
 await expect(row('London')).toContainText('1 hour behind')
 await page.getByLabel('Date').fill('2026-03-20')
 const slider=page.getByRole('slider',{name:'Time here'})
 await slider.fill('60')
 await expect(slider).toHaveAttribute('aria-valuetext','3:00 PM')
 await expect(row('New York')).toContainText('5 hours behind')
 await expect(row('New York').locator('.cityTime')).toHaveText('10:00 AM')
 await slider.fill('76')
 await expect(row('Tokyo')).toContainText('Next day, 8 hours ahead')
 await page.evaluate(()=>{const w=window as any;w.testWorkspace.settings={...w.testWorkspace.settings,use24Hour:true};w.send('state',{...w.testWorkspace})})
 await expect(row('Tokyo').locator('.cityTime')).toHaveText('03:00')
 await nav(page,'Now')
 await expect(row('Tokyo')).not.toContainText('Next day')
 await nav(page,'Move Tokyo up');await nav(page,'Remove London');await nav(page,'Add city')
 await page.getByLabel('Search cities').fill('sao');await page.keyboard.press('Enter')
 await expect.poll(()=>sent(page,'clock.cities')).toEqual([{cities:['Tokyo','London','New York']},{cities:['Tokyo','New York']},{cities:['London','Tokyo','New York','São Paulo']}])
 await expect(page.getByRole('dialog')).toHaveCount(0)
 expect(errors).toEqual([])
})

test('every clock view fits at all sizes',async({page})=>{
 await start(page)
 mkdirSync('../artifacts/previews/pages',{recursive:true})
 await nav(page,'Clock')
 for(const theme of ['dark','light'])for(const view of ['Timers','Stopwatch','World clock']){
   await page.evaluate(theme=>{const w=window as any;w.testWorkspace.settings={...w.testWorkspace.settings,theme};w.send('state',{...w.testWorkspace})},theme)
   await page.locator('.segments').getByRole('button',{name:view,exact:true}).click()
   for(const [width,height] of [[850,575],[1100,690],[1360,890]]){
     await page.setViewportSize({width,height})
     expect(await page.locator('main').evaluate(el=>el.scrollWidth-el.clientWidth),view+width).toBe(0)
     if(process.env.SHOTS&&width!==1100)await page.screenshot({path:'../artifacts/previews/pages/clock-'+theme+'-'+width+'-'+view[0]+'.png',animations:'disabled'})
   }
 }
})
