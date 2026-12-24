import {test,expect,type Page} from '@playwright/test'
import {count,formatJson,looksTurkish,readingTime,whole,work,works} from '../src/textwork'
import {below,kinds,letters,numberBetween,password,passwordBits,phrase,phraseBits,strength,uuid} from '../src/secrets'
import {capacity,encode,outline,penalty,protect,wifiText,type Level} from '../src/qr'
import {words} from '../src/words'
import {formats,read} from './qrReader'
import {nav,sent,start} from './fixture'

const each=(id:string,cases:[string,string][],turkish?:boolean)=>{for(const [text,result] of cases)expect(work(id,text,turkish),id+': '+text).toBe(result)}

test('letter changes work for Turkish, German and emoji',()=>{
 each('upper',[['istanbul',"ISTANBUL"],['ığdır ili','IĞDIR İLİ'],['straße','STRASSE'],['naïve 👋🏽 café','NAÏVE 👋🏽 CAFÉ'],['ὀδυσσεύς','ὈΔΥΣΣΕΎΣ']])
 each('upper',[['istanbul','İSTANBUL']],true)
 each('lower',[['İSTANBUL ILIK','istanbul ılık'],['TITLE','title'],['ΟΔΟΣ','οδος']])
 each('title',[["don't stop, o’clock",'Don\'t Stop, O’clock'],['THE BIG hOUSE','The Big House'],['ılık istanbul','Ilık İstanbul'],['ßa über-alles','Ssa Über-Alles'],['3d 👨‍👩‍👧 family','3d 👨‍👩‍👧 Family'],['e\u0301cole','E\u0301cole']])
 each('sentence',[['HELLO THERE. HOW ARE YOU? "FINE!" SHE SAID','Hello there. How are you? "Fine!" She said'],['first line\nsecond line','First line\nSecond line'],['version 3.5 of example.com is out... ok','Version 3.5 of example.com is out... Ok'],['12 apples. more','12 apples. More'],['ıspanak. iyi','Ispanak. İyi']])
 expect(looksTurkish('istanbul')).toBe(false)
 expect(looksTurkish('Işık')).toBe(true)
})
test('names for code keep every word and leave empty lines alone',()=>{
 each('camel',[['Hello big world','helloBigWorld'],['my-file_name','myFileName'],['XMLHttpRequest','xmlHttpRequest'],['version2Beta 3','version2Beta3'],['größe ändern','größeÄndern'],['one two\n\nthree four','oneTwo\n\nthreeFour']])
 each('snake',[['Hello big world','hello_big_world'],['getHTTPResponse','get_http_response'],["don't panic",'dont_panic'],['İki Kelime','iki_kelime'],['👋','👋'],['smile 😀 now','smile_now']])
 each('kebab',[['Hello, World!','hello-world'],['snake_case_name','snake-case-name'],['日本 語','日本-語']])
})
test('line tools keep the line break at the end',()=>{
 each('trim',[['  a \t b  \n\n c ','a b\n\nc']])
 each('empty',[['a\n\n  \nb\n','a\nb\n']])
 each('unique',[['b\na\nb\nA\n','b\na\nA\n'],['caf\u00e9\ncafe\u0301','caf\u00e9'],['a\r\nb\r\na','a\nb']])
 each('sort',[['item 10\nitem 9\nÄpfel\nZebra\napple\n','Äpfel\napple\nitem 9\nitem 10\nZebra\n']])
 each('sort',[['ılık\niyi\nhalı\nçay\ncam','cam\nçay\nhalı\nılık\niyi']],true)
 each('reverse',[['1\n2\n3\n','3\n2\n1\n']])
 each('number',[['a\nb','1. a\n2. b']])
})
test('JSON keeps numbers as typed and explains problems',()=>{
 expect(work('pretty','{"a":[1,2.50,{}],"big":12345678901234567890,"b":[],"t":"ü\\n👋"}')).toBe('{\n  "a": [\n    1,\n    2.50,\n    {}\n  ],\n  "big": 12345678901234567890,\n  "b": [],\n  "t": "ü\\n👋"\n}')
 expect(work('minify',' { "a" : [ 1 , true , null ] , "b" : " x  y " } ')).toBe('{"a":[1,true,null],"b":" x  y "}')
 expect(formatJson('\ufeff[1]',0)).toBe('[1]')
 const wrong:[string,string][]=[['{"a":1,}','Remove the comma before } (line 1, position 7)'],['[1,2,\n]','Remove the comma before ] (line 1, position 5)'],["{'a':1}",'Use straight double quotes: " (line 1, position 2)'],
   ['{a:1}','Put double quotes around a (line 1, position 2)'],['{"a" 1}','A colon is missing after the name (line 1, position 6)'],['[1 2]','A comma is missing before this (line 1, position 4)'],['{"a":[1}','Expected ] but found } (line 1, position 8)'],
   ['[1,\n 2','A closing ] is missing at the end (line 2, position 3)'],['["a','This text has no closing quote (line 1, position 2)'],['[True]','Write true in small letters (line 1, position 2)'],['[None]','Write null instead of None (line 1, position 2)'],
   ['[01]','This number is not written the way JSON needs it (line 1, position 2)'],['{} x','There is extra text after the end (line 1, position 4)'],['[1] // note','There is extra text after the end (line 1, position 5)'],['["👋", oops]','Put double quotes around oops (line 1, position 7)'],
   ['','There is no text yet (line 1, position 1)'],['{"a":}','“}” does not belong here (line 1, position 6)'],['{"a":','Something is missing at the end (line 1, position 6)'],['["\\x"]','After a backslash only " \\ / b f n r t or u and 4 digits can follow (line 1, position 3)']]
 for(const [text,message] of wrong)expect(()=>formatJson(text,2),text).toThrow(message)
 // The browser's own reader is the judge for thousands of broken and whole texts.
 const pieces=['{','}','[',']',',',':','"a"','"\\u00e9"','1','-0','1.5e3','.5','01','-','true','null','nul',' ','\n','""','"\\q"','\t','1.','+1','"\u0001"']
 let seed=7,good=0
 const random=(n:number)=>{seed=(seed*1103515245+12345)%2147483648;return Math.floor(seed/2147483648*n)}
 const value=(depth:number):string=>{const k=random(depth>3?4:6);return k===4?'['+Array.from({length:random(4)},()=>value(depth+1)).join(' , ')+']':k===5?'{'+Array.from({length:random(4)},(_,i)=>'"k'+i+'" : '+value(depth+1)).join(',')+'}':['1','"x y"','false','-2.5E-7'][k]}
 for(let i=0;i<6000;i++){
   let text=i%3?value(0):Array.from({length:1+random(7)},()=>pieces[random(pieces.length)]).join('')
   if(i%3===2){const at=random(text.length+1);text=text.slice(0,at)+pieces[random(pieces.length)]+text.slice(at+random(2))}
   let real:unknown,valid=true,mine:string|null=null
   try{real=JSON.parse(text)}catch{valid=false}
   try{mine=formatJson(text,2)}catch(e){expect((e as Error).message,text).toMatch(/\(line \d+, position \d+\)$/)}
   expect(mine!==null,JSON.stringify(text)).toBe(valid)
   if(valid){good++;expect(JSON.parse(mine!)).toEqual(real);expect(JSON.parse(formatJson(text,0))).toEqual(real);if(!/-0|\\u|E|e3|1\.50/.test(text))expect(mine).toBe(JSON.stringify(real,null,2))}
 }
 expect(good).toBeGreaterThan(2000)
 expect(good).toBeLessThan(5900)
})
test('Base64 and URL text survive a round trip in any language',()=>{
 each('to64',[['Grüße 👋','R3LDvMOfZSDwn5GL']])
 each('from64',[['R3LDvMOfZSDwn5GL','Grüße 👋'],['R3LDvMOf\nZSDwn5GL','Grüße 👋'],['8J-Riw','👋']])
 each('toUrl',[['a b&c=ü👋+/','a%20b%26c%3D%C3%BC%F0%9F%91%8B%2B%2F']])
 each('fromUrl',[['a%20b%26c%3D%C3%BC%F0%9F%91%8B%2B%2F','a b&c=ü👋+/'],['a+b','a+b']])
 const long='İstanbul, Straße, 日本 👨‍👩‍👧 '.repeat(2000)
 expect(work('from64',work('to64',long))).toBe(long)
 expect(work('fromUrl',work('toUrl',long))).toBe(long)
 expect(work('toUrl','half \ud83d')).toBe('half%20%EF%BF%BD')
 expect(whole('ok 👋 \udc00')).toBe('ok 👋 \ufffd')
 expect(()=>work('from64','not base64!')).toThrow('This is not Base64 text.')
 expect(()=>work('from64','/9j/4AAQ')).toThrow('holds a file')
 expect(()=>work('from64','aABpAA==')).toThrow('holds a file') // copying would stop at the first zero
 expect(()=>work('fromUrl','100%')).toThrow('A % sign must be followed')
 expect(()=>work('fromUrl','%ff')).toThrow('do not form readable letters')
})
test('counts are what a person would count',()=>{
 expect(count('')).toEqual({characters:0,words:0,lines:0,seconds:0})
 expect(count('👨‍👩‍👧 e\u0301!')).toMatchObject({characters:4,words:1,lines:1})
 expect(count("Don't panic, it's 3.5 km.\nGrüße aus İzmir\n")).toMatchObject({words:8,lines:3})
 expect([0,20,65,3600,5400,3599].map(readingTime)).toEqual(['0 min','under 1 min','1 min','1 h 0 min','1 h 30 min','1 h 0 min'])
 for(const w of works.flatMap(g=>g.items))if(!['pretty','minify','number'].includes(w.id))expect(work(w.id,''),w.id).toBe('')
})

test('random choices are fair and passwords follow the options',()=>{
 const seen=Array<number>(7).fill(0)
 for(let i=0;i<70000;i++)seen[below(7)]++
 for(const n of seen)expect(Math.abs(n-10000)).toBeLessThan(600) // more than 6 standard deviations
 // Values from the uneven end of the range are thrown away, not folded back.
 const real=crypto.getRandomValues,queue=[2n**64n-1n,2n**64n-2n,12n]
 crypto.getRandomValues=((box:BigUint64Array)=>{box[0]=queue.shift()!;return box}) as typeof real
 try{expect(below(10)).toBe(2);expect(queue).toEqual([])}finally{crypto.getRandomValues=real}
 expect(()=>below(0)).toThrow();expect(()=>below(2**53)).toThrow()

 for(const use of [['lower'],['digits'],['lower','symbols'],kinds] as (typeof kinds)[])for(const clear of [true,false])for(const length of [4,8,40]){
   const allowed=use.map(k=>letters(k,clear))
   for(let i=0;i<60;i++){
     const text=password({length,use,clear})
     expect(text).toHaveLength(length)
     expect([...text].every(c=>allowed.some(a=>a.includes(c)))).toBe(true)
     expect(allowed.every(a=>[...text].some(c=>a.includes(c)))).toBe(true)
     if(clear)expect(text).not.toMatch(/[0Oo1lI]/)
   }
 }
 expect(()=>password({length:8,use:[],clear:true})).toThrow()
 // Small enough to count by hand: 4 characters with a small letter and a digit.
 expect(passwordBits({length:4,use:['digits'],clear:false})).toBeCloseTo(Math.log2(10000),9)
 expect(passwordBits({length:4,use:['lower','digits'],clear:false})).toBeCloseTo(Math.log2(36**4-26**4-10**4),9)
 expect(passwordBits({length:64,use:kinds,clear:false})).toBeCloseTo(64*Math.log2(76),1)
})
test('the word list is honest and strength is not flattered',()=>{
 expect(new Set(words).size).toBe(words.length)
 expect(words.length).toBeGreaterThanOrEqual(1024)
 expect(words.filter(w=>!/^[a-z]{3,10}$/.test(w))).toEqual([])
 for(let i=0;i<200;i++){
   const parts=phrase({count:5,separator:'-',capitals:true,number:true}).split('-')
   expect(parts).toHaveLength(6)
   expect(parts[5]).toMatch(/^[1-9]\d$/)
   for(const w of parts.slice(0,5))expect(words).toContain(w[0].toLowerCase()+w.slice(1))
 }
 expect(phraseBits({count:4,separator:'-',capitals:true,number:false})).toBeCloseTo(4*Math.log2(words.length),9)
 expect([20,49,60,75,110].map(b=>strength(b).label)).toEqual(['Weak','Weak','Fair','Strong','Very strong'])
 expect([20,49,60,75,90,200].map(b=>strength(b).time)).toEqual(['less than a second','5 minutes','7 days','about 600 years','millions of years','longer than the universe has existed'])
 for(let i=0;i<200;i++)expect(uuid()).toMatch(/^[\da-f]{8}-[\da-f]{4}-4[\da-f]{3}-[89ab][\da-f]{3}-[\da-f]{12}$/)
 const range=new Set(Array.from({length:500},()=>numberBetween(3,-2)))
 expect([...range].sort((a,b)=>a-b)).toEqual([-2,-1,0,1,2,3])
 expect(()=>numberBetween(1.5,3)).toThrow();expect(()=>numberBetween(NaN,3)).toThrow()
})

test('QR building blocks match published values',()=>{
 // Worked examples: "HELLO WORLD" and "01234567", both version 1-M.
 expect(protect([32,91,11,120,209,114,220,77,67,64,236,17,236,17,236,17],10)).toEqual([196,35,39,119,235,215,231,226,93,23])
 expect(protect([0x10,0x20,0x0c,0x56,0x61,0x80,0xec,0x11,0xec,0x11,0xec,0x11,0xec,0x11,0xec,0x11],10)).toEqual([0xa5,0x24,0xd4,0xc1,0xed,0x36,0xc7,0x87,0x2c,0x55])
 const published:Record<Level,string>={
  L:'17 32 53 78 106 134 154 192 230 271 321 367 425 458 520 586 644 718 792 858 929 1003 1091 1171 1273 1367 1465 1528 1628 1732 1840 1952 2068 2188 2303 2431 2563 2699 2809 2953',
  M:'14 26 42 62 84 106 122 152 180 213 251 287 331 362 412 450 504 560 624 666 711 779 857 911 997 1059 1125 1190 1264 1370 1452 1538 1628 1722 1809 1911 1989 2099 2213 2331',
  Q:'11 20 32 46 60 74 86 108 130 151 177 203 241 258 292 322 364 394 442 482 509 565 611 661 715 751 805 868 908 982 1030 1112 1168 1228 1283 1351 1423 1499 1579 1663',
  H:'7 14 24 34 44 58 64 84 98 119 137 155 177 194 220 250 280 310 338 382 403 439 461 511 535 593 625 658 698 742 790 842 898 958 983 1051 1093 1139 1219 1273'}
 for(const level of ['L','M','Q','H'] as Level[])expect(Array.from({length:40},(_,i)=>capacity(i+1,level)).join(' '),level).toBe(published[level])
 for(const level of ['L','M','Q','H'] as Level[])for(let mask=0;mask<8;mask++){
   const {rows}=encode('x',level,{mask,exact:true})
   expect([0,1,2,3,4,5,7,8].map(x=>rows[8][x]).join('')+[7,5,4,3,2,1,0].map(y=>rows[y][8]).join('')).toBe(formats[level][mask])
 }
 // Version numbers and small squares as printed in the standard, read from the drawn codes.
 const numbers='07C94 085BC 09A99 0A4D3 0BBF6 0C762 0D847 0E60D 0F928 10B78 1145D 12A17 13532 149A6 15683 168C9 177EC 18EC4 191E1 1AFAB 1B08E 1CC1A 1D33F 1ED75 1F250 209D5 216F0 228BA 2379F 24B0B 2542E 26A64 27541 28C69'.split(' ')
 numbers.forEach((number,i)=>{
   const {rows,size}=encode('x','L',{version:i+7,mask:0,exact:true}),bits=Array.from({length:18},(_,b)=>17-b)
   expect(parseInt(bits.map(b=>rows[Math.floor(b/3)][size-11+b%3]).join(''),2).toString(16).toUpperCase().padStart(5,'0')).toBe(number)
   expect(parseInt(bits.map(b=>rows[size-11+b%3][Math.floor(b/3)]).join(''),2).toString(16).toUpperCase().padStart(5,'0')).toBe(number)
 })
 for(const [version,places] of [[7,[22,38]],[14,[26,46,66]],[22,[26,50,74,98]],[32,[34,60,86,112,138]],[36,[24,50,76,102,128,154]],[40,[30,58,86,114,142,170]]] as [number,number[]][]){
   const {rows}=encode('x','L',{version,exact:true})
   for(const y of places)for(const x of places)expect([-2,-1,0,1,2].map(d=>rows[y+d].slice(x-2,x+3)),version+' '+x+' '+y).toEqual(['11111','10001','10101','10001','11111'])
 }
 // Every rule once: runs, blocks, corner look-alikes and balance.
 expect(penalty(Array.from({length:21},()=>Array<boolean>(21).fill(true)))).toBe(21*2*(3+16)+20*20*3+100)
 expect(penalty(Array.from({length:22},(_,y)=>Array.from({length:22},(_,x)=>(x+y)%2===0)))).toBe(0)
 const one=Array.from({length:21},(_,y)=>Array.from({length:21},(_,x)=>y===10&&'1011101'[x-7]==='1')),line=(n:number)=>n-2
 // One look-alike in an otherwise light grid, open on both sides.
 let blocks=0
 for(let y=1;y<21;y++)for(let x=1;x<21;x++)if(![one[y][x],one[y-1][x],one[y][x-1],one[y-1][x-1]].includes(true))blocks++
 const runs=20*line(21)+2*line(7)+16*line(21)+5*2*line(10)
 expect(penalty(one)).toBe(runs+blocks*3+40+90)
})
test('a separate reader gets the text back from every version, level and mask',()=>{
 test.setTimeout(60000)
 const sample='https://example.com/ü?q=İstanbul 👋 Straße 日本 ',bytes=(t:string)=>new TextEncoder().encode(t).length
 const fill=(length:number)=>{let text='';for(let i=0;;i++){const c=[...sample][i%[...sample].length];if(bytes(text+c)>length)break;text+=c}return text+'z'.repeat(length-bytes(text))}
 for(let version=1;version<=40;version++)for(const level of ['L','M','Q','H'] as Level[]){
   const most=capacity(version,level)
   for(const length of [most,most-1,most-2,Math.floor(most/2)]){ // full, no room for the end mark, and padded
     const text=fill(length),mask=(version+length)%8,code=encode(text,level,{version,mask,exact:true})
     expect(read(code.rows),`${version}-${level} ${length}`).toEqual({version,level,mask,text})
   }
   if(version<40){const code=encode(fill(most+1),level,{exact:true});expect(code.version).toBe(version+1)}
 }
 for(let mask=0;mask<8;mask++)for(const version of [1,2,7,14,21])expect(read(encode('Mask '+mask,'L',{version,mask,exact:true}).rows)).toMatchObject({version,mask,text:'Mask '+mask})
 for(const text of ['A','Hello','https://example.com/a-long-link?with=parts',wifiText({name:'Café; "Home"',password:'a:b,c\\d;e',security:'WPA',hidden:true})]){
   const code=encode(text,'M'),back=read(code.rows)
   expect(back).toMatchObject({text,mask:code.mask,level:code.level})
   // The chosen mask really is the best one.
   const scores=Array.from({length:8},(_,mask)=>penalty(encode(text,code.level,{mask,version:code.version,exact:true}).rows.map(r=>[...r].map(c=>c==='1'))))
   expect(scores[code.mask]).toBe(Math.min(...scores))
 }
 expect(encode('Hi','L').level).toBe('H') // extra protection for free
 // The reader itself notices damage.
 const {rows}=encode('Damage','M'),flip=(y:number,x:number)=>rows.map((r,i)=>i===y?r.slice(0,x)+(r[x]==='1'?'0':'1')+r.slice(x+1):r)
 for(const [y,x] of [[0,0],[6,10],[8,2],[12,12],[20,20],[20,9]])expect(()=>read(flip(y,x))).toThrow('QR reader')
 expect(()=>encode('x'.repeat(2332),'M')).toThrow('too long for this much protection')
 expect(()=>encode('x'.repeat(2954),'L')).toThrow('too long for a QR code')
 expect(wifiText({name:'Guest',password:'ignored',security:'nopass',hidden:false})).toBe('WIFI:T:nopass;S:Guest;;')
 expect(wifiText({name:'My;Net',password:'p:1',security:'WPA',hidden:true})).toBe('WIFI:T:WPA;S:My\\;Net;P:p\\:1;H:true;;')
 // Each of the five special characters gets exactly one backslash, and nothing else changes.
 expect(wifiText({name:'\\;,":',password:'ü !$&\'()=~',security:'WPA',hidden:false})).toBe('WIFI:T:WPA;S:\\\\\\;\\,\\"\\:;P:ü !$&\'()=~;;')
 expect(outline(['101','000','111'])).toBe('M0 0h1v1h-1zM2 0h1v1h-1zM0 2h3v1h-3z')
})

const tab=(page:Page,name:string)=>page.getByRole('group',{name:'Text tools'}).getByRole('button',{name,exact:true}).click()
async function open(page:Page,name?:string){const errors=await start(page);await nav(page,'Text tools');if(name)await tab(page,name);return errors}

test('snippets can be found, copied, saved and deleted',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={
   'text.save':(data:any,w:any,send:any)=>{w.snippets=[{...data,id:data.id??'new'},...w.snippets.filter((s:any)=>s.id!==data.id)];send('state',{...w});return null},
   'text.delete':(data:any,w:any,send:any)=>{w.snippets=w.snippets.filter((s:any)=>s.id!==data.id);send('state',{...w});return null}}})
 const errors=await open(page)
 await expect(page.locator('.snippetGrid section')).toHaveCount(3)
 await nav(page,'Work')
 await expect(page.locator('.snippetGrid section')).toHaveCount(2)
 await page.getByLabel('Search snippets').fill('looking support')
 await expect(page.locator('.snippetGrid section')).toHaveCount(1)
 await nav(page,'Copy Support reply')
 expect(await sent(page,'text.snippet')).toEqual([{id:'s2'}])
 await expect(page.locator('.toast')).toContainText('Snippet copied')
 await page.getByLabel('Search snippets').fill('nothing like it')
 await expect(page.getByText('No matching snippets')).toBeVisible()

 await nav(page,'New snippet')
 await page.getByLabel('Name',{exact:true}).fill('Signature')
 await page.getByLabel('Text',{exact:true}).fill('Sent on ')
 await nav(page,'Today’s date')
 await expect(page.getByLabel('Text',{exact:true})).toHaveValue('Sent on {date}')
 await page.keyboard.press('Escape')
 await nav(page,'Keep editing')
 await nav(page,'Save snippet')
 expect((await sent(page,'text.save'))[0]).toEqual({name:'Signature',text:'Sent on {date}',group:'',pinned:false})
 await page.getByLabel('Search snippets').fill('')
 await nav(page,'All')
 await expect(page.locator('.snippetGrid section')).toHaveCount(4)
 await nav(page,'Delete Signature')
 await page.getByRole('dialog').getByRole('button',{name:'Delete',exact:true}).click()
 await expect(page.locator('.snippetGrid section')).toHaveCount(3)

 // Search copies on Enter.
 await page.keyboard.press('Control+k')
 await page.getByLabel('Search commands').fill('home address')
 await expect(page.getByRole('dialog').getByRole('option').first()).toContainText('Copy snippet')
 await page.keyboard.press('Enter')
 await expect(page.getByRole('dialog')).toHaveCount(0)
 expect((await sent(page,'text.snippet')).at(-1)).toEqual({id:'s3'})
 await page.evaluate(()=>{(window as any).fail={'text.snippet':'This snippet needs copied text. Copy some text first.'}})
 await nav(page,'Copy Support reply')
 await expect(page.locator('.toast.error')).toContainText('Copy some text first')
 await page.evaluate(()=>{const w=(window as any).testWorkspace;w.snippets=[];(window as any).send('state',{...w})})
 await expect(page.getByRole('button',{name:'Create a snippet'})).toBeVisible()
 expect(errors).toEqual([])
})
test('private text inside a snippet says that it leaves the clipboard',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={'text.snippet':true}})
 await open(page)
 await nav(page,'Copy Support reply')
 await expect(page.locator('.toast')).toContainText('leaves the clipboard after 60 seconds')
})
test('search opens what was typed, also with many long items',async({page})=>{
 const errors=await start(page)
 await page.evaluate(()=>{const w=(window as any).testWorkspace,text='Please call the office or sam before 5pm if you are late. Tomorrow we meet at noon. '
   w.snippets=[{id:'mail',name:'Mail',text:'sam@example.com',group:'',pinned:false},...Array.from({length:199},(_,i)=>({id:'q'+i,name:'Reply '+i,group:'Work',pinned:false,text:text.repeat(23)}))]
   w.notes=[{id:'n',title:'Mailing list',body:text,pinned:false,updated:w.layouts[0].saved},{id:'city',title:'İstanbul',body:'x',pinned:false,updated:w.layouts[0].saved},...Array.from({length:300},(_,i)=>({id:'n'+i,title:'Note '+i,body:text.repeat(40),pinned:false,updated:w.layouts[0].saved}))]
   ;(window as any).send('state',{...w})})
 await page.keyboard.press('Control+k')
 const input=page.getByLabel('Search commands'),first=page.getByRole('dialog').getByRole('option').first()
 for(const [query,answer] of [['files','File tools'],['maximize','Last window: full size'],['snap left','Last window: left half'],['mail','MailCopy snippet'],['istanbul','İstanbul'],['convert images','File tools'],['large files','PC care'],['clock','Clock'],['settings','Settings'],['qr','Make a QR code'],['Call Sam tomorrow at 5pm','Remind me: Call Sam']]){
   await input.fill(query)
   await expect(first,query).toContainText(answer)
 }
 const slowest=await input.evaluate(async e=>{
   let most=0
   for(const text of ['l','la','lat','late','late z']){const from=performance.now();Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value')!.set!.call(e,text);e.dispatchEvent(new Event('input',{bubbles:true}));await new Promise(r=>setTimeout(r));most=Math.max(most,performance.now()-from)}
   return most})
 console.log('slowest key '+Math.round(slowest)+' ms')
 expect(slowest).toBeLessThan(400)
 expect(errors).toEqual([])
})
test('the workshop changes text, explains problems and can go back',async({page})=>{
 const errors=await open(page,'Text workshop')
 const input=page.getByLabel('Your text'),result=page.getByLabel('Result')
 await input.fill('b two\na one')
 await expect(page.locator('.workFacts')).toContainText('Characters11Words4Lines2')
 await nav(page,'Sort A to Z')
 await expect(result).toHaveValue('a one\nb two')
 await nav(page,'Use as text')
 await expect(input).toHaveValue('a one\nb two')
 await nav(page,'UPPER')
 await expect(result).toHaveValue('A ONE\nB TWO')
 await nav(page,'Copy')
 expect(await sent(page,'text.copy')).toEqual([{text:'A ONE\nB TWO',first:true,last:true}])
 await nav(page,'Undo');await nav(page,'Undo')
 await expect(input).toHaveValue('b two\na one')
 await expect(result).toHaveValue('a one\nb two')
 await nav(page,'Redo')
 await expect(input).toHaveValue('a one\nb two')
 await input.fill('ışık bir')
 await nav(page,'UPPER')
 await expect(result).toHaveValue('IŞIK BİR')
 await page.getByRole('switch',{name:'Turkish letters'}).click()
 await expect(result).toHaveValue('IŞIK BIR')
 await input.fill('{"a":1,}')
 await nav(page,'Tidy JSON')
 await expect(page.getByRole('alert').filter({hasText:'Remove the comma before }'})).toBeVisible()
 await expect(page.getByRole('button',{name:'Copy',exact:true})).toBeDisabled()
 // Another page and back: nothing is lost.
 await nav(page,'Notes');await nav(page,'Text tools')
 await expect(input).toHaveValue('{"a":1,}')
 // A long result travels in pieces and arrives whole.
 await input.fill('👋'.repeat(20001)+'x')
 await nav(page,'lower')
 await expect(result).toHaveValue(/x$/)
 await nav(page,'Copy')
 await expect(page.locator('.toast')).toContainText('Result copied')
 const parts=(await sent(page,'text.copy')).slice(1) as {text:string;first:boolean;last:boolean}[]
 expect(parts.length).toBe(2)
 expect(parts.map(p=>p.text).join('')).toBe('👋'.repeat(20001)+'x')
 expect(parts.map(p=>[p.first,p.last])).toEqual([[true,false],[false,true]])
 expect(errors).toEqual([])
})
test('passwords are only ever copied the private way',async({page})=>{
 const errors=await open(page)
 await page.keyboard.press('Control+k')
 await page.getByLabel('Search commands').fill('password')
 await page.getByRole('option',{name:/Make a password/}).click()
 const made=page.getByLabel('New password')
 await expect(made).toHaveText(/^\S{18}$/)
 const first=await made.innerText()
 await nav(page,'Copy password')
 await expect(page.locator('.toast')).toContainText('leaves the clipboard after 60 seconds')
 expect(await sent(page,'text.secret')).toEqual([{text:first}])
 await nav(page,'Make another')
 await expect(made).not.toHaveText(first)
 await page.getByRole('slider',{name:'Length'}).fill('6')
 for(const name of ['Small letters','Capital letters','Symbols'])await page.getByRole('switch',{name}).click()
 await expect(made).toHaveText(/^[2-9]{6}$/)
 await expect(page.getByRole('switch',{name:'Numbers'})).toBeDisabled()
 await expect(page.locator('.secretStrength')).toContainText('Weak. Trying a trillion guesses a second, finding it would take less than a second')
 await nav(page,'Words')
 await expect(made).toHaveText(/^([a-z]+-){6}[a-z]+$/)
 await expect(page.locator('.secretStrength')).toContainText('Strong.')
 // Selecting by hand and pressing Ctrl+C must not go around the private copy.
 const phraseText=await made.innerText()
 await made.evaluate(el=>el.dispatchEvent(new ClipboardEvent('copy',{bubbles:true,cancelable:true})))
 expect((await sent(page,'text.secret')).at(-1)).toEqual({text:phraseText})
 expect(await sent(page,'copy')).toEqual([])
 expect(await page.evaluate(secret=>JSON.stringify({...localStorage}).includes(secret),phraseText)).toBe(false)

 await expect(page.getByLabel('Unique ID',{exact:true})).toHaveText(/^[\da-f-]{36}$/)
 await page.getByLabel('From').fill('5');await page.getByLabel('To',{exact:true}).fill('5')
 await nav(page,'New random number')
 await nav(page,'Copy random number')
 expect(await sent(page,'copy')).toEqual([{text:'5'}])
 await page.getByLabel('From').fill('five')
 await nav(page,'New random number')
 await expect(page.getByText('Enter two whole numbers.')).toBeVisible()
 expect(errors).toEqual([])
})
test('the QR code on screen reads back, also as pixels',async({page})=>{
 await page.addInitScript(()=>{(window as any).replies={'text.qr.save':'Guest.png'}})
 const errors=await open(page,'QR codes')
 await expect(page.getByText('Type some text or a link')).toBeVisible()
 await page.getByLabel('Text or link',{exact:true}).fill('https://example.com/ü')
 const code=page.getByRole('img',{name:'QR code'})
 await expect(code).toBeVisible()
 await nav(page,'Copy picture')
 const copied=(await sent(page,'text.qr.copy')).at(-1) as {rows:string[];hidden:boolean}
 expect(copied.hidden).toBe(false)
 expect(read(copied.rows).text).toBe('https://example.com/ü')
 for(const theme of ['dark','light']){
   await page.evaluate(theme=>{const w=(window as any).testWorkspace;w.settings.theme=theme;(window as any).send('state',{...w})},theme)
   await expect(page.locator('html')).toHaveAttribute('data-theme',theme)
   const shot=(await code.screenshot({animations:'disabled'})).toString('base64')
   const seen=await page.evaluate(async({shot,size})=>{
     const image=new Image();image.src='data:image/png;base64,'+shot;await image.decode()
     const canvas=document.createElement('canvas');canvas.width=image.width;canvas.height=image.height
     const g=canvas.getContext('2d')!;g.drawImage(image,0,0)
     const step=image.width/(size+8),dark=(x:number,y:number)=>g.getImageData(Math.floor((x+.5)*step),Math.floor((y+.5)*step),1,1).data[1]<128
     // The four modules around the code must be light, except at the rounded corners.
     let quiet=true
     for(let i=3;i<size+5;i++)for(const n of [1,2,3,size+4,size+5,size+6])if(dark(i,n)||dark(n,i))quiet=false
     return {quiet,rows:Array.from({length:size},(_,y)=>Array.from({length:size},(_,x)=>dark(x+4,y+4)?'1':'0').join(''))}
   },{shot,size:copied.rows.length})
   expect(seen.quiet).toBe(true)
   expect(read(seen.rows).text).toBe('https://example.com/ü')
 }
 await page.getByLabel('Text or link',{exact:true}).fill('ü'.repeat(1400))
 await expect(page.getByText('too long for this much protection')).toBeVisible()

 await nav(page,'Wi-Fi')
 await page.getByLabel('Network name').fill('Guest; net')
 await expect(page.getByText('Enter the Wi-Fi password.')).toBeVisible()
 await page.getByLabel('Password',{exact:true}).fill('short')
 await expect(page.getByText('8 to 63 characters')).toBeVisible()
 await page.getByLabel('Password',{exact:true}).fill('sample:pass')
 await expect(page.getByLabel('Password',{exact:true})).toHaveAttribute('type','password')
 await nav(page,'Copy picture')
 const wifi=(await sent(page,'text.qr.copy')).at(-1) as {rows:string[];hidden:boolean}
 expect(wifi.hidden).toBe(true)
 expect(read(wifi.rows).text).toBe('WIFI:T:WPA;S:Guest\\; net;P:sample\\:pass;;')
 await nav(page,'Save as PNG')
 await expect(page.locator('.toast')).toContainText('Guest.png')
 expect(errors).toEqual([])
})
for(const theme of ['light','dark'])test('all text tools fit and stay readable, '+theme,async({page})=>{
 await open(page)
 await page.evaluate(theme=>{const w=(window as any).testWorkspace;w.settings.theme=theme;w.snippets=[...w.snippets,{id:'x',name:'W'.repeat(80),text:'W'.repeat(900),group:'G'.repeat(40),pinned:false}];(window as any).send('state',{...w})},theme)
 const problems:string[]=[]
 for(const name of ['Snippets','Text workshop','Passwords','Words','QR codes','Wi-Fi','Dialog']){
   if(name==='Words'||name==='Wi-Fi')await nav(page,name)
   else if(name==='Dialog'){await tab(page,'Snippets');await nav(page,'Edit Support reply')}
   else await tab(page,name)
   if(name==='Text workshop'){await page.getByLabel('Your text').fill('Meeting notes\nSecond line');await nav(page,'Title Case')}
   if(name==='QR codes')await page.getByLabel('Text or link',{exact:true}).fill('https://example.com')
   if(name==='Wi-Fi'){await page.getByLabel('Network name').fill('Guest');await page.getByLabel('Password',{exact:true}).fill('sample pass')}
   for(const [width,height] of [[1360,890],[1100,690],[850,575]]){
     await page.setViewportSize({width,height})
     await page.mouse.move(0,0)
     await page.waitForTimeout(220)
     problems.push(...(await page.evaluate(()=>{
       const list:string[]=[],main=document.querySelector('main')!
       if(main.scrollWidth>main.clientWidth)list.push('scrolls sideways')
       const parse=(c:string)=>{const n=c.match(/[\d.]+/g)!.map(Number),k=c.startsWith('color(')?255:1;return [n[0]*k,n[1]*k,n[2]*k,n[3]??1]}
       const over=(a:number[],b:number[])=>[0,1,2].map(i=>a[i]*a[3]+b[i]*(1-a[3]))
       const light=(c:number[])=>{const [r,g,b]=c.map(v=>{v/=255;return v<=.03928?v/12.92:((v+.055)/1.055)**2.4});return .2126*r+.7152*g+.0722*b}
       for(const el of document.querySelectorAll<HTMLElement>('main *,dialog *')){
         if(!el.checkVisibility({opacityProperty:true,visibilityProperty:true}))continue
         const style=getComputedStyle(el),box=el.getBoundingClientRect(),panel=el.closest('.panel,.modal')?.getBoundingClientRect()
         if(panel&&box.width&&box.right>panel.right+1&&!el.closest('.ellipsis,option'))list.push('sticks out: '+el.outerHTML.slice(0,80))
         if(el.matches('button,input,textarea,select')&&!el.innerText?.trim()&&!el.getAttribute('aria-label')&&!(el as HTMLInputElement).labels?.length)list.push('no name: '+el.outerHTML.slice(0,80))
         const text=[...el.childNodes].filter(n=>n.nodeType===3).map(n=>n.textContent!.trim()).join('')
         if(!text||el.closest(':disabled,.srOnly,datalist'))continue
         let back=document.documentElement.dataset.theme==='light'?[245,245,248]:[15,15,20];const layers:number[][]=[];let picture=false
         for(let e:HTMLElement|null=el;e&&!e.matches('.shell');e=e.parentElement){const s=getComputedStyle(e);if(s.backgroundImage!=='none')picture=true;layers.push(parse(s.backgroundColor))}
         if(picture)continue
         for(const l of layers.reverse())back=over(l,back)
         const a=light(over(parse(style.color),back)),b=light(back),ratio=(Math.max(a,b)+.05)/(Math.min(a,b)+.05)
         if(ratio<4.5&&!(ratio>=3&&parseFloat(style.fontSize)>=24))list.push('contrast '+ratio.toFixed(1)+': '+text.slice(0,30)+' '+el.className)
       }
       return [...new Set(list)]
     })).map(p=>`${name} ${width}: ${p}`))
     if(process.env.SHOTS)await page.screenshot({path:`../artifacts/previews/text/${theme}-${width}-${name.replace(/\W+/g,'')}.png`,animations:'disabled'})
   }
 }
 expect(problems).toEqual([])
})
