import {test,expect,type Page} from '@playwright/test'
import {nav,sent,start} from './fixture'

const setBody=(page:Page,body:string,more:object={})=>page.evaluate(([body,more])=>{const w=window as any,s=w.testWorkspace;s.notes=[{id:'n',title:'Trip',body,pinned:false,updated:new Date().toISOString()}];Object.assign(s,more);w.send('state',{...s})},[body,more] as const)

test('a note goes on the desktop and comes off again',async({page})=>{
 const errors=await start(page)
 await setBody(page,'Tent');await nav(page,'Notes')
 await nav(page,'Put on desktop')
 expect(await sent(page,'sticky.open')).toEqual([{id:'n'}])
 await setBody(page,'Tent',{stickies:[{id:'n',color:'peach',front:false}]})
 await nav(page,'Take off the desktop')
 expect(await sent(page,'sticky.close')).toEqual([{id:'n'}])
 expect(errors).toEqual([])
})

test('an open editor follows the desktop until something is typed, then tells what will happen',async({page})=>{
 const errors=await start(page)
 await setBody(page,'Tent');await nav(page,'Notes')
 await page.locator('.noteContent').click()
 const text=page.getByLabel('Note text')
 await setBody(page,'Tent and map')
 await expect(text).toHaveValue('Tent and map')
 await text.fill('Boat')
 await expect(page.getByText('also changed on the desktop')).toHaveCount(0)
 await setBody(page,'Tent, map and rope')
 await expect(text).toHaveValue('Boat')
 await expect(page.getByText('also changed on the desktop')).toBeVisible()
 await page.screenshot({path:'../artifacts/previews/note-both.png',animations:'disabled'})
 await nav(page,'Save note')
 expect(await sent(page,'note.save')).toEqual([{id:'n',title:'Trip',body:'Boat',pinned:false,base:'Tent and map'}])
 await expect(page.locator('.toast')).toContainText('a note of its own')
 expect(errors).toEqual([])
})
