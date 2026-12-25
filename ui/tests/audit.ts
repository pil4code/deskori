import type {Page} from '@playwright/test'

/** Looks for text that is cut off or hard to read and for controls without a name, in the open dialog or else on the page. */
export function audit(page:Page){
 return page.evaluate(()=>{
  const list:string[]=[]
  const main=[...document.querySelectorAll('dialog')].at(-1)??document.querySelector('.shell,.trayView')!
  if(main.scrollWidth>main.clientWidth+1)list.push('scrolls sideways by '+(main.scrollWidth-main.clientWidth))
  const parse=(c:string)=>{const n=c.match(/[\d.]+/g)?.map(Number)??[0,0,0,0];const k=c.startsWith('color(')?255:1;return [n[0]*k,n[1]*k,n[2]*k,n[3]??1]}
  const over=(a:number[],b:number[])=>[0,1,2].map(i=>a[i]*a[3]+b[i]*(1-a[3])).concat(1)
  const light=(c:number[])=>{const [r,g,b]=c.map(v=>{v/=255;return v<=.03928?v/12.92:((v+.055)/1.055)**2.4});return .2126*r+.7152*g+.0722*b}
  for(const el of main.querySelectorAll<HTMLElement>('*')){
    const style=getComputedStyle(el)
    if(!el.checkVisibility({opacityProperty:true,visibilityProperty:true}))continue
    if(el.matches('button,input,select,textarea,a[href]')&&!el.innerText?.trim()&&!el.getAttribute('aria-label')&&!el.getAttribute('aria-labelledby')&&!(el as HTMLInputElement).labels?.length)list.push('no name: '+el.outerHTML.slice(0,90))
    if(el.classList.contains('srOnly'))continue
    const text=[...el.childNodes].filter(n=>n.nodeType===3).map(n=>n.textContent!.trim()).join('')
    if(!text)continue
    const card=el.closest('.panel,dialog,aside,.titlebar')
    if(card&&style.overflowX==='visible'){const range=document.createRange();range.selectNodeContents(el);const r=range.getBoundingClientRect(),c=card.getBoundingClientRect();let clipped=false;for(let e=el.parentElement;e&&e!==card;e=e.parentElement)if(getComputedStyle(e).overflowX!=='visible')clipped=true;if(!clipped&&(r.right>c.right+1||r.left<c.left-1))list.push('sticks out: '+text.slice(0,40))}
    if(style.overflowX==='hidden'&&style.textOverflow!=='ellipsis'&&el.scrollWidth>el.clientWidth+2)list.push('cut off: '+text.slice(0,40))
    if(el.closest(':disabled,[aria-disabled=true]'))continue
    const layers:number[][]=[];let picture=false,fade=1
    for(let e:HTMLElement|null=el;e;e=e.parentElement){const s=getComputedStyle(e);fade*=Number(s.opacity);if(s.backgroundImage.includes('gradient')||s.backgroundImage.includes('url')){if(e!==document.body&&e!==document.documentElement&&!e.classList.contains('shell'))picture=true}layers.push(parse(s.backgroundColor));if(layers.at(-1)![3]===1)break}
    if(picture||el.closest('.focusCard'))continue
    let back=document.documentElement.dataset.theme==='light'?[245,245,248,1]:[15,15,20,1]
    for(const layer of layers.reverse())back=over(layer,back)
    const ink=parse(style.color);ink[3]*=fade
    const a=light(over(ink,back)),b=light(back),ratio=(Math.max(a,b)+.05)/(Math.min(a,b)+.05)
    const size=parseFloat(style.fontSize),large=size>=24||size>=18.6&&Number(style.fontWeight)>=700
    if(ratio<(large?3:4.5))list.push('contrast '+ratio.toFixed(1)+': '+text.slice(0,40)+' ('+el.className+')')
  }
  return [...new Set(list)]
 })
}
