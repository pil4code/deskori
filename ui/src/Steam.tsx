import {useEffect,useState} from 'react'
import {Gamepad2} from 'lucide-react'
import {rpc,toast,useHub} from './bridge'
import {Empty,Form,Loading,Modal,SearchBox} from './shared'
type Game={appId:number;name:string}

export function SteamDialog(){
 const {state}=useHub()
 const [games,setGames]=useState<Game[]|null>(null)
 const [query,setQuery]=useState(''),[picked,setPicked]=useState<number[]>([])
 const [error,setError]=useState('')
 useEffect(()=>{
   void rpc<Game[]>('steam.list').then(setGames).catch(e=>setError(e.message))
 },[])
 const list=games?.filter(x=>x.name.toLowerCase().includes(query.toLowerCase().trim()))
 async function submit(){
   if(!picked.length)throw new Error('Choose a game to add.')
   await rpc('steam.add',{ids:picked})
   toast(picked.length===1?'Game added':picked.length+' games added')
 }
 return <Modal title="Add from Steam" wide>
  <Form submit={'Add selected ('+picked.length+')'} onSave={submit}>
   <p className="description">Choose shortcuts from local Steam manifests. Launching a game opens it through Steam.</p>
   {error?<p className="errorText">{error}</p>:!games?<Loading label="Checking local Steam libraries"/>:
    !games.length?<Empty icon={Gamepad2} title="No local Steam games found" sub="You can still use Add app to select an executable." compact/>:<>
     <SearchBox placeholder="Find a Steam game" value={query} set={setQuery}/>
     <div className="steamList">
      {list?.map(game=>{
        const linked=state.shortcuts.some(x=>x.target==='steam://rungameid/'+game.appId)
        const chosen=picked.includes(game.appId)
        return <label key={game.appId} className="steamGame">
         <input type="checkbox" checked={linked||chosen} disabled={linked} onChange={()=>setPicked(chosen?picked.filter(id=>id!==game.appId):[...picked,game.appId])}/>
         <span className="grow">{game.name}</span><small>{linked?'Added':'Steam'}</small>
        </label>
      })}
      {!list?.length&&<p>No matching games</p>}
     </div>
    </>}
  </Form>
 </Modal>
}
