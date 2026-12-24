/** QR codes, made on this PC. Text is stored as UTF-8 bytes, which every phone camera reads. ISO/IEC 18004. */
export type Level='L'|'M'|'Q'|'H'
export type Qr={version:number;level:Level;mask:number;size:number;rows:string[]}
const levels:Level[]=['L','M','Q','H']
const list=(text:string)=>text.split(' ').map(Number)
/** Error correction bytes per block, for versions 1 to 40. */
const correction:Record<Level,number[]>={
 L:list('7 10 15 20 26 18 20 24 30 18 20 24 26 30 22 24 28 30 28 28 28 28 30 30 26 28 30 30 30 30 30 30 30 30 30 30 30 30 30 30'),
 M:list('10 16 26 18 24 16 18 22 22 26 30 22 22 24 24 28 28 26 26 26 26 28 28 28 28 28 28 28 28 28 28 28 28 28 28 28 28 28 28 28'),
 Q:list('13 22 18 26 18 24 18 22 20 24 28 26 24 20 30 24 28 28 26 30 28 30 30 30 30 28 30 30 30 30 30 30 30 30 30 30 30 30 30 30'),
 H:list('17 28 22 16 22 28 26 26 24 28 24 28 22 24 24 30 28 28 26 28 30 24 30 30 30 30 30 30 30 30 30 30 30 30 30 30 30 30 30 30')
}
const blockCount:Record<Level,number[]>={
 L:list('1 1 1 1 1 2 2 2 2 4 4 4 4 4 6 6 6 6 7 8 8 9 9 10 12 12 12 13 14 15 16 17 18 19 19 20 21 22 24 25'),
 M:list('1 1 1 2 2 4 4 4 5 5 5 8 9 9 10 10 11 13 14 16 17 17 18 20 21 23 25 26 28 29 31 33 35 37 38 40 43 45 47 49'),
 Q:list('1 1 2 2 4 4 6 6 8 8 8 10 12 16 12 17 16 18 21 20 23 23 25 27 29 34 34 35 38 40 43 45 48 51 53 56 59 62 65 68'),
 H:list('1 1 2 4 4 4 5 6 8 8 11 11 16 16 18 16 19 21 25 25 25 34 30 32 35 37 40 42 45 48 51 54 57 60 63 66 70 74 77 81')
}
/** Modules left for data once the fixed patterns are drawn. */
function room(version:number){
 let bits=(16*version+128)*version+64
 if(version>1){const n=Math.floor(version/7)+2;bits-=(25*n-10)*n-55}
 return version>6?bits-36:bits
}
const dataBytes=(version:number,level:Level)=>(room(version)>>3)-correction[level][version-1]*blockCount[level][version-1]
/** The most bytes of text that fit. */
export const capacity=(version:number,level:Level)=>dataBytes(version,level)-(version<10?2:3)

function times(a:number,b:number){let r=0;for(let i=7;i>=0;i--){r=r<<1^(r>>7)*0x11d;r^=(b>>i&1)*a}return r}
/** Reed-Solomon error correction for one block. */
export function protect(data:number[],count:number){
 let divisor=[1],root=1
 for(let i=0;i<count;i++){
   const next=[...divisor,0]
   divisor.forEach((c,j)=>{next[j+1]^=times(c,root)})
   divisor=next;root=times(root,2)
 }
 const rest=Array<number>(count).fill(0)
 for(const byte of data){
   const lead=byte^rest.shift()!
   rest.push(0)
   for(let i=0;i<count;i++)rest[i]^=times(divisor[i+1],lead)
 }
 return rest
}
/** Where the small squares sit, on both axes. */
function alignment(version:number){
 if(version===1)return []
 const count=Math.floor(version/7)+2,step=version===32?26:Math.ceil((version*4+4)/(count*2-2))*2,at=[6]
 for(let p=version*4+10;at.length<count;p-=step)at.splice(1,0,p)
 return at
}
/** Mask rules by number: a module is flipped where the rule is true. x is the column, y the row. */
const masks:((x:number,y:number)=>boolean)[]=[
 (x,y)=>(x+y)%2===0,(_,y)=>y%2===0,x=>x%3===0,(x,y)=>(x+y)%3===0,
 (x,y)=>(Math.floor(x/3)+Math.floor(y/2))%2===0,(x,y)=>x*y%2+x*y%3===0,(x,y)=>(x*y%2+x*y%3)%2===0,(x,y)=>((x+y)%2+x*y%3)%2===0
]
/** Adds the check bits that let a camera repair the format and version numbers. */
function checked(value:number,length:number,polynomial:number){
 let rest=value
 for(let i=0;i<length;i++)rest=rest<<1^(rest>>length-1&1)*polynomial
 return value<<length|rest
}
/** How hard a pattern is to read. Lower is better. */
export function penalty(grid:boolean[][]){
 const size=grid.length
 let score=0,dark=0
 for(let turn=0;turn<2;turn++)for(let y=0;y<size;y++){
   let line=''
   for(let x=0;x<size;x++)line+=(turn?grid[x][y]:grid[y][x])?'1':'0'
   for(const run of line.match(/0{5,}|1{5,}/g)??[])score+=run.length-2
   // The empty border counts as light.
   const wide='0000'+line+'0000'
   for(let at=wide.indexOf('1011101');at>=0;at=wide.indexOf('1011101',at+1))if(wide.slice(at-4,at)==='0000'||wide.slice(at+7,at+11)==='0000')score+=40
 }
 for(let y=0;y<size;y++)for(let x=0;x<size;x++){
   if(grid[y][x])dark++
   if(x&&y&&grid[y][x]===grid[y-1][x]&&grid[y][x]===grid[y][x-1]&&grid[y][x]===grid[y-1][x-1])score+=3
 }
 return score+Math.floor(Math.abs(dark*20-size*size*10)/(size*size))*10
}
const longest=capacity(40,'L')
/** Makes the smallest code for the text. The level only goes up when that costs no extra space. */
export function encode(text:string,wanted:Level='M',options:{mask?:number;version?:number;exact?:boolean}={}):Qr{
 const bytes=new TextEncoder().encode(text)
 let version=options.version??1,level=wanted
 while(version<=40&&bytes.length>capacity(version,level)){if(options.version)throw new Error('That does not fit.');version++}
 if(version>40)throw new Error(bytes.length>longest?'This is too long for a QR code. Shorten it a little.':'This is too long for this much protection. Shorten it or choose less protection.')
 if(!options.exact)for(const better of levels.slice(levels.indexOf(level)+1))if(bytes.length<=capacity(version,better))level=better

 // Mode, length, text, end mark, then padding.
 const total=dataBytes(version,level),bits:number[]=[]
 const add=(value:number,length:number)=>{for(let i=length-1;i>=0;i--)bits.push(value>>i&1)}
 add(4,4);add(bytes.length,version<10?8:16);bytes.forEach(b=>add(b,8))
 add(0,Math.min(4,total*8-bits.length));add(0,(8-bits.length%8)%8)
 const data:number[]=[]
 for(let i=0;i<bits.length;i+=8)data.push(bits.slice(i,i+8).reduce((v,b)=>v<<1|b,0))
 for(let pad=0xec;data.length<total;pad^=0xec^0x11)data.push(pad)

 // Split into blocks, protect each one, then weave them together. Later blocks can be one byte longer.
 const count=blockCount[level][version-1],extra=correction[level][version-1],short=Math.floor(total/count),longer=total%count
 const blocks:number[][]=[]
 for(let i=0,at=0;i<count;i++){const n=short+(i>=count-longer?1:0);blocks.push(data.slice(at,at+n));at+=n}
 const checks=blocks.map(b=>protect(b,extra)),stream:number[]=[]
 for(let i=0;i<=short;i++)for(const b of blocks)if(i<b.length)stream.push(b[i])
 for(let i=0;i<extra;i++)for(const c of checks)stream.push(c[i])

 const size=version*4+17
 const grid=Array.from({length:size},()=>Array<boolean>(size).fill(false)),fixed=Array.from({length:size},()=>Array<boolean>(size).fill(false))
 const set=(x:number,y:number,dark:boolean)=>{if(x>=0&&y>=0&&x<size&&y<size){grid[y][x]=dark;fixed[y][x]=true}}
 for(let i=0;i<size;i++){set(i,6,i%2===0);set(6,i,i%2===0)}
 for(const [cx,cy] of [[3,3],[size-4,3],[3,size-4]])for(let y=-4;y<=4;y++)for(let x=-4;x<=4;x++){const ring=Math.max(Math.abs(x),Math.abs(y));set(cx+x,cy+y,ring!==2&&ring!==4)}
 const spots=alignment(version),last=spots.length-1
 spots.forEach((cy,j)=>spots.forEach((cx,i)=>{
   if(i===0&&j===0||i===last&&j===0||i===0&&j===last)return
   for(let y=-2;y<=2;y++)for(let x=-2;x<=2;x++)set(cx+x,cy+y,Math.max(Math.abs(x),Math.abs(y))!==1)
 }))
 if(version>6){
   const value=checked(version,12,0x1f25)
   for(let i=0;i<18;i++){const dark=(value>>i&1)===1,a=size-11+i%3,b=Math.floor(i/3);set(a,b,dark);set(b,a,dark)}
 }
 function format(mask:number){
   const value=checked({L:1,M:0,Q:3,H:2}[level]<<3|mask,10,0x537)^0x5412
   for(let i=0;i<15;i++){
     const dark=(value>>i&1)===1
     set(8,i<6?i:i<8?i+1:size-15+i,dark)
     set(i<8?size-1-i:i===8?7:14-i,8,dark)
   }
   set(8,size-8,true)
 }
 format(0)
 let next=0
 for(let right=size-1,up=true;right>0;right-=2,up=!up){
   if(right===6)right-- // the timing column holds no data
   for(let i=0;i<size;i++)for(const x of [right,right-1]){
     const y=up?size-1-i:i
     if(!fixed[y][x]){grid[y][x]=(stream[next>>3]>>7-(next&7)&1)===1;next++} // the few bits left over stay light
   }
 }
 const flip=(mask:number)=>{for(let y=0;y<size;y++)for(let x=0;x<size;x++)if(!fixed[y][x]&&masks[mask](x,y))grid[y][x]=!grid[y][x]}
 let mask=options.mask??-1
 if(mask<0){
   let best=Infinity
   for(let m=0;m<8;m++){flip(m);format(m);const score=penalty(grid);if(score<best){best=score;mask=m}flip(m)}
 }
 flip(mask);format(mask)
 return {version,level,mask,size,rows:grid.map(row=>row.map(d=>d?'1':'0').join(''))}
}
/** One SVG path for all dark modules. */
export function outline(rows:string[]){
 return rows.map((row,y)=>[...row.matchAll(/1+/g)].map(run=>`M${run.index} ${y}h${run[0].length}v1h-${run[0].length}z`).join('')).join('')
}
export type Wifi={name:string;password:string;security:'WPA'|'WEP'|'nopass';hidden:boolean}
/** The text phones understand as "join this network". */
export function wifiText({name,password,security,hidden}:Wifi){
 const safe=(text:string)=>text.replace(/[\\;,":]/g,'\\$&')
 return `WIFI:T:${security};S:${safe(name)};${security==='nopass'?'':`P:${safe(password)};`}${hidden?'H:true;':''};`
}
