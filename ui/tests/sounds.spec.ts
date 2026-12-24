import {test,expect} from '@playwright/test'
import {makeLoop,sounds} from '../src/soundscape'
import {nav,start} from './fixture'

test('every focus sound is even in volume and loops without a click',()=>{
 for(const name of sounds){
   let seed=7
   const loop=makeLoop(name,8000,()=>(seed=(seed*1103515245+12345)%2147483648)/2147483648)
   const loud=(a:Float32Array)=>Math.sqrt(a.reduce((s,v)=>s+v*v,0)/a.length)
   expect(loop.every(Number.isFinite),name).toBe(true)
   expect(loop.reduce((m,v)=>Math.max(m,Math.abs(v)),0),name).toBeLessThanOrEqual(1)
   expect(loud(loop),name).toBeGreaterThan(.04)
   expect(loud(loop),name).toBeLessThan(.15)
   // The jump from the end back to the start is no bigger than ordinary steps.
   let step=0
   for(let i=1;i<loop.length;i++)step=Math.max(step,Math.abs(loop[i]-loop[i-1]))
   expect(Math.abs(loop[0]-loop[loop.length-1]),name).toBeLessThanOrEqual(step)
 }
})
test('focus sounds mix, follow the timer and pause from any page',async({page})=>{
 const errors=await start(page)
 await nav(page,'Focus timer')
 const rain=page.getByRole('button',{name:'Rain',exact:true}),waves=page.getByRole('button',{name:'Waves',exact:true})
 await rain.click()
 await expect(rain).toHaveAttribute('aria-pressed','true')
 await waves.click()
 await page.getByLabel('Waves volume').fill('20')
 await nav(page,'Pause')
 await expect(page.getByRole('button',{name:'Pause focus sounds'})).toHaveCount(0)
 await nav(page,'Start focus')
 await expect(page.getByRole('button',{name:'Pause focus sounds'})).toBeVisible()
 await nav(page,'Notes')
 await nav(page,'Pause focus sounds')
 await expect(page.getByRole('button',{name:'Pause focus sounds'})).toHaveCount(0)
 await nav(page,'Focus timer')
 await expect(waves).toHaveAttribute('aria-pressed','true')
 await expect(page.getByLabel('Waves volume')).toHaveValue('20')
 await rain.click();await waves.click()
 await expect(rain).toHaveAttribute('aria-pressed','false')
 expect(errors).toEqual([])
})
