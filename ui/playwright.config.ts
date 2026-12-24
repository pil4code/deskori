import {defineConfig} from '@playwright/test'
const port=Number(process.env.DESKORI_PORT||49173)
export default defineConfig({
  testDir:'./tests', retries:0,
  // GitHub's machine is several times slower, above all when it encodes pictures. Nothing is tried twice.
  timeout:process.env.CI?90000:25000, expect:{timeout:process.env.CI?20000:5000}, workers:4, fullyParallel:true,
  reporter:'list', outputDir:'../artifacts/ui-results',
  use:{baseURL:'http://127.0.0.1:'+port, channel:'msedge',headless:true,
    viewport:{width:1340,height:875},colorScheme:'dark',locale:'en-US',screenshot:'only-on-failure'},
  webServer:{command:'npm run preview -- --host 127.0.0.1 --port '+port+' --strictPort',url:'http://127.0.0.1:'+port,reuseExistingServer:false}
})
