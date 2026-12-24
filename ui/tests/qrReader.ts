/**
 * Reads a QR code back, for tests only. Written from the published tables of the standard and
 * without using anything from src/qr.ts, so a mistake there cannot hide here.
 */
const table=`
7:1x19|10:1x16|13:1x13|17:1x9
10:1x34|16:1x28|22:1x22|28:1x16
15:1x55|26:1x44|18:2x17|22:2x13
20:1x80|18:2x32|26:2x24|16:4x9
26:1x108|24:2x43|18:2x15,2x16|22:2x11,2x12
18:2x68|16:4x27|24:4x19|28:4x15
20:2x78|18:4x31|18:2x14,4x15|26:4x13,1x14
24:2x97|22:2x38,2x39|22:4x18,2x19|26:4x14,2x15
30:2x116|22:3x36,2x37|20:4x16,4x17|24:4x12,4x13
18:2x68,2x69|26:4x43,1x44|24:6x19,2x20|28:6x15,2x16
20:4x81|30:1x50,4x51|28:4x22,4x23|24:3x12,8x13
24:2x92,2x93|22:6x36,2x37|26:4x20,6x21|28:7x14,4x15
26:4x107|22:8x37,1x38|24:8x20,4x21|22:12x11,4x12
30:3x115,1x116|24:4x40,5x41|20:11x16,5x17|24:11x12,5x13
22:5x87,1x88|24:5x41,5x42|30:5x24,7x25|24:11x12,7x13
24:5x98,1x99|28:7x45,3x46|24:15x19,2x20|30:3x15,13x16
28:1x107,5x108|28:10x46,1x47|28:1x22,15x23|28:2x14,17x15
30:5x120,1x121|26:9x43,4x44|28:17x22,1x23|28:2x14,19x15
28:3x113,4x114|26:3x44,11x45|26:17x21,4x22|26:9x13,16x14
28:3x107,5x108|26:3x41,13x42|30:15x24,5x25|28:15x15,10x16
28:4x116,4x117|26:17x42|28:17x22,6x23|30:19x16,6x17
28:2x111,7x112|28:17x46|30:7x24,16x25|24:34x13
30:4x121,5x122|28:4x47,14x48|30:11x24,14x25|30:16x15,14x16
30:6x117,4x118|28:6x45,14x46|30:11x24,16x25|30:30x16,2x17
26:8x106,4x107|28:8x47,13x48|30:7x24,22x25|30:22x15,13x16
28:10x114,2x115|28:19x46,4x47|28:28x22,6x23|30:33x16,4x17
30:8x122,4x123|28:22x45,3x46|30:8x23,26x24|30:12x15,28x16
30:3x117,10x118|28:3x45,23x46|30:4x24,31x25|30:11x15,31x16
30:7x116,7x117|28:21x45,7x46|30:1x23,37x24|30:19x15,26x16
30:5x115,10x116|28:19x47,10x48|30:15x24,25x25|30:23x15,25x16
30:13x115,3x116|28:2x46,29x47|30:42x24,1x25|30:23x15,28x16
30:17x115|28:10x46,23x47|30:10x24,35x25|30:19x15,35x16
30:17x115,1x116|28:14x46,21x47|30:29x24,19x25|30:11x15,46x16
30:13x115,6x116|28:14x46,23x47|30:44x24,7x25|30:59x16,1x17
30:12x121,7x122|28:12x47,26x48|30:39x24,14x25|30:22x15,41x16
30:6x121,14x122|28:6x47,34x48|30:46x24,10x25|30:2x15,64x16
30:17x122,4x123|28:29x46,14x47|30:49x24,10x25|30:24x15,46x16
30:4x122,18x123|28:13x46,32x47|30:48x24,14x25|30:42x15,32x16
30:20x117,4x118|28:40x47,7x48|30:43x24,22x25|30:10x15,67x16
30:19x118,6x119|28:18x47,31x48|30:34x24,34x25|30:20x15,61x16`.trim().split('\n').map(l=>l.split('|').map(cell=>{
 const [extra,groups]=cell.split(':')
 return {extra:Number(extra),blocks:groups.split(',').flatMap(g=>{const [n,size]=g.split('x').map(Number);return Array<number>(n).fill(size)})}
}))
const squares=`|18|22|26|30|34|22 38|24 42|26 46|28 50|30 54|32 58|34 62|26 46 66|26 48 70|26 50 74|30 54 78|30 56 82|30 58 86|34 62 90|28 50 72 94|26 50 74 98|30 54 78 102|28 54 80 106|32 58 84 110|30 58 86 114|34 62 90 118|26 50 74 98 122|30 54 78 102 126|26 52 78 104 130|30 56 82 108 134|34 60 86 112 138|30 58 86 114 142|34 62 90 118 146|30 54 78 102 126 150|24 50 76 102 128 154|28 54 80 106 132 158|32 58 84 110 136 162|26 54 82 110 138 166|30 58 86 114 142 170`
 .split('|').map(l=>l?[6,...l.split(' ').map(Number)]:[])
/** All 32 valid format numbers as printed in the standard, by level and mask. */
export const formats:Record<string,string[]>={
 L:'111011111000100 111001011110011 111110110101010 111100010011101 110011000101111 110001100011000 110110001000001 110100101110110'.split(' '),
 M:'101010000010010 101000100100101 101111001111100 101101101001011 100010111111001 100000011001110 100111110010111 100101010100000'.split(' '),
 Q:'011010101011111 011000001101000 011111100110001 011101000000110 010010010110100 010000110000011 010111011011010 010101111101101'.split(' '),
 H:'001011010001001 001001110111110 001110011100111 001100111010000 000011101100010 000001001010101 000110100001100 000100000111011'.split(' ')
}
// Powers and logarithms of the number field, a different way than the encoder multiplies.
const power:number[]=[],log:number[]=[]
for(let i=0,v=1;i<255;i++){power[i]=v;log[v]=i;v*=2;if(v>255)v^=285}

function fail(what:string):never{throw new Error('QR reader: '+what)}
export function read(rows:string[]){
 const size=rows.length,version=(size-17)/4
 if(!Number.isInteger(version)||version<1||version>40||rows.some(r=>r.length!==size))fail('size '+size)
 const dark=(row:number,column:number)=>rows[row][column]==='1'
 const used=new Set<string>(),expect=(row:number,column:number,want:boolean,what:string)=>{used.add(row+','+column);if(dark(row,column)!==want)fail(`${what} at row ${row}, column ${column}`)}
 const finder=['1111111','1000001','1011101','1011101','1011101','1000001','1111111']
 for(const [top,left] of [[0,0],[0,size-7],[size-7,0]])for(let r=-1;r<8;r++)for(let c=-1;c<8;c++)
   if(rows[top+r]?.[left+c]!==undefined)expect(top+r,left+c,finder[r]?.[c]==='1','corner square')
 for(let i=8;i<size-8;i++){expect(6,i,i%2===0,'timing row');expect(i,6,i%2===0,'timing column')}
 const spot=['11111','10001','10101','10001','11111'],at=squares[version-1]
 for(const row of at)for(const column of at){
   if(row<9&&column<9||row<9&&column>size-10||row>size-10&&column<9)continue
   for(let r=0;r<5;r++)for(let c=0;c<5;c++)expect(row-2+r,column-2+c,spot[r][c]==='1','small square')
 }
 expect(size-8,8,true,'dark module')
 const take=(places:number[][])=>places.map(([r,c])=>{used.add(r+','+c);return rows[r][c]}).join('')
 const near=take([[8,0],[8,1],[8,2],[8,3],[8,4],[8,5],[8,7],[8,8],[7,8],[5,8],[4,8],[3,8],[2,8],[1,8],[0,8]])
 const far=take([1,2,3,4,5,6,7].map(i=>[size-i,8]).concat([8,7,6,5,4,3,2,1].map(i=>[8,size-i])))
 if(near!==far)fail('the two format numbers differ')
 const level=['L','M','Q','H'].find(l=>formats[l].includes(near))??fail('format number '+near),mask=formats[level].indexOf(near)
 if(version>6){
   const a:number[][]=[],b:number[][]=[]
   for(let i=17;i>=0;i--){a.push([Math.floor(i/3),size-11+i%3]);b.push([size-11+i%3,Math.floor(i/3)])}
   let rest=version*4096
   for(let bit=17;bit>11;bit--)if(rest&1<<bit)rest^=7973<<bit-12
   const want=(version*4096+rest).toString(2).padStart(18,'0')
   if(take(a)!==want||take(b)!==want)fail('version number')
 }
 const hides=[(r:number,c:number)=>(r+c)%2,(r:number)=>r%2,(_:number,c:number)=>c%3,(r:number,c:number)=>(r+c)%3,(r:number,c:number)=>((r>>1)+Math.floor(c/3))%2,
   (r:number,c:number)=>(r*c)%2+(r*c)%3,(r:number,c:number)=>((r*c)%2+(r*c)%3)%2,(r:number,c:number)=>((r+c)%2+(r*c)%3)%2][mask]
 let bits=''
 const columns:number[]=[]
 for(let c=size-1;c>0;c-=2){if(c===6)c=5;columns.push(c)}
 columns.forEach((c,i)=>{for(let n=0;n<size;n++){const r=i%2?n:size-1-n;for(const column of [c,c-1])if(!used.has(r+','+column))bits+=dark(r,column)!==(hides(r,column)===0)?'1':'0'}})
 const bytes=bits.match(/.{8}/g)!.map(b=>parseInt(b,2)),{extra,blocks}=table[version-1]['LMQH'.indexOf(level)]
 if(bytes.length!==blocks.reduce((a,b)=>a+b+extra,0))fail('number of bytes')
 if(/1/.test(bits.slice(bytes.length*8)))fail('left over bits')
 const data=blocks.map(()=>[] as number[]);let next=0
 for(let i=0;i<Math.max(...blocks);i++)blocks.forEach((length,b)=>{if(i<length)data[b].push(bytes[next++])})
 const full=data.map(d=>[...d]);for(let i=0;i<extra;i++)full.forEach(f=>f.push(bytes[next++]))
 // An undamaged block is a multiple of the generator, so it is zero at every root.
 full.forEach((block,b)=>{for(let root=0;root<extra;root++){
   let sum=0
   block.forEach((byte,i)=>{if(byte)sum^=power[(log[byte]+root*(block.length-1-i))%255]})
   if(sum)fail(`error correction of block ${b}`)
 }})
 const text=data.flat().map(b=>b.toString(2).padStart(8,'0')).join('')
 if(text.slice(0,4)!=='0100')fail('mode')
 const width=version<10?8:16,length=parseInt(text.slice(4,4+width),2),start=4+width,end=start+length*8
 if(end>text.length)fail('length')
 if(!/^0{0,4}$/.test(text.slice(end,end+4))||/1/.test(text.slice(end,Math.ceil(Math.min(text.length,end+4)/8)*8)))fail('end mark')
 const pad=text.slice(Math.ceil(Math.min(text.length,end+4)/8)*8)
 if(pad!=='1110110000010001'.repeat(Math.ceil(pad.length/16)).slice(0,pad.length))fail('padding')
 return {version,level,mask,text:new TextDecoder('utf-8',{fatal:true}).decode(Uint8Array.from({length},(_,i)=>parseInt(text.slice(start+i*8,start+i*8+8),2)))}
}
