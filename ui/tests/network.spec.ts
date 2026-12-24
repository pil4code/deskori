import {test,expect} from '@playwright/test'
import {nav,sent,start} from './fixture'

test('the connection check runs on request and explains the result',async({page})=>{
 const errors=await start(page)
 const answer=(value:object)=>page.evaluate(v=>{(window as any).replies['net.check']=v},value)
 await nav(page,'Network & storage')
 const panel=page.getByRole('region',{name:'Connection check'})
 expect(await sent(page,'net.check')).toHaveLength(0) // never on its own
 await answer({reading:{connected:true,hasRouter:true,router:0,lost:0,lookup:12,internet:18,signIn:false},verdict:{state:'good',title:'Everything works',advice:'Your connection answers quickly.'}})
 await panel.getByRole('button',{name:'Check now'}).click()
 await expect(panel.getByRole('heading',{name:'Everything works'})).toBeVisible()
 await expect(panel.locator('dd')).toHaveText(['under 1 ms','12 ms','18 ms'])
 await page.screenshot({path:'../artifacts/previews/network.png',animations:'disabled'})
 await answer({reading:{connected:true,hasRouter:true,router:null,lost:100,lookup:null,internet:null,signIn:false},verdict:{state:'bad',title:'Your router does not answer',advice:'Move closer to it.'}})
 await panel.getByRole('button',{name:'Check again'}).click()
 await expect(panel.locator('dd')).toHaveText(['Does not answer','Failed','Failed'])
 await answer({reading:{connected:true,hasRouter:true,router:2,lost:0,lookup:null,internet:40,signIn:false},verdict:{state:'good',title:'Everything works',advice:'Your connection answers quickly.'}})
 await panel.getByRole('button',{name:'Check again'}).click()
 await expect(panel.locator('dd')).toHaveText(['2 ms','Through a proxy','40 ms'])
 await answer({reading:{connected:false,hasRouter:false,router:null,lost:0,lookup:null,internet:null,signIn:false},verdict:{state:'bad',title:'Not connected',advice:'Turn on Wi-Fi.'}})
 await panel.getByRole('button',{name:'Check again'}).click()
 await expect(panel.locator('dd')).toHaveCount(0)
 for(const width of [850,1340]){
   await page.setViewportSize({width,height:700})
   expect(await page.locator('main').evaluate(el=>el.scrollWidth-el.clientWidth)).toBe(0)
 }
 expect(errors).toEqual([])
})

test('the check button keeps the keyboard focus while it works',async({page})=>{
 await start(page)
 await nav(page,'Network & storage')
 await page.evaluate(()=>{const w=window as any,post=w.chrome.webview.postMessage;w.chrome.webview.postMessage=(m:any)=>{if(m.command==='net.check')w.finish=()=>post(m);else post(m)};w.replies['net.check']={reading:{connected:false,hasRouter:false,router:null,lost:0,lookup:null,internet:null,signIn:false},verdict:{state:'bad',title:'Not connected',advice:'Turn on Wi-Fi.'}}})
 await page.getByRole('button',{name:'Check now'}).focus()
 await page.keyboard.press('Enter')
 await expect(page.getByRole('button',{name:'Checking…'})).toBeDisabled()
 // Readings keep coming in from Windows meanwhile and afterwards.
 const news=()=>page.evaluate(()=>(window as any).send('media',null))
 await news()
 await page.waitForTimeout(900)
 await page.evaluate(()=>(window as any).finish())
 await expect(page.getByText('Turn on Wi-Fi.')).toBeVisible()
 await news()
 await expect(page.getByRole('button',{name:'Check again'})).toBeFocused()
})
