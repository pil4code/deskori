import {test,expect} from '@playwright/test'
import {monthDays,occurrences} from '../src/schedule'
import {dateKey} from '../src/format'
import type {Reminder} from '../src/types'
import {nav,start} from './fixture'

const make=(due:Date,repeat:Reminder['repeat'],more:Partial<Reminder>={}):Reminder=>({id:'r',title:'Test',due:due.toISOString(),repeat,done:false,fired:false,snoozeUntil:null,...more})
test('repeats land on the right days',()=>{
 const from=new Date(2026,8,1),to=new Date(2026,8,30),due=new Date(2026,8,9,18,30) // a Wednesday
 const days=(r:Reminder)=>occurrences(r,from,to).map(d=>d.getDate())
 expect(days(make(due,'none'))).toEqual([9])
 expect(days(make(due,'weekly'))).toEqual([9,16,23,30])
 expect(days(make(due,'daily'))).toHaveLength(22)
 expect(days(make(due,'weekdays'))).toEqual([9,10,11,14,15,16,17,18,21,22,23,24,25,28,29,30])
 expect(days(make(due,'daily',{done:true}))).toEqual([])
 expect(occurrences(make(due,'daily'),from,to).every(d=>d.getHours()===18&&d.getMinutes()===30)).toBe(true)
 expect(occurrences(make(due,'weekly'),new Date(2027,0,1),new Date(2027,0,10)).map(dateKey)).toEqual(['2027-01-06'])
 // A snoozed one shows once at its new time, and the routine goes on.
 expect(days(make(due,'weekly',{fired:true,snoozeUntil:new Date(2026,8,10,8).toISOString()}))).toEqual([10,16,23,30])
})
test('months are whole weeks from Monday',()=>{
 for(let m=0;m<24;m++){
   const days=monthDays(2026,m)
   expect(days.length%7).toBe(0)
   expect(days[0].getDay()).toBe(1)
   expect(days.filter(d=>d.getMonth()===m%12&&d.getFullYear()===2026+Math.floor(m/12))).toHaveLength(new Date(2026,m+1,0).getDate())
 }
})
test('the calendar shows reminders and adds one on the chosen day',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={}})
 const errors=await start(page)
 await nav(page,'Reminders')
 await nav(page,'Calendar')
 await page.locator('[aria-current=date]').focus()
 await page.keyboard.press('ArrowDown');await page.keyboard.press('ArrowRight')
 const chosen=page.locator('.monthGrid [aria-pressed=true]')
 await expect(chosen).toBeFocused()
 await expect(chosen).toHaveAttribute('aria-label',/^Thursday, September 17/)
 await nav(page,'Add reminder on this day')
 await expect(page.getByLabel('Date')).toHaveValue('2026-09-17')
 await page.keyboard.press('Escape')
 for(const [width,height] of [[850,575],[1340,875]]){
   await page.setViewportSize({width,height})
   expect(await page.locator('main').evaluate(el=>el.scrollWidth-el.clientWidth)).toBe(0)
 }
 await page.screenshot({path:'../artifacts/previews/calendar.png',animations:'disabled'})
 await nav(page,'Next month')
 await expect(page.getByRole('heading',{name:'October 2026'})).toBeVisible()
 await nav(page,'Today')
 await expect(page.getByRole('heading',{name:'September 2026'})).toBeVisible()
 expect(errors).toEqual([])
})
