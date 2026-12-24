import {test,expect} from '@playwright/test'
import {nav,sent,start} from './fixture'

test('rules for stepping away, layouts and sleeping',async({page})=>{
 const errors=await start(page)
 await nav(page,'Automation')
 await nav(page,'Create a rule')
 const dialog=page.getByRole('dialog'),when=dialog.getByLabel('When',{exact:true}),what=dialog.getByLabel('Do this')
 await page.getByPlaceholder('For example, Game time').fill('Back soon')
 await expect(when.locator('option')).not.toContainText(['The battery gets low']) // this sample PC has none
 await when.selectOption('away')
 await dialog.getByLabel(/^Minutes without/).fill('15')
 await what.selectOption('mic')
 await expect(dialog.getByRole('switch',{name:'Undo when I am back'})).toBeVisible()
 await what.selectOption('sleep')
 await expect(dialog.getByRole('switch')).toHaveCount(0)
 await what.selectOption('quiet')
 await nav(page,'Save rule')
 expect((await sent(page,'rule.save'))[0]).toMatchObject({when:'away',value:'15',do:'quiet',undo:true})
 await expect(page.getByText('After 15 minutes away, turn on quiet mode, then undo it when I am back')).toBeVisible()
 await nav(page,'Edit Back soon')
 await when.selectOption('device')
 await dialog.getByLabel('Device name contains').fill('Dock')
 await expect(what.locator('option[value=open]')).toHaveCount(0) // nothing in the Game hub yet
 await what.selectOption('layout')
 await nav(page,'Save rule')
 expect((await sent(page,'rule.save'))[1]).toMatchObject({when:'device',value:'Dock',do:'layout',target:'l1'})
 await expect(page.getByText('When “Dock” connects, restore the Work layout')).toBeVisible()
 // Sleeping at every start is not offered.
 await nav(page,'Edit Back soon')
 await what.selectOption('sleep');await when.selectOption('start')
 await expect(what).toHaveValue('quiet')
 await expect(what.locator('option[value=sleep]')).toHaveCount(0)
 expect(errors).toEqual([])
})
