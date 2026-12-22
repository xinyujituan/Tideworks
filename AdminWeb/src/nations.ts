import type { Room } from './data'

// Stored faction numbers only acquire their meaning from the simulation rules.
export const countries = ['中国', '美国', '俄罗斯', '英国', '法国', '德国', '日本', '印度', '韩国', '瑞典', '巴西', '土耳其', '乌克兰'] as const
const oldFactions = ['灰堤工联', '逐风协约'] as const
const historic = new Set(['', '1.0.0', '1.1.0', '1.1.1', '1.2.0', '1.2.1', '1.2.2', '1.2.3', '1.3.0', '1.3.1', '1.4.0', '1.4.1'])
const national = new Set(['1.5.0', '1.6.0', '1.7.0', '1.8.0', '1.9.0', '1.10.0', '1.10.1', '1.11.0', '1.12.0', '1.12.1', '1.13.0', '1.14.0'])
export const nationRules = (rules?:string) => national.has(rules ?? '')
export function nationName(id:number, rules?:string) {
  if (!Number.isInteger(id) || id < 0) return '编号无效'
  if (nationRules(rules)) return id === 12 && rules !== '1.14.0' ? '编号无效' : countries[id] ?? '编号无效'
  if (!historic.has(rules ?? '')) return '版本未知'
  return oldFactions[id] ?? '编号无效'
}
export function sideName(team:number, free?:boolean) {
  return Number.isInteger(team) && team>=0 && team<8 ? (free ? '同盟 ' : '队伍 ')+(team+1) : '队号无效'
}
export function playerNation(room:Room, playerId:string) {
  const seat=room.seats.find(s=>!s.ai && s.playerId===playerId)
  return seat ? nationName(seat.faction,room.rules)+' · '+sideName(seat.team,room.freeAlliance) : ''
}
export type NationTotal = { faction:number; picks:number; wins:number; draws:number }
export function nationTotals(rows?: NationTotal[]) {
  if (!Array.isArray(rows)) return []
  const found=new Map<number,NationTotal>()
  for (const s of rows) {
    if (!s || !Number.isInteger(s.faction) || s.faction<0 || s.faction>=countries.length || found.has(s.faction) ||
        [s.picks,s.wins,s.draws].some(x=>!Number.isSafeInteger(x) || x<0) || s.wins+s.draws>s.picks) return []
    found.set(s.faction,s)
  }
  return countries.map((name,faction)=>({name,...(found.get(faction) ?? {faction,picks:0,wins:0,draws:0})}))
    .sort((a,b)=>b.picks-a.picks || a.faction-b.faction)
}
