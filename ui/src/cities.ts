/** City, country and time zone. The browser knows the rules of each zone, including summer time. */
const list=`Abu Dhabi|United Arab Emirates|Asia/Dubai
Accra|Ghana|Africa/Accra
Addis Ababa|Ethiopia|Africa/Addis_Ababa
Adelaide|Australia|Australia/Adelaide
Algiers|Algeria|Africa/Algiers
Almaty|Kazakhstan|Asia/Almaty
Amman|Jordan|Asia/Amman
Amsterdam|Netherlands|Europe/Amsterdam
Anchorage|United States|America/Anchorage
Ankara|Türkiye|Europe/Istanbul
Athens|Greece|Europe/Athens
Atlanta|United States|America/New_York
Auckland|New Zealand|Pacific/Auckland
Baghdad|Iraq|Asia/Baghdad
Baku|Azerbaijan|Asia/Baku
Bangkok|Thailand|Asia/Bangkok
Barcelona|Spain|Europe/Madrid
Beijing|China|Asia/Shanghai
Beirut|Lebanon|Asia/Beirut
Belgrade|Serbia|Europe/Belgrade
Berlin|Germany|Europe/Berlin
Bogotá|Colombia|America/Bogota
Boston|United States|America/New_York
Brasília|Brazil|America/Sao_Paulo
Brisbane|Australia|Australia/Brisbane
Brussels|Belgium|Europe/Brussels
Bucharest|Romania|Europe/Bucharest
Budapest|Hungary|Europe/Budapest
Buenos Aires|Argentina|America/Argentina/Buenos_Aires
Cairo|Egypt|Africa/Cairo
Calgary|Canada|America/Edmonton
Cape Town|South Africa|Africa/Johannesburg
Caracas|Venezuela|America/Caracas
Casablanca|Morocco|Africa/Casablanca
Chicago|United States|America/Chicago
Colombo|Sri Lanka|Asia/Colombo
Copenhagen|Denmark|Europe/Copenhagen
Dakar|Senegal|Africa/Dakar
Dallas|United States|America/Chicago
Delhi|India|Asia/Kolkata
Denver|United States|America/Denver
Detroit|United States|America/Detroit
Dhaka|Bangladesh|Asia/Dhaka
Doha|Qatar|Asia/Qatar
Dubai|United Arab Emirates|Asia/Dubai
Dublin|Ireland|Europe/Dublin
Edinburgh|United Kingdom|Europe/London
Frankfurt|Germany|Europe/Berlin
Geneva|Switzerland|Europe/Zurich
Guatemala City|Guatemala|America/Guatemala
Halifax|Canada|America/Halifax
Hanoi|Vietnam|Asia/Ho_Chi_Minh
Havana|Cuba|America/Havana
Helsinki|Finland|Europe/Helsinki
Ho Chi Minh City|Vietnam|Asia/Ho_Chi_Minh
Hong Kong|China|Asia/Hong_Kong
Honolulu|United States|Pacific/Honolulu
Houston|United States|America/Chicago
Islamabad|Pakistan|Asia/Karachi
Istanbul|Türkiye|Europe/Istanbul
Jakarta|Indonesia|Asia/Jakarta
Jerusalem|Israel|Asia/Jerusalem
Johannesburg|South Africa|Africa/Johannesburg
Kabul|Afghanistan|Asia/Kabul
Karachi|Pakistan|Asia/Karachi
Kathmandu|Nepal|Asia/Kathmandu
Kuala Lumpur|Malaysia|Asia/Kuala_Lumpur
Kuwait City|Kuwait|Asia/Kuwait
Kyiv|Ukraine|Europe/Kiev
Lagos|Nigeria|Africa/Lagos
Las Vegas|United States|America/Los_Angeles
Lima|Peru|America/Lima
Lisbon|Portugal|Europe/Lisbon
London|United Kingdom|Europe/London
Los Angeles|United States|America/Los_Angeles
Luxembourg|Luxembourg|Europe/Luxembourg
Madrid|Spain|Europe/Madrid
Manila|Philippines|Asia/Manila
Melbourne|Australia|Australia/Melbourne
Mexico City|Mexico|America/Mexico_City
Miami|United States|America/New_York
Milan|Italy|Europe/Rome
Montevideo|Uruguay|America/Montevideo
Montreal|Canada|America/Toronto
Moscow|Russia|Europe/Moscow
Mumbai|India|Asia/Kolkata
Munich|Germany|Europe/Berlin
Nairobi|Kenya|Africa/Nairobi
New York|United States|America/New_York
Oslo|Norway|Europe/Oslo
Ottawa|Canada|America/Toronto
Panama City|Panama|America/Panama
Paris|France|Europe/Paris
Perth|Australia|Australia/Perth
Philadelphia|United States|America/New_York
Phoenix|United States|America/Phoenix
Prague|Czechia|Europe/Prague
Reykjavík|Iceland|Atlantic/Reykjavik
Riga|Latvia|Europe/Riga
Rio de Janeiro|Brazil|America/Sao_Paulo
Riyadh|Saudi Arabia|Asia/Riyadh
Rome|Italy|Europe/Rome
San Francisco|United States|America/Los_Angeles
San José|Costa Rica|America/Costa_Rica
Santiago|Chile|America/Santiago
São Paulo|Brazil|America/Sao_Paulo
Seattle|United States|America/Los_Angeles
Seoul|South Korea|Asia/Seoul
Shanghai|China|Asia/Shanghai
Singapore|Singapore|Asia/Singapore
Sofia|Bulgaria|Europe/Sofia
St. John's|Canada|America/St_Johns
Stockholm|Sweden|Europe/Stockholm
Sydney|Australia|Australia/Sydney
Taipei|Taiwan|Asia/Taipei
Tallinn|Estonia|Europe/Tallinn
Tashkent|Uzbekistan|Asia/Tashkent
Tbilisi|Georgia|Asia/Tbilisi
Tehran|Iran|Asia/Tehran
Tokyo|Japan|Asia/Tokyo
Toronto|Canada|America/Toronto
Tunis|Tunisia|Africa/Tunis
Vancouver|Canada|America/Vancouver
Vienna|Austria|Europe/Vienna
Vilnius|Lithuania|Europe/Vilnius
Warsaw|Poland|Europe/Warsaw
Washington, D.C.|United States|America/New_York
Wellington|New Zealand|Pacific/Auckland
Winnipeg|Canada|America/Winnipeg
Yangon|Myanmar|Asia/Yangon
Zagreb|Croatia|Europe/Zagreb
Zurich|Switzerland|Europe/Zurich`
export type City={name:string;country:string;zone:string}
export const cities:City[]=list.split('\n').map(line=>{const [name,country,zone]=line.split('|');return {name,country,zone}})
const flat=(text:string)=>text.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase()
/** "sao" finds São Paulo. Names come before countries. */
export function findCities(text:string):City[]{
 const q=flat(text.trim())
 if(!q)return cities
 const rank=(c:City)=>{const n=flat(c.name);return n.startsWith(q)?0:n.includes(q)?1:flat(c.country+' '+c.zone.replace(/[/_]/g,' ')).includes(q)?2:3}
 return cities.map(c=>({c,r:rank(c)})).filter(x=>x.r<3).sort((a,b)=>a.r-b.r).map(x=>x.c)
}
const formats=new Map<string,Intl.DateTimeFormat>()
/** Minutes that a zone is ahead of UTC at that moment. */
export function offset(at:number,zone:string){
 let format=formats.get(zone)
 if(!format)formats.set(zone,format=new Intl.DateTimeFormat('en-US',{timeZone:zone,hourCycle:'h23',year:'numeric',month:'numeric',day:'numeric',hour:'numeric',minute:'numeric'}))
 const p=Object.fromEntries(format.formatToParts(at).map(x=>[x.type,+x.value]))
 return Math.round((Date.UTC(p.year,p.month-1,p.day,p.hour,p.minute)-Math.floor(at/60000)*60000)/60000)
}
/** The clock of a zone, next to the clock here: minutes ahead, days ahead and the hour there. */
export function compare(at:number,zone:string,here=-new Date(at).getTimezoneOffset()){
 const there=offset(at,zone),day=(shift:number)=>Math.floor((at+shift*60000)/86400000)
 return {ahead:there-here,days:day(there)-day(here),hour:new Date(at+there*60000).getUTCHours()}
}
export function aheadText(minutes:number){
 if(!minutes)return 'Same time as here'
 const n=Math.abs(minutes),h=Math.floor(n/60),m=n%60
 return [h&&h+(h===1?' hour':' hours'),m&&m+' min'].filter(Boolean).join(' ')+(minutes>0?' ahead':' behind')
}
