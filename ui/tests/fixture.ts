import {expect,type Page} from '@playwright/test'

// The presentation fixture is test-only. It never ships with the native release.
// Native data, storage and timer handling are tested in the Windows and Core checks.
export async function start(page: Page, hash='') {
 const errors:string[]=[]
 page.on('pageerror',err=>errors.push(err.message))
 await page.addInitScript(()=>{
   let notify:(message:{data:unknown})=>void
   function send(type:string,data:unknown){notify({data:{type,data}})}
   const now=new Date()
   const today=new Date(now);today.setHours(15,30,0,0)
   if(today<now)today.setDate(today.getDate()+1)
   const later=new Date(today);later.setHours(18,0,0,0)
   const machine={computer:'Studio PC',os:'Windows 11',cpu:'Intel Core i7-14700K',threads:28,gpus:['NVIDIA GeForce RTX 4070'],
     disks:[{root:'C:\\',name:'System',total:1000e9,free:400e9,type:'Fixed',format:'NTFS'}],plans:[{id:'one',name:'Balanced',current:true},{id:'two',name:'High performance'}]}
   function sampleTasks(){
     const task=(id:string,title:string,change={})=>({id,title,note:'',due:null,planned:null,important:false,list:'',steps:[],repeat:'none',monthDay:null,done:null,next:null,...change})
     return [task('k1','Return library books',{due:'2026-09-07',list:'Errands'}),
       task('k2','Pay rent',{due:'2026-09-09',important:true,list:'Home',repeat:'monthly',monthDay:9}),
       task('k3','Prepare the team presentation',{due:'2026-09-09',list:'Work',note:'Keep it under ten minutes.',steps:[{id:'a',text:'Collect the numbers',done:true},{id:'b',text:'Draft the slides',done:false},{id:'c',text:'Practice once',done:false}]}),
       task('k4','Choose a birthday present',{planned:'2026-09-09',list:'Family'}),
       task('k5','Call the dentist',{due:'2026-09-10'}),
       task('k6','Water the plants',{due:'2026-09-11',list:'Home',repeat:'weekly'}),
       task('k7','Book train tickets for the autumn trip and compare the prices of the early and the late connection',{due:'2026-09-24',list:'Family',important:true}),
       task('k8','Sort old photos',{list:'Home'}),
       task('k9','Renew the passport',{due:'2026-09-08',done:'2026-09-08T10:00:00Z',list:'Errands'})]
   }
   function sampleHabits(){
     const day=(back:number)=>{const d=new Date(2026,8,9-back);return [d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-')}
     const log=(goal:number,from:number,gap:number)=>Object.fromEntries(Array.from({length:120-from},(_,i)=>i+from).filter(i=>i%gap||!i).map(i=>[day(i),goal>1&&i%5===0?Math.ceil(goal/2):goal]))
     const plans=(target:number,days=[0,1,2,3,4,5,6])=>[{from:day(115),days,target}]
     return [{id:'h1',name:'Drink water',icon:'water',accent:'blue',plans:plans(8),log:{...log(8,1,17),[day(0)]:3},nudge:'18:00',archived:false},
       {id:'h2',name:'Read a few pages',icon:'book',accent:'iris',plans:plans(1),log:log(1,0,13),nudge:null,archived:false},
       {id:'h3',name:'Evening walk',icon:'walk',accent:'aqua',plans:plans(1,[1,3,5]),log:log(1,1,4),nudge:null,archived:false},
       {id:'h4',name:'Practice guitar',icon:'music',accent:'peach',plans:plans(1),log:log(1,2,3),nudge:null,archived:true}]
   }
   function sampleClocks(){
     const at=(minutes:number)=>new Date(+new Date(2026,8,9,14,21)+minutes*60000).toISOString()
     return {timers:[{id:'t1',name:'Tea',seconds:600,remaining:600,end:at(7),repeat:false,finished:null},{id:'t2',name:'Stretch',seconds:3600,remaining:3600,end:at(65),repeat:true,finished:null},{id:'t3',name:'Pasta',seconds:540,remaining:200,end:null,repeat:false,finished:null},{id:'t4',name:'',seconds:300,remaining:300,end:null,repeat:false,finished:at(-12)}],
       cities:['London','Tokyo','New York'],watch:{since:null,before:204380,laps:[61200,118900,204380]}}
   }
   function sampleBills(){
     const bill=(id:string,name:string,amount:number,repeat:string,next:string|null,category:string,accent:string,more:object={})=>({id,name,amount,currency:'EUR',repeat,next,day:next?+next.slice(8):1,category,accent,note:'',trial:null,remind:null,auto:true,paused:false,history:[],...more})
     const paid=(amount:number,...days:string[])=>({history:days.map(due=>({due,on:due,amount,currency:'EUR',skipped:false}))})
     return {currency:'EUR',items:[bill('b1','Rent',890,'monthly','2026-10-01','home','peach',{auto:false,...paid(890,'2026-08-01','2026-09-01')}),bill('b2','Music streaming',10.99,'monthly','2026-09-12','entertainment','pink',paid(10.99,'2026-07-12','2026-08-12')),
       bill('b3','Photo editor',7.5,'monthly','2026-09-14','software','iris',{trial:'2026-09-13',remind:3}),bill('b4','Swimming class',14,'weekly','2026-09-10','health','aqua',paid(14,'2026-08-27','2026-09-03')),bill('b5','Water',61.2,'quarterly','2026-09-07','utilities','blue',{auto:false}),
       bill('b6','Car insurance for the small red one with a rather long name',412,'yearly','2027-02-28','insurance','aqua',{day:28}),bill('b7','Magazine from abroad',1200,'monthly','2026-09-30','learning','iris',{currency:'JPY'}),bill('b8','Language course',19,'monthly','2026-09-20','learning','iris',{paused:true}),bill('b9','New passport',70,'once',null,'other','iris',paid(70,'2026-09-02'))]}
   }
   function billView(data:any,book:any){
     const day=(d:number)=>data.year+'-'+String(data.month).padStart(2,'0')+'-'+String(d).padStart(2,'0'),one=(id:string,d:number,state:string,amount:number,currency='EUR')=>({id,date:day(d),state,amount,currency})
     return {today:'2026-09-09',currencies:['EUR','JPY','KWD','USD'],currency:book.currency||'EUR',days:[one('b1',1,'paid',890),one('b9',2,'paid',70),one('b4',3,'paid',14),one('b5',7,'late',61.2),one('b4',10,'due',14),one('b2',12,'due',10.99),one('b3',14,'due',7.5),one('b4',17,'due',14),one('b4',24,'due',14),one('b7',30,'due',1200,'JPY')],
       totals:book.items.length?[{currency:'EUR',month:1095.69,paid:974,left:121.69,late:0,perMonth:1023.89,perYear:12286.68,categories:[{category:'home',amount:890},{category:'health',amount:60.67},{category:'insurance',amount:34.33},{category:'utilities',amount:20.4},{category:'entertainment',amount:10.99},{category:'software',amount:7.5}]},{currency:'JPY',month:1200,paid:0,left:1200,late:0,perMonth:1200,perYear:14400,categories:[{category:'learning',amount:1200}]}]:[]}
   }
   const workspace:any={
     settings:{theme:'dark',accent:'iris',hotkey:false,deviceAlerts:true,closeToTray:true,banners:true,quiet:false,use24Hour:false,reducedMotion:true,focusMinutes:25,breakMinutes:5,clipboardHistory:true,clipboardImages:false,hotkeys:[]},
     reminders:[{id:'1',title:'Review game clips',due:today.toISOString(),repeat:'none',done:false,fired:false},{id:'2',title:'Back up project files',due:later.toISOString(),repeat:'daily',done:false,fired:false}],
     layouts:[{id:'l1',name:'Work',saved:now.toISOString(),windows:[{app:'editor',name:'Text editor',title:'Trip plan'},{app:'browser',name:'Browser',title:'News'},{app:'chat',name:'Chat',title:'Team'}]}],
     recorder:{fps:30,quality:'normal',pointer:true,sound:true,mic:false},
     bills:sampleBills(),habits:sampleHabits(),tasks:{items:sampleTasks()},clocks:sampleClocks(),
     snippets:[{id:'s1',name:'Meeting follow-up',text:'Hello,\n\nthank you for the call on {date}. Here is a short summary of what we agreed.',group:'Work',pinned:true},{id:'s2',name:'Support reply',text:'Hi {clipboard}, we are looking into it and will write back soon.',group:'Work',pinned:false},{id:'s3',name:'Home address',text:'12 Example Street\nSampletown',group:'',pinned:false}],
     tidy:{suggest:false,most:50,rules:[{id:'t1',when:'name',value:'invoice',to:'Invoices',folder:null,enabled:true},{id:'t2',when:'ending',value:'jpg, png',to:'',folder:'E:\\Photos\\Unsorted',enabled:true},{id:'t3',when:'older',value:'90',to:'Old files',folder:null,enabled:false}]},
     rules:[],colors:['#AF52DE','#34C759'],notes:[],pins:[],shortcuts:[],sessions:[],alerts:[],active:null,clock:null,
     presets:[{id:'play',name:'Gaming',color:'iris',scheme:'two',volume:65,micMute:null,quiet:true,keepAwake:true},
       {id:'deep',name:'Deep work',color:'aqua',scheme:null,volume:null,micMute:true,quiet:true,keepAwake:false},
       {id:'night',name:'Late night',color:'peach',scheme:null,volume:15,micMute:true,quiet:null,keepAwake:false}]
   }
   ;(window as any).testWorkspace=workspace
   const audio={
     devices:[{id:'headset',name:'Wireless headphones',primary:true,input:false,volume:64,muted:false},
       {id:'speakers',name:'Desktop speakers',primary:false,input:false,volume:45,muted:false},
       {id:'mic',name:'USB microphone',primary:true,input:true,volume:82,muted:false}],
     sessions:[{id:'m',name:'Music',active:true,volume:72,muted:false},{id:'s',name:'System sounds',active:false,volume:45,muted:false}]
   }
   const calls:unknown[]=[]
   const win=window as any
   win.calls=calls
   win.fail={}
   // A test can prepare answers before start(): a value, or a function that gets the data.
   win.replies=win.replies||{}
   win.send=send
   win.chrome=win.chrome||{}
   win.chrome.webview={
     addEventListener(_key:string,cb:typeof notify){notify=cb},
     postMessageWithAdditionalObjects(message:any,objects:ArrayLike<unknown>){win.dropped=[...objects as any].map((f:any)=>f.name);this.postMessage(message)},
     postMessage({id,command,data}:any){
       calls.push({command,data})
       let result=null
       if(win.fail[command]){notify({data:{type:'reply',id,error:win.fail[command]}} as any);return}
       if(command in win.replies){const r=win.replies[command];notify({data:{type:'reply',id,result:typeof r==='function'?r(data,workspace,send):r}} as any);return}
       switch(command){
         case 'init':
          send('state',workspace);send('info',machine);send('runtime',{awake:false,startup:false,version:'0.1.0',packaged:false})
          send('audio',audio)
          send('clips',[{id:'c1',text:'https://example.com/a-long-link',length:31,at:now.toISOString(),pinned:false,app:'Browser'},{id:'c2',text:'#34C759',length:7,at:now.toISOString(),pinned:true,app:null}])
          send('media',(win.withMedia||location.hash)?{app:'Player',title:'Evening drive',artist:'Sample artist',playing:true,canNext:true,canPrevious:false,position:61,duration:200,art:null}:null)
          send('devices',Array.from({length:60},(_,i)=>({id:'dev-'+i,name:i%2?'Display '+i:'USB audio '+i,group:i%2?'Displays':'Audio',driver:'2.0.1',className:'AudioEndpoint',maker:'Example',problem:i===7?39:0})))
          send('processes',[{name:'Audio player',instances:2,cpu:1.5,memory:400e6}])
          for(let i=0;i<32;i++){
            const seq=[18,25,27,19,23,20,45,56,52,42,38,44,35,39,30,22,32,28,44,42,52,49,32,39,35,40,47,38,39,34,29,32]
            const m=[13,14,13,16,17,17,15,16]
            send('sample',{cpu:seq[i],gpu:seq[(i+7)%32]*.9,ram:34359738368,available:m[i%8]*1073741824,
             uplink:120,down:seq[(i+14)%32]*260000,up:2400000,uptime:5000,scheme:'one',battery:null,plugged:true,
             adapters:[{name:'Ethernet',description:'Wired adapter',kind:'Ethernet',speed:1000000000,addresses:['192.0.2.1'],dns:[],gateway:null,sent:4555124,received:8123345}],
             at:new Date(now.getTime()-(31-i)*1500).toISOString()})
          }
          break
         case 'display.list':result=[{id:'d1',name:'Studio display',primary:true,current:{width:2560,height:1440,hz:144},brightness:60,modes:[{width:2560,height:1440,hz:144},{width:2560,height:1440,hz:60},{width:1920,height:1080,hz:60}]},{id:'d2',name:'Side display',primary:false,current:{width:1920,height:1080,hz:60},brightness:null,modes:[{width:1920,height:1080,hz:60}]}];break
         case 'display.mode':result=15;break
         case 'apps.list':result=[{id:'calc',name:'Calculator'},{id:'paint',name:'Paint'}];break
         case 'apps.running':result=['steam','game'];break
         case 'care.scan':result=[{key:'temp',name:'Temporary files',detail:'Old files',bytes:2e9,files:300},{key:'crash',name:'Crash dumps',detail:'Dumps',bytes:0,files:0},{key:'bin',name:'Recycle Bin',detail:'Deleted files',bytes:5e8,files:4}];break
         case 'care.clean':result={bytes:2e9,files:300};break
         case 'care.health':result=[{name:'Example SSD',kind:'NVMe SSD',health:'Healthy',size:1e12}];break
         case 'care.startup':case 'care.startup.set':result=[{id:'user|Run|Chat',name:'Chat',command:'chat.exe',enabled:data.value??true,editable:true,source:'Your account'},{id:'pc|Run|Driver',name:'Driver',command:'driver.exe',enabled:true,editable:false,source:'All users'}];break
         case 'care.large':result=[{path:'C:\\Users\\Me\\Videos\\clip.mp4',size:4e9,modified:now.toISOString()}];break
         case 'care.recycle':result=[];break
         case 'care.installed':result=[{name:'Editor',version:'1.0',publisher:'Example',size:3e8,installed:''},{name:'Big game',version:'2.0',publisher:'Studio',size:9e10,installed:''}];break
         case 'wins.list':result={undo:true,screens:[{id:'s1',name:'Screen 1',primary:true,bounds:{x:0,y:0,width:2560,height:1440},work:{x:0,y:0,width:2560,height:1392}},{id:'s2',name:'Screen 2',primary:false,bounds:{x:2560,y:180,width:1920,height:1080},work:{x:2560,y:180,width:1920,height:1032}}],
          windows:[{id:'11',app:'editor',name:'Text editor',title:'Trip plan - Text editor',icon:'',screen:'s1',state:'normal',top:false,admin:false,bounds:{x:80,y:90,width:1200,height:1000}},
           {id:'12',app:'browser',name:'Browser',title:'A very long page title about gardening in small spaces with many useful tips - Browser',icon:'',screen:'s1',state:'normal',top:true,admin:false,bounds:{x:1100,y:240,width:1300,height:1000}},
           {id:'13',app:'music',name:'Music player',title:'音楽 - Music player',icon:'',screen:'s2',state:'max',top:false,admin:false,bounds:{x:2560,y:180,width:1920,height:1032}},
           {id:'14',app:'monitor',name:'System monitor',title:'System monitor',icon:'',screen:'s1',state:'min',top:false,admin:true,bounds:{x:300,y:300,width:900,height:700}}]};break
         case 'shots.list':result={items:[2,5,29,31].map((h,i)=>({name:'Capture 2026-09-0'+(h<24?9:8)+' 10-00-00-00'+i+(i===1?' edited':'')+'.png',at:new Date(now.getTime()-h*36e5).toISOString(),size:4e5*(i+1),online:i===3,width:1920,height:1080})),total:4,pins:0};break
         case 'storage.state':case 'storage.open':{
          const GB=1024**3,item=(id:string,name:string,size:number,kind:string,files:number,inside:any[]=[],locked:string|null=null)=>({id,name,folder:files>1,bytes:size*GB,files,kind,modified:files>1?null:'2026-08-20T10:00:00Z',locked,inside:inside.map(([name,size,kind,folder=true])=>({name,folder,bytes:size*GB,kind}))})
          const items=[item('v','Videos',182,'video',412,[['Holiday films',94,'video'],['Recordings',61,'video'],['Old camera.mov',18,'video',false],['Clips',9,'video']]),item('g','Games',148,'apps',61240,[['Space trip',78,'apps'],['Puzzle island',41,'apps'],['Farm days',22,'apps']]),
           item('w','Windows',38,'apps',164200,[['WinSxS',14,'apps'],['System32',11,'apps'],['Installer',6,'apps']],'It belongs to Windows, your apps or Deskori, so it stays.'),item('p','Pictures',64,'pictures',18420,[['2025',29,'pictures'],['2024',21,'pictures'],['Scans',8,'documents']]),
           item('m','Music',31,'music',5210,[['Albums',24,'music'],['Mixes.flac',5,'music',false]]),item('b','Backup of the old laptop.zip',26,'archives',1),item('d','Documents',19,'documents',8100,[['Work',11,'documents'],['書類',5,'documents']]),item('t','Team recording.mp4',12,'video',1),item('x','machine.img',9,'other',1),item('s','Letters',.4,'documents',900)]
          const shown={path:'C:\\',at:'2026-09-09T12:10:00Z',folders:48210,denied:14,links:62,online:230,used:560*GB,bin:true,growth:{at:'2026-09-01T09:00:00Z',before:501*GB,after:534.4*GB,grew:[{name:'Games',before:112*GB,after:148*GB},{name:'Videos',before:174*GB,after:182*GB}],shrank:[{name:'Music',before:41.6*GB,after:31*GB}]},
           view:{id:'root',name:'C:\\',path:'C:\\',crumbs:[{id:'root',name:'C:\\'}],bytes:534.4*GB,files:258800,kinds:{video:196*GB,pictures:61*GB,music:31*GB,documents:27*GB,apps:182*GB,archives:26*GB,other:11.4*GB},items:items.sort((a,b)=>b.bytes-a.bytes),rest:5*GB,restFiles:2100}} as any
          if(data.id&&data.id!=='root'){const at=items.find(i=>i.id===data.id)!
           shown.view={...shown.view,id:at.id,name:at.name,path:'C:\\'+at.name,crumbs:[...shown.view.crumbs,{id:at.id,name:at.name}],bytes:at.bytes,files:at.files,items:at.inside.map((p:any,i:number)=>({...p,id:at.id+i,files:p.folder?120:1,modified:null,locked:at.locked,inside:[]})),rest:0,restFiles:0}}
          result=command==='storage.open'?shown:{drives:machine.disks,folder:'D:\\Photo library',busy:null,progress:null,shown}
          break}
         case 'recorder.sources':result={supported:true,screens:[{id:'s1',name:'Screen 1',primary:true,width:2560,height:1440},{id:'s2',name:'Screen 2',primary:false,width:1920,height:1080}],windows:[{id:'11',name:'Text editor',title:'Trip plan - Text editor'},{id:'12',name:'Browser',title:'A very long page title about gardening in small spaces with many useful tips - Browser'}]};break
         case 'recorder.list':result={total:6,leftovers:1,items:[
          {name:'Garden tour with a rather long name that goes on.mp4',at:new Date(now.getTime()-2*36e5).toISOString(),size:4.2e7,online:false,video:true,seconds:94.4,width:1920,height:1080,sound:true},
          {name:'Voice memo 2026-09-09 11-05-12.m4a',at:new Date(now.getTime()-3*36e5).toISOString(),size:1.9e6,online:false,video:false,seconds:73,width:0,height:0,sound:true},
          {name:'Recording 2026-09-08 16-40-02.mp4',at:new Date(now.getTime()-22*36e5).toISOString(),size:9.1e8,online:false,video:true,seconds:3845,width:2560,height:1440,sound:false},
          {name:'Ideas for spring.m4a',at:new Date(now.getTime()-30*36e5).toISOString(),size:7.7e6,online:false,video:false,seconds:412,width:0,height:0,sound:true},
          {name:'Recording 2026-09-06 09-12-44.mp4',at:new Date(now.getTime()-77*36e5).toISOString(),size:3.3e7,online:true,video:true,seconds:null,width:0,height:0,sound:false},
          {name:'Broken.mp4',at:new Date(now.getTime()-99*36e5).toISOString(),size:2e3,online:false,video:true,seconds:null,width:0,height:0,sound:false}]};break
         case 'recorder.wave':result=Array.from({length:64},(_,i)=>Math.round(20+60*Math.abs(Math.sin(i*1.7)*Math.cos(i/9))));break
         case 'files.state':result={busy:null,renames:3,undo:{count:4,at:now.toISOString(),from:'Hike 01.jpg',to:'IMG_2041.jpg'},pictures:[{id:'p1',name:'Lake.png',folder:'C:\\Pictures\\Trip',size:8e6},{id:'p2',name:'Forest.heic',folder:'C:\\Pictures\\Trip',size:3e6}],check:{id:'k',name:'setup.iso',folder:'C:\\Downloads',size:5e9},formats:['jpeg','png'],folder:'C:\\Pictures',scan:null,converted:false};break
         case 'files.rename.plan':result={plan:'plan1',rows:[['r1','IMG_1.jpg'],['r2','IMG_2.jpg'],['r3','Notes.txt']].map(([id,from])=>({id,folder:'C:\\Pictures\\Trip',from,to:data.rules.before+from,problem:data.rules.before.includes('?')?'Windows does not allow ? in a name.':null}))};break
         case 'tidy.state':result={busy:null,undo:{count:12,at:now.toISOString(),folder:'C:\\Users\\Me\\Downloads'},folder:null,shelf:[{id:'s1',name:'Trip plan.pdf',folder:'C:\\Documents\\Trip',size:2e6},{id:'s2',name:'Lake at sunrise with a rather long name that has to be cut off somewhere near the end of the row.jpg',folder:'E:\\Photos\\Unsorted',size:8e6},{id:'s3',name:'Old draft.docx',folder:'C:\\Documents',size:-1}]};break
         case 'tidy.plan':{
          const names:[string,string,number,(string|null)?,(string|null)?][]=[['Lake.jpg','Pictures',4e6],['Forest.png','Pictures',8e6,'Forest (2).png'],['写真.heic','Pictures',3e6],['Clip.mp4','Videos',9e8],['Invoice March.pdf','Documents',3e5],['Notes.txt','Documents',900],['Report.docx','Documents',4e5],['Photos.zip','Archives',2e9],['setup.exe','Apps and installers',8e7],['data.xyz','Other',1e4],['Long.txt','Documents',10,null,'The name and its folder path are too long together.']]
          const folders=[...new Set(names.map(n=>n[1]))]
          result={plan:'p1',folder:'C:\\Users\\Me\\'+(data.place==='desktop'?'Desktop':'Downloads'),desktop:data.place==='desktop',app:false,stay:0,left:{folders:3,hidden:2,unfinished:1,busy:1,shortcuts:0,online:0,links:0,more:0},folders:folders.map(name=>({name,inside:true})),
           rows:names.map(([name,to,size,as,problem],id)=>({id,name,to:folders.indexOf(to),as:as??null,size,modified:now.toISOString(),problem:problem??null}))}
          break}
         case 'bills.view':result=billView(data,workspace.bills);break
         case 'capture.text':result='Room 204';break
        case 'rule.save':workspace.rules=[{...data,id:'r1'}];send('state',{...workspace});break
         case 'rule.toggle':workspace.rules=workspace.rules.map((r:any)=>({...r,enabled:!r.enabled}));send('state',{...workspace});break
         case 'settings':workspace.settings=data;send('state',{...workspace});break
         case 'trends.get':{
          const week=data.range==='week',step=week?3600000:300000,count=week?168:288
          const points=Array.from({length:count},(_,i)=>({at:new Date(Date.now()-(count-i)*step).toISOString(),cpu:22+14*Math.sin(i/9)+9*Math.sin(i/2.3),gpu:i%5?18+12*Math.sin(i/14):null,ram:52+9*Math.sin(i/40),samples:5})).filter((_,i)=>i<count*.3||i>count*.52)
          result={points,days:Array.from({length:12},(_,i)=>{const d=new Date(Date.now()-(11-i)*86400000);return {day:d.toISOString().slice(0,10),down:(1+i*7%5)*1.4e9,up:(1+i*3%4)*2e8}})}
          break}
         case 'usage.get':case 'usage.app':{
          const row=(id:string,name:string,kind:string,limit:number,seconds:number)=>({id,name,kind,limit,seconds}),key=(back:number)=>{const d=new Date();d.setDate(d.getDate()-back);return d.getFullYear()+'-'+String(d.getMonth()+1).padStart(2,'0')+'-'+String(d.getDate()).padStart(2,'0')}
          const rows=[row('editor','Text editor','work',0,7260),row('browser','Browser','other',0,4980),row('chat','Chat','social',30,1980),row('player','Video player with quite a long name','video',60,1500),row('music','音楽プレーヤー','other',0,840),row('notes','Notes','work',0,42)]
          const daily=(count:number)=>Array.from({length:count},(_,i)=>({day:key(count-1-i),seconds:i%6===4?0:3600*(2+i*5%7)*.8}))
          if(command==='usage.app'){result={app:{...rows.find(r=>r.id===data.id)??rows[0],seconds:260000},today:1980,days:daily(30).map(d=>({...d,seconds:d.seconds/4}))};break}
          result={on:true,until:null,blocked:false,breaks:true,every:50,eyes:false,first:key(60),today:key(0),shown:data.day||key(0),skipped:[{id:'bank',name:'Budget planner'}],
           day:data.range==='week'?null:{day:data.day||key(0),seconds:rows.reduce((a,r)=>a+r.seconds,0),hours:[0,0,0,0,0,0,0,300,2400,3300,3480,1500,600,2700,2322,0,0,0,0,0,0,0,0,0],rows},
           week:data.range==='week'?{days:daily(7),average:14200,change:-12,rows:rows.map(r=>({...r,seconds:r.seconds*5}))}:null};break}
         case 'inbox.read':result={status:'ask',items:[]};break
         case 'steam.list':result=[{appId:42,name:'Demo game'}];break
         case 'timer':
          if(data.action==='start') workspace.clock={mode:data.mode,seconds:data.minutes*60,remaining:data.minutes*60,end:new Date(Date.now()+data.minutes*60000).toISOString()}
          if(data.action==='pause') workspace.clock={...workspace.clock,end:null}
          if(data.action==='resume') workspace.clock={...workspace.clock,end:new Date(Date.now()+workspace.clock.remaining*1000).toISOString()}
          if(data.action==='stop') workspace.clock=null
          send('state',{...workspace});break
         case 'device.pin':
          workspace.pins=workspace.pins.includes(data.id)?[]:[data.id];send('state',{...workspace});break
         case 'note.save':
          workspace.notes=[{...data,id:'note',updated:now.toISOString()}];send('state',{...workspace});break
         case 'reminder.save':
          workspace.reminders=[{...data,id:'3',done:false},...workspace.reminders];send('state',{...workspace});break
       }
       notify({data:{type:'reply',id,result}})
     }
   }
 })
 await page.clock.setFixedTime(new Date(2026, 8, 9, 14, 21, 0))
 await page.goto('/'+hash)
 await expect(hash?page.locator('.trayView'):page.getByRole('heading',{name:'Overview'})).toBeVisible()
 return errors
}
export const nav=(page:Page,name:string)=>page.getByRole('button',{name,exact:true}).first().click()
export const sent=(page:Page,cmd:string)=>page.evaluate(name=>(window as any).calls.filter((c:any)=>c.command===name).map((c:any)=>c.data),cmd)
