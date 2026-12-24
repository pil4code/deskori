export type Sums={sha256:string;sha1:string;md5:string}
export const sumNames:[keyof Sums,string][]=[['sha256','SHA-256'],['sha1','SHA-1'],['md5','MD5']]
/** Finds a checksum in pasted text such as "SHA256: AB CD…" or "abcd…  file.iso", and says which of ours it equals. */
export function compareSums(text:string,sums:Sums):{kind:'empty'|'unknown'}|{kind:'match'|'different';name:string}{
 if(!text.trim())return {kind:'empty'}
 const whole=text.replace(/[\s:-]/g,''),words=text.split(/[^0-9a-z]+/i)
 for(const [key,name] of sumNames){
   const size=sums[key].length
   // A pasted list can hold the checksums of several files. Ours may be any of them.
   const all=[whole,...words].filter(w=>w.length===size&&/^[0-9a-f]+$/i.test(w))
   const found=all.find(w=>w.toLowerCase()===sums[key])??all[0]
     // Pairs with spaces or colons, after an optional label.
     ??text.match(new RegExp('(?:^|[^0-9a-f])((?:[0-9a-f]{2}[ :-]){'+(size/2-1)+'}[0-9a-f]{2})\\s*$','i'))?.[1].replace(/[^0-9a-f]/gi,'')
   if(found)return {kind:found.toLowerCase()===sums[key]?'match':'different',name}
 }
 return {kind:'unknown'}
}
