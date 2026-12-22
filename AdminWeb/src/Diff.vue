<script setup lang="ts">
import { computed } from 'vue'
import { levels, maps, phases, roles, full } from './data'
import type { Role } from './data'
import { goal, roomResult, scoreText } from './competition'
import { nationName, sideName } from './nations'
import type { ScoreSource } from './competition'
const props = defineProps<{ before?: unknown; after?: unknown; all?: boolean; left?: string; right?: string }>()
const labels: Record<string, string> = {
  revision: '配置版本', announcement: '公告', maintenanceFrom: '维护开始', maintenanceUntil: '维护结束',
  minimumVersion: '最低版本', maps: '地图池', maxSeats: '房间上限', startingCredits: '初始资源',
  maxAiDifficulty: 'AI 难度上限', name: '名称', role: '角色', id: '编号', active: '启用',
  capacity: '接局上限', draining: '停接', state: '状态', players: '玩家', bannedUntil: '封禁至',
  matchId: '对局编号', text: '内容', reference: '关联编号', session: '会话', banned: '封禁',
  minutes: '时长（分钟）', until: '有效期', value: '记录', maintenance: '维护中',
  region: '区域', version: '版本', address: '地址', healthy: '节点就绪', running: '已占用', reserved: '已预留',
  cpuPercent: 'CPU（%）', memoryMb: '内存（MB）', networkKbps: '网络（kbps）', stepMs: '每步耗时（ms）',
  timeoutPercent: '超时率（%）', lastBeat: '最近心跳', warning: '告警', maxCapacity: '机器容量',
  rules: '模拟规则', compatible: '可接当前版本', stepP99Ms: '模拟 P99（ms）', waitP99Ms: '等待 P99（ms）',
  unitUsed: '模拟预算已占用', unitBudget: '模拟预算上限', entities: '存活实体',
  account: '脱敏账号', online: '在线', createdAt: '创建时间', lastLogin: '最近登录',
  matches: '比赛场次', wins: '胜场', roomId: '房间', isTest: '测试账号', player: '玩家',
  nodeId: '节点', map: '地图', seats: '阵容', queuedAt: '排队开始', startedAt: '对局开始',
  victory: '胜利规则', teamScores: '潮线比分', scoreTarget: '目标分数',
  queuePosition: '排队顺位', queueReason: '排队原因', unitCost: '所需预算（点）',
  endedAt: '对局结束', result: '结果', replayAvailable: '有回放', canAbort: '可终止',
  playerId: '玩家 ID', team: '队伍', faction: '国家或旧阵营', freeAlliance: '自由结盟', ai: '电脑', ready: '已准备',
  title: '游戏名称', genre: '类型', description: '游戏简介', displayOrder: '展示顺序', available: '入口状态'
}
function record(x: unknown): Record<string, unknown> {
  if (x == null) return {}
  if (typeof x !== 'object' || Array.isArray(x)) return { value: x }
  const { player, ...rest } = x as Record<string, unknown>
  return player && typeof player === 'object' ? { ...player, ...rest } : x as Record<string,unknown>
}
const rows = computed(() => {
  const a = record(props.before)
  const b = record(props.after)
  return Array.from(new Set([...Object.keys(a),...Object.keys(b)]))
    .filter(k => props.all || JSON.stringify(a[k]) !== JSON.stringify(b[k]))
    .map(k => ({ key: labels[k] || k, left: show(k, a[k], a), right: show(k, b[k], b) }))
})
function show(k: string, v: unknown, parent?: Record<string,unknown>): string {
  if (v == null || v === '') return '—'
  if (k === 'victory' && typeof v === 'number') return goal(v)
  if (k === 'result' && typeof v === 'string') return roomResult({ result:v, freeAlliance:parent?.freeAlliance===true })
  if (k === 'scoreTarget') return v ? v+' 分' : '—'
  if (k === 'teamScores' && parent) return scoreText(parent as ScoreSource) || '—'
  if (k === 'available' && typeof v === 'boolean') return v ? '开放' : '暂停启动'
  if (k === 'description') return String(v)
  if (typeof v === 'boolean') return v ? '是' : '否'
  if (Array.isArray(v)) {
    if (k === 'maps') return v.map(i => maps[i] ?? '地图 '+i).join('、')
    if (k === 'seats') return v.map(s => [
      s.name || '电脑',
      Number.isInteger(s.faction) ? nationName(s.faction, typeof parent?.rules === 'string' ? parent.rules : undefined) : '',
      sideName(s.team, parent?.freeAlliance===true)
    ].filter(Boolean).join(' · ')).join('\n')
    if (k === 'players') return v.map(id => id || '电脑席位').join('\n') || '—'
    return v.join('、')
  }
  if (k === 'map') return maps[Number(v)] ?? String(v)
  if (k === 'unitBudget' && v === 0) return '未设上限'
  if (k === 'role') return roles[v as Role] || String(v)
  if (k === 'maxAiDifficulty') return levels[Number(v)]
  if (k === 'state') return v === 'closed' ? '关闭' : phases[String(v)] || String(v)
  if (k === 'session' && v === 'revoked') return '已撤销'
  if (typeof v === 'string' && /^\d{4}-\d{2}-\d{2}T/.test(v)) return full(v)
  if (typeof v === 'object') return Object.entries(v).map(([field,value]) =>
    (labels[field] || field) + '　' + show(field,value)).join('\n')
  if (typeof v === 'number' && !Number.isInteger(v)) return v.toFixed(3)
  return String(v)
}
</script>
<template>
  <div class="diff" v-if="rows.length">
    <div class="diff-row head"><span>变更项</span><span>{{left || '变更前'}}</span><span>{{right || '变更后'}}</span></div>
    <div class="diff-row" v-for="row in rows" :key="row.key"><span>{{row.key}}</span><span>{{row.left}}</span><span>{{row.right}}</span></div>
  </div>
  <p v-else class="note">无字段变更</p>
</template>
