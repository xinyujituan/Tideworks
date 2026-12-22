import type { Room } from './data'
import { sideName, type NationTotal } from './nations'

export const modes = ['摧毁指挥核心', '清除全部建筑', '潮线争夺']
export function goal(victory?: number) {
  return victory == null ? '未记录规则' : modes[victory] ?? '未识别规则'
}
export type TeamScore = { team: number; value: number }
export type ScoreSource = Pick<Room,'victory'|'seats'|'state'|'teamScores'|'scoreTarget'|'freeAlliance'>

// Team numbers need not be consecutive. Never infer a winner from the bar
// length. A core loss or surrender can take precedence over the score.
export function scores(room: ScoreSource): TeamScore[] {
  if (room.victory !== 2 || !['running','settling','finished'].includes(room.state)) return []
  const values = room.teamScores
  if (!Array.isArray(values) || !Array.isArray(room.seats)) return []
  const teams = Array.from(new Set(room.seats.map(s => s.team))).sort((a,b) => a-b)
  if (teams.length !== 2 || teams.some(t => !Number.isInteger(t) || t < 0 || t > 7 ||
      !Number.isSafeInteger(values[t]) || values[t]<0 || (room.scoreTarget && values[t]>room.scoreTarget))) return []
  return teams.map(team => ({ team, value:values[team] }))
}
export function scoreText(room: ScoreSource) {
  return scores(room).map(v => sideName(v.team, room.freeAlliance)+' · '+v.value+' 分').join('　')
}

// Old snapshots and current admin responses can use different result labels.
export function seatResult(result?: string, state?: string) {
  if (state === 'void' || result === 'void') return '作废'
  if (result === 'win') return '胜'
  if (result === 'loss') return '负'
  if (result === 'draw') return '平'
  return result || '—'
}
export function roomResult(room: Pick<Room,'result'|'freeAlliance'>) {
  const value = room.result || ''
  return room.freeAlliance ? value.replace(/^队伍 ([1-8]) 胜$/, '同盟 $1 胜') : value
}

export type Standing = {
  rank:number; id:string; name:string; matches:number; wins:number; losses:number; draws:number; latest:string
}
export type Table = {
  first:string|null; today:string; victory:number; map?:number; testAccounts:boolean; finished:number
  players:number; total:number; items:Standing[]; nations?:NationTotal[]
}
