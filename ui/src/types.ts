export type Page = 'home'|'sound'|'devices'|'performance'|'network'|'gaming'|'reminders'|'focus'|'notes'|'alerts'|'settings'
export type Accent = 'iris'|'aqua'|'blue'|'peach'|'pink'
export type Preferences = {
  closeToTray:boolean; banners:boolean; deviceAlerts:boolean; quiet:boolean; hotkey:boolean
  use24Hour:boolean; reducedMotion:boolean; accent:Accent; theme:'dark'|'light'|'system'
  focusMinutes:number; breakMinutes:number
}
export type Reminder = {id:string;title:string;due:string;repeat:'none'|'daily'|'weekdays'|'weekly';done:boolean;fired:boolean;snoozeUntil:string|null}
export type Note = {id:string; title:string;body:string;pinned:boolean;updated:string}
export type AppAlert = {id:string;kind:string;title:string;body:string;at:string;related?:string;read:boolean}
export type Clock = {mode:'focus'|'break';seconds:number;remaining:number;end:string|null}
export type Preset = {id:string; name:string; color:Accent; scheme:string|null; volume:number|null; micMute:true|null; quiet:boolean|null; keepAwake:boolean}
export type Shortcut = {id:string;name:string;target:string;profileId:string|null;icon:string|null}
export type RestorePoint = {profileId:string;scheme:string|null;volume:number|null;micMute:boolean|null;quiet:boolean;wasAwake:boolean;started:string}
export type Workspace = {
  settings:Preferences; reminders:Reminder[]; notes:Note[]; alerts:AppAlert[]; clock:Clock|null
  sessions:{mode:string; seconds:number; at:string}[]; pins:string[]; pinNames:Record<string,string>; shortcuts:Shortcut[]
  presets:Preset[]; active:RestorePoint|null
}
export type Runtime = {awake:boolean;startup:boolean;maximized:boolean;packaged:boolean;version:string}
export type Disk = {root:string;name:string;total:number;free:number;format:string;type:string}
export type Adapter = {name:string;description:string;kind:string;speed:number;addresses:string[];dns:string[];gateway:string|null;received:number;sent:number}
export type Host = {computer:string;os:string;cpu:string;threads:number;gpus:string[];disks:Disk[];plans:{id:string;name:string;current:boolean}[]}
export type Sample = {at:string;cpu:number|null;gpu:number|null;ram:number;available:number;down:number;up:number;uptime:number;adapters:Adapter[];scheme:string|null;battery:number|null;plugged:boolean}
export type Task = {name:string;instances:number;memory:number;cpu:number}
export type Endpoint = {id:string;name:string;input:boolean;primary:boolean;volume:number;muted:boolean}
export type Channel = {id:string;name:string;active:boolean;volume:number;muted:boolean}
export type Audio = {devices:Endpoint[];sessions:Channel[];error?:string}
export type Hardware = {id:string;name:string;className:string;group:string;maker:string;location:string;driver:string;problem:number|null}
export type Inbox = {status:'allowed'|'portable'|'ask'|'denied'|'unavailable';items:{id:number;app:string;title:string;body:string;at:string}[]}
export type Dialog =
  | {kind:'search'|'add'|'customize'|'restore'|'steam'|'licenses'}
  | {kind:'reminder'; item?:Reminder; title?:string}
  | {kind:'note'; item?:Note}
  | {kind:'device';item:Hardware}
  | {kind:'preset';item?:Preset}
  | {kind:'shortcut';item:Shortcut}
  | {kind:'confirm'; title:string;body:string;action:string;ok:()=>Promise<unknown>;destructive?:boolean}
export type Widget = 'metrics'|'sound'|'focus'|'controls'|'reminders'|'pins'
