import type { Policy } from './data'

type Key = Exclude<keyof Policy, 'revision'>
export type Group = { name: string; keys: Key[] }

// A maintenance period is atomic. Taking one administrator's start and another
// administrator's end could schedule a period that neither of them selected.
export const groups: Group[] = [
  { name: '大厅公告', keys: ['announcement'] },
  { name: '维护时段', keys: ['maintenanceFrom','maintenanceUntil'] },
  { name: '最低版本', keys: ['minimumVersion'] },
  { name: '地图池', keys: ['maps'] },
  { name: '初始资源', keys: ['startingCredits'] },
  { name: '最大席位', keys: ['maxSeats'] },
  { name: 'AI 难度上限', keys: ['maxAiDifficulty'] }
]

// Mirror server normalization so toggling a map back on or typing the same
// timestamp in local time cannot cause a false conflict or a no-op publish.
function canonical(p: Policy, key: Key) {
  if (key === 'maps') return [...p.maps].sort((a,b) => a-b).join(',')
  if (key === 'announcement') return p.announcement.trim()
  if (key === 'maintenanceFrom' || key === 'maintenanceUntil') {
    const value = p[key]
    return value ? Date.parse(value) : null
  }
  return p[key]
}

export function same(a: Policy, b: Policy, group?: Group): boolean {
  if (!group) return groups.every(g => same(a,b,g))
  return group.keys.every(key => canonical(a,key) === canonical(b,key))
}
