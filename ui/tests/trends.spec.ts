import {test,expect} from '@playwright/test'
import {nav,sent,start} from './fixture'

test('performance history shows a value under the pointer and by keyboard',async({page})=>{
 const errors=await start(page)
 await nav(page,'Performance')
 const cpu=page.getByRole('slider',{name:'CPU history'})
 await expect(cpu).toHaveAttribute('aria-valuetext',/Average \d+%, peak \d+%/)
 await cpu.focus();await page.keyboard.press('ArrowLeft');await page.keyboard.press('ArrowLeft')
 await expect(cpu).toHaveAttribute('aria-valuetext',/^\d+% at \d+:\d\d [AP]M$/)
 await cpu.hover({position:{x:40,y:40}})
 await expect(page.locator('.crosshair')).toHaveCount(3)
 await nav(page,'7 days')
 expect((await sent(page,'trends.get')).at(-1)).toEqual({range:'week'})
 await nav(page,'Clear')
 await nav(page,'Clear history')
 await expect.poll(()=>sent(page,'trends.clear')).toHaveLength(1)
 expect(errors).toEqual([])
})
test('history and data use explain themselves while empty',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={'trends.get':{points:[],days:[]}}})
 await start(page)
 await nav(page,'Performance')
 await expect(page.getByText('History starts now')).toBeVisible()
 await nav(page,'Network & storage')
 await expect(page.getByText('Counting starts now')).toBeVisible()
})
