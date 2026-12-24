import {defineConfig} from '@playwright/test'
export default defineConfig({
  testDir:'./tests', timeout:25000, retries:0, workers:4, fullyParallel:true,
  reporter:'list', outputDir:'../artifacts/ui-results',
  use:{baseURL:'http://127.0.0.1:49173', channel:'msedge',headless:true,
    viewport:{width:1340,height:875},colorScheme:'dark',locale:'en-US',screenshot:'only-on-failure'},
  webServer:{command:'npm run preview -- --host 127.0.0.1 --port 49173 --strictPort',url:'http://127.0.0.1:49173',reuseExistingServer:false}
})
