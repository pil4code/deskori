export type Page = 'tasks'|'storage'|'tidy'|'recorder'|'usage'|'bills'|'windows'|'files'|'text'|'captures'|'habits'|'clock'|'home'|'sound'|'devices'|'performance'|'network'|'gaming'|'displays'|'care'|'automation'|'clipboard'|'tools'|'reminders'|'focus'|'notes'|'alerts'|'settings'
export type Accent = 'iris'|'aqua'|'blue'|'peach'|'pink'
export type Preferences = {
  closeToTray:boolean; banners:boolean; deviceAlerts:boolean; quiet:boolean; hotkey:boolean
  use24Hour:boolean; reducedMotion:boolean; accent:Accent; theme:'dark'|'light'|'system'
  focusMinutes:number; breakMinutes:number; clipboardHistory:boolean; clipboardImages:boolean; hotkeys:HotkeyName[]|null
  favorites?:string[]|null; widgets?:string[]|null; tiles?:string[]|null; healthAlerts?:boolean
}
export type HotkeyName='clipboard'|'capture'|'color'|'mic'|'text'|'record'|'winLeft'|'winRight'|'winFull'|'winCenter'
export type WindowLayout={id:string;name:string;saved:string;windows:{app:string;name:string;title:string}[]}
export type Rule={id:string;name:string;enabled:boolean;when:'app'|'time'|'device'|'away'|'battery'|'start';value:string;do:'profile'|'quiet'|'loud'|'awake'|'mic'|'volume'|'brightness'|'focus'|'notify'|'layout'|'open'|'sleep';target:string;undo:boolean;days:number[]|null}
export type Clip={id:string;text:string;length:number;at:string;pinned:boolean;app:string|null;image?:{width:number;height:number;preview:string}|null}
export type NowPlaying={app:string;title:string;artist:string;playing:boolean;canNext:boolean;canPrevious:boolean;position:number;duration:number;art:string|null}
export type DisplayMode={width:number;height:number;hz:number}
export type Display={id:string;name:string;primary:boolean;current:DisplayMode;modes:DisplayMode[];brightness:number|null}
export type StartApp={id:string;name:string}
export type StartupApp={id:string;name:string;command:string;enabled:boolean;editable:boolean;source:string}
export type CleanupItem={key:string;name:string;detail:string;bytes:number;files:number}
export type InstalledApp={name:string;version:string;publisher:string;size:number;installed:string}
export type DriveHealth={name:string;kind:string;health:string;size:number}
export type BigFile={path:string;size:number;modified:string}
export type Reminder = {id:string;title:string;due:string;repeat:'none'|'daily'|'weekdays'|'weekly';done:boolean;fired:boolean;snoozeUntil:string|null;at?:string|null}
export type Note = {id:string; title:string;body:string;pinned:boolean;updated:string}
export type TidyRule = {id:string;when:'name'|'ending'|'older'|'larger';value:string;to:string;folder?:string|null;enabled:boolean}
export type Sticky = {id:string;color:Accent;front:boolean}
export type Snippet = {id:string;name:string;text:string;group:string;pinned:boolean}
export type AppAlert = {id:string;kind:string;title:string;body:string;at:string;related?:string;read:boolean}
export type Clock = {mode:'focus'|'break';seconds:number;remaining:number;end:string|null}
export type Preset = {id:string; name:string; color:Accent; scheme:string|null; volume:number|null; micMute:true|null; quiet:boolean|null; keepAwake:boolean; brightness?:number|null}
export type Habit = {id:string;name:string;icon:string;accent:Accent;plans:{from:string;days:number[];target:number}[];log:Record<string,number>;nudge:string|null;archived:boolean}
export type Interval='none'|'daily'|'days2'|'weekdays'|'weekly'|'weeks2'|'monthly'
export type Todo = {id:string;title:string;note:string;due:string|null;planned:string|null;important:boolean;list:string;steps:{id:string;text:string;done:boolean}[];repeat:Interval;monthDay:number|null;done:string|null;next:string|null}
export type BillPayment = {due:string;on:string;amount:number;currency:string;skipped:boolean}
export type Bill = {id:string;name:string;amount:number;currency:string;repeat:'once'|'weekly'|'monthly'|'quarterly'|'yearly';next:string|null;day:number;category:string;accent:Accent;note:string;trial:string|null;remind:number|null;auto:boolean;paused:boolean;history:BillPayment[]|null}
export type Countdown = {id:string;name:string;seconds:number;remaining:number;end:string|null;repeat:boolean;finished:string|null}
export type StopClock = {since:string|null;before:number;laps:number[]|null}
export type Shortcut = {id:string;name:string;target:string;profileId:string|null;icon:string|null}
export type RestorePoint = {profileId:string;scheme:string|null;volume:number|null;micMute:boolean|null;quiet:boolean;wasAwake:boolean;started:string;brightness?:Record<string,number>|null}
export type Workspace = {
  settings:Preferences; reminders:Reminder[]; notes:Note[]; stickies?:Sticky[]; alerts:AppAlert[]; clock:Clock|null
  sessions:{mode:string; seconds:number; at:string}[]; pins:string[]; pinNames:Record<string,string>; shortcuts:Shortcut[]
  rules:Rule[]; colors:string[]; presets:Preset[]; active:RestorePoint|null; layouts?:WindowLayout[]; snippets:Snippet[]
  recorder:RecorderChoices; habits:Habit[]; tasks:{items:Todo[]}; clocks:{timers:Countdown[];cities:string[];watch:StopClock}
  bills:{items:Bill[];currency:string}
  tidy:{suggest:boolean;most:number;rules:TidyRule[]}
}
export type Runtime = {awake:boolean;startup:boolean;maximized:boolean;packaged:boolean;firstRun?:boolean;sleepTimer?:{action:'sleep'|'shutdown';at:string}|null;version:string}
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
export type RecorderChoices={fps:30|60;quality:'small'|'normal'|'high';pointer:boolean;sound:boolean;mic:boolean}
/** What the recorder is doing. `since` is when `before` milliseconds had been recorded, or null while it stands still. */
export type Tape={phase:'idle'|'starting'|'recording'|'paused'|'saving';title:string;voice:boolean;sound:boolean;mic:boolean;low:boolean;locked:boolean;before:number;since:number|null;trim:{name:string;percent:number}|null}
export type Dialog =
  | {kind:'search'|'add'|'customize'|'restore'|'steam'|'licenses'}
  | {kind:'shot'; name:string}
  | {kind:'rule'; item?:Rule}
  | {kind:'layout'; item?:WindowLayout}
  | {kind:'keepMode'; seconds:number}
  | {kind:'welcome'}
  | {kind:'reminder'; item?:Reminder; title?:string; due?:Date}
  | {kind:'note'; item?:Note}
  | {kind:'habit'; item?:Habit}
  | {kind:'task'; item?:Todo; today?:boolean}
  | {kind:'taskList'; name:string}
  | {kind:'bill'; item?:Bill; idea?:Partial<Bill>}
  | {kind:'city'}
  | {kind:'snippet'; item?:Snippet}
  | {kind:'tidyRule'; item?:TidyRule}
  | {kind:'device';item:Hardware}
  | {kind:'preset';item?:Preset}
  | {kind:'shortcut';item:Shortcut}
  | {kind:'confirm'; title:string;body:string;action:string;ok:()=>Promise<unknown>;destructive?:boolean}
export type Widget = 'metrics'|'media'|'sound'|'focus'|'controls'|'reminders'|'habits'|'tasks'|'pins'
