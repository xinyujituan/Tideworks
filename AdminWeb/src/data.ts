import { computed, onMounted, onUnmounted, reactive, ref, shallowRef, watch } from 'vue'

export const roles = {
  reader: '只读', support: '客服', operator: '运营', engineer: '运维', root: '超级管理员'
}
export type Role = keyof typeof roles
export const roleLimits: Record<Role, string> = {
  reader: '可查看脱敏玩家列表，不可读取个人档案或执行变更。',
  support: '可查看玩家档案、处理处罚和申诉、发送通知、解散等待房间及下载回放。',
  operator: '可开放或暂停游戏入口，发布和回滚入口配置、公告、维护、版本门槛、地图池、AI 及新房间规则。',
  engineer: '可停接、恢复、调整容量、处理等待与异常房间及下载回放。',
  root: '可执行全部管理操作，包括委派权限、撤销会话和查看审计日志。请核对接收人和授权范围。'
}
export const phases: Record<string, string> = {
  waiting: '等待中', queued: '排队中', reserved: '已预留', loading: '加载中',
  countdown: '倒计时', running: '对局中', settling: '结算中', finished: '已完成', void: '已作废'
}
export const actions: Record<string, string> = {
  'node.drain': '停止接新局', 'node.resume': '恢复接局', 'node.capacity': '调整接局上限',
  'room.dissolve': '解散房间', 'room.abort': '终止异常局',
  'player.kick': '踢下线', 'player.ban': '限时封禁', 'player.unban': '解除封禁',
  'player.notify': '发送系统通知', 'player.reply': '回复申诉', 'player.view': '查看玩家档案',
  'policy.publish': '发布配置', 'policy.rollback': '回滚配置',
  'platform.publish': '更新入口', 'platform.rollback': '恢复入口',
  platform: '启动统计', platformUsers: '查询启动明细', platformHistory: '入口变更记录',
  'access.invite': '邀请管理员', 'access.revokeInvite': '撤销邀请', 'access.role': '调整角色',
  'access.revoke': '撤销会话', 'access.disable': '停用账号', 'access.enable': '启用账号',
  enroll: '绑定验证器', activate: '激活账号', login: '管理员登录', logout: '管理员退出',
  replay: '下载回放', audit: '查询审计', access: '查看权限', players: '查询玩家', standings: '查询胜场榜'
}
export const outcomes: Record<string, string> = {
  success: '成功', pending: '待核对', denied: '已拒绝', rejected: '未执行', error: '异常'
}
const legacyMaps = ['盐港浅滩', '断帆潮门', '锈礁环港', '折光双堤', '云塔高地', '海眼回廊']
const legacySizes = [2, 2, 4, 4, 8, 8]
export const maps = reactive([...legacyMaps])
export const sizes = reactive([...legacySizes])
export const levels = ['关闭 AI', '简单', '普通', '困难']
export const results: Record<string, string> = { win: '胜利', loss: '落败', draw: '平局', void: '作废' }
export type User = { name: string; role: Role; expiresAt: string }
export type Session = {
  user: User | null; first: boolean; local: boolean; test: boolean; now: string; platform?: boolean
  standings?: boolean; mapStandings?: boolean; roomModes?: boolean
  mapNames?: string[]; mapCapacities?: number[]
}
export type NodeInfo = {
  id: string; region: string; version: string; address: string; healthy: boolean; draining: boolean
  capacity: number; maxCapacity: number; running: number; reserved: number; cpuPercent: number
  memoryMb: number; networkKbps: number; stepMs: number; timeoutPercent: number; lastBeat: string; warning: string
  rules?: string; compatible?: boolean; stepP99Ms?: number | null; waitP99Ms?: number | null
  unitUsed?: number; unitBudget?: number; entities?: number
}
export type Seat = { playerId: string; name: string; team: number; faction: number; ai: boolean; ready: boolean; result: string }
export type Room = {
  id: string; name: string; state: string; nodeId: string; matchId: string; map: number; createdAt: string
  queuedAt?: string; startedAt?: string; endedAt?: string; seats: Seat[]; result: string; warning: string
  replayAvailable: boolean; canAbort: boolean
  queuePosition?: number; queueReason?: string; unitCost?: number
  victory?: number; rules?: string; freeAlliance?: boolean; teamScores?: number[]; scoreTarget?: number
}
export type Snapshot = {
  nodes: NodeInfo[]; rooms: Room[]; online: number; active24h: number; starts24h: number; started24h: number
  disconnects24h: number; reconnects24h: number; humanSeats24h: number; finished24h: number; averageSeconds24h: number; errors24h: number
}
export type Sample = { at: string } & Record<string, number | string | boolean | null>
export type Trend = { seconds: number; values: Sample[] }
export type Page<T> = { items: T[]; total: number }
export type Player = {
  id: string; account: string; name: string; online: boolean; createdAt: string; lastLogin?: string; matches: number
  wins: number; bannedUntil?: string; roomId: string; isTest: boolean
}
export type Detail = {
  player: Player; logins: { at: string; success: boolean; device: string }[]; recent: Room[]
  games?: { id: string; title: string; launches: number; firstPlayed: string; lastPlayed: string }[] | null
  appeals: { id: string; at: string; text: string; reply: string }[]
  discipline: { at: string; action: string; reason: string; changed: unknown }[]
}
export type Policy = {
  revision: number; announcement: string; maintenanceFrom: string | null; maintenanceUntil: string | null
  minimumVersion: string; maps: number[]; startingCredits: number; maxAiDifficulty: number; maxSeats: number
}
export type Version = { policy: Policy; reason: string; actor: string; at: string }
export type Catalog = { id: string; title: string; genre: string; description: string; displayOrder: number; available: boolean; revision: number }
export type GameMetrics = {
  game: Catalog; supported: boolean; allPlayers: number; allLaunches: number; latest: string | null
  players: number; launches: number; finished: number | null; allFinished: number | null
}
export type DayMetrics = { day: string; players: number; launches: number; registrations: number; tideFinished: number }
export type PlatformStats = {
  first: string; today: string
  totals: { accounts: number; tests: number; registrations: number; allPlayers: number; players: number; tideFinished: number; allTideFinished: number }
  games: GameMetrics[]; daily: DayMetrics[]
}
export type PlatformUser = {
  id: string; name: string; test: boolean; created: string; allLaunches: number; firstPlayed: string | null
  lastPlayed: string | null; launches: number; allFinished: number | null
}
export type CatalogChange = {
  requestId: string; actor: string; at: string; reason: string; action: string; before: Catalog; after: Catalog
}
export type Access = {
  accounts: { name: string; role: Role; active: boolean; createdAt: string; lastLogin: string; online: boolean }[]
  invites: { name: string; role: Role; by: string; until: string }[]
}
export type Audit = {
  requestId: string; at: string; actor: string; action: string; target: string; reason: string; outcome: string
  message: string; before: unknown; after: unknown
}
export type Draft = {
  action: string; target: string; text?: string; value?: number; reference?: string; policy?: Policy
  catalog?: Catalog
  title?: string; max?: number; context?: string; applied?: () => void
}
export type Preview = { ticket: string; summary: string; before: unknown; after: unknown; validSeconds: number }
export type Envelope<T> = { data: T; message: string; requestId: string }
export type Receipt = { at: number; action: string; id: string; state: 'success' | 'unknown' | 'declined' }

export class ApiError extends Error {
  constructor(message: string, public status: number, public id: string = '') { super(message) }
}

export const session = shallowRef<Session>()
// Only an invalidation signal passes between tabs. Each tab verifies the
// current cookie against the server instead of trusting another page's data.
export const sessionChanges = typeof BroadcastChannel === 'undefined' ? undefined : new BroadcastChannel('tide-admin-changes')
export const user = computed(() => session.value?.user)
export const permit = (...allowed: Role[]) => !!user.value && (user.value.role === 'root' || allowed.includes(user.value.role))
export const loginMessage = ref('')
export const environment = computed(() => session.value?.test ? '测试环境' : session.value?.local ? '本地环境' : '正式环境')
export const pollMs = ref(10000)
export const refresh = ref(0)
export const changed = ref(0)
export const lastSync = ref(0)
export const now = ref(Date.now())
export const draft = shallowRef<Draft>()
// Keep a policy edit across internal navigation only. Never serialize the draft
// to browser storage, never share it with the next authenticated administrator.
export const policyDraft = shallowRef<{ original: Policy; current: Policy }>()
// Native <dialog> lives on the browser top layer. Render feedback in the active
// dialog so nested confirmations do not leave a toast behind an inert backdrop.
export const dialogStack = ref<string[]>([])
export const toast = shallowRef<{ text: string; error: boolean }>()
const emptyQuery = () => ({ rooms: '', players: '', nodes: '', phase: '' })
export const query = shallowRef(emptyQuery())
// A receipt contains no target, actor, reason, message, invitation or policy.
// The server's audit record is authoritative and is only available to root.
export const receipts = shallowRef<Receipt[]>([])
export const receiptLookup = shallowRef<Receipt>()
export function recordReceipt(action: string, state: Receipt['state'], requestId?: string) {
  if (!user.value) return
  const id = requestId && /^[0-9a-f]{32}$/i.test(requestId) ? requestId : ''
  receipts.value = [{ at: Date.now() + skew, action, state, id }, ...receipts.value.slice(0,9)]
}
export function traceReceipt(record: Receipt) {
  if (!permit() || !receipts.value.includes(record)) return
  receiptLookup.value = record
  location.hash = 'audit'
}
let lastAction = Date.now()
let skew = 0
export const serverNow = () => Date.now() + skew
let activeSession = 0
let toastTimer: ReturnType<typeof setTimeout>
export function notify(text: string, error = false) {
  toast.value = { text, error }
  clearTimeout(toastTimer)
  toastTimer = setTimeout(() => { toast.value = undefined }, error ? 8000 : 4500)
}
export function start(d: Draft) {
  draft.value = d
}
export function go(page: 'rooms' | 'players' | 'nodes', value: string, phase = '') {
  query.value = { ...query.value, [page]: value, phase: page === 'rooms' ? phase : '' }
  location.hash = page
}
function clearLocalSession() {
  draft.value = undefined
  policyDraft.value = undefined
  receipts.value = []
  receiptLookup.value = undefined
  toast.value = undefined
  query.value = emptyQuery()
  pollMs.value = 10000
  lastSync.value = 0
}
export function signOut(message = '') {
  activeSession++
  loginMessage.value = message
  clearLocalSession()
  if (session.value) session.value = { ...session.value, first: false, user: null }
  location.hash = ''
}
export function setSession(data: Session) {
  activeSession++
  clearLocalSession()
  // The lobby advertises what it supports. An existing policy may still
  // deliberately leave some supported maps unchecked after an upgrade.
  const names = data.mapNames || legacyMaps
  const seats = data.mapCapacities || legacySizes
  if (!names.length || names.length !== seats.length || !names.every(n => typeof n==='string' && n.trim()) ||
      !seats.every(n => Number.isInteger(n) && n>=2 && n<=8)) throw new Error('大厅地图清单不一致')
  maps.splice(0,maps.length,...names)
  sizes.splice(0,sizes.length,...seats)
  session.value = data
  skew = new Date(data.now).getTime() - Date.now()
  now.value = serverNow()
  lastAction = Date.now()
}
for (const event of ['pointerdown', 'keydown', 'wheel']) {
  document.addEventListener(event, () => { lastAction = Date.now() }, { passive: true })
}
export function useClock() {
  const id = setInterval(() => {
    now.value = serverNow()
    if (user.value && (Date.parse(user.value.expiresAt) <= now.value || Date.now() - lastAction > 30 * 60 * 1000))
      signOut('会话已过期，请重新登录。')
  }, 1000)
  onUnmounted(() => clearInterval(id))
}
async function post(method: string, body: unknown) {
  let response: Response
  const sequence = activeSession
  try {
    response = await fetch('/api/admin/' + method, {
      method: 'POST', credentials: 'same-origin', cache: 'no-store', redirect: 'error',
      headers: { 'Content-Type': 'application/json', 'X-Tide-Admin': '1',
        'X-Tide-Active': Date.now() - lastAction < 15000 ? '1' : '0' },
      body: JSON.stringify(body), signal: AbortSignal.timeout(20000)
    })
  } catch {
    throw new ApiError('连接超时或服务不可用，请刷新核对最新状态。', 0)
  }
  if (sequence !== activeSession) throw new ApiError('会话已变更，请刷新。', 401)
  if (!response.ok) {
    const result = await response.json().catch(() => ({}))
    if (sequence !== activeSession) throw new ApiError('会话已变更，请刷新。', 401)
    if (response.status === 401 && user.value && method !== 'login') signOut(result.message)
    throw new ApiError(result.message || '服务器暂时不可用。', response.status, result.requestId)
  }
  return response
}
export async function request<T>(method: string, body: unknown = {}): Promise<Envelope<T>> {
  const sequence = activeSession
  const result = await (await post(method, body)).json()
  if (sequence !== activeSession) throw new ApiError('会话已变更，请刷新。', 401)
  return result
}
export async function api<T>(method: string, body: unknown = {}): Promise<T> {
  return (await request<T>(method, body)).data
}
export function describe(error: unknown) {
  return error instanceof ApiError ? error.message + (error.id ? '　请求 ' + error.id.slice(0, 8) : '') : '数据格式异常，请刷新重试。'
}
export async function download(id: string) {
  const sequence = activeSession
  try {
    const blob = await (await post('replay', { target: id })).blob()
    if (sequence !== activeSession) return
    const anchor = document.createElement('a')
    anchor.href = URL.createObjectURL(blob)
    anchor.download = 'TideReplay-' + id + (blob.type.includes('json') ? '.json' : '.bin')
    anchor.click()
    setTimeout(() => URL.revokeObjectURL(anchor.href), 10000)
    notify('已请求下载完成对局回放')
  } catch (e) { if (sequence === activeSession) notify(describe(e), true) }
}

export function useLoad<T>(fetcher: () => Promise<T>, key: () => unknown = () => '', live = true, primary = true) {
  const data = shallowRef<T>()
  const loading = ref(false)
  const failure = ref('')
  let seq = 0
  let timer: ReturnType<typeof setInterval>
  const load = async (reset = false) => {
    const mine = ++seq
    loading.value = true
    if (reset) {
      data.value = undefined
      failure.value = ''
      if (primary) lastSync.value = 0
    }
    try {
      const result = await fetcher()
      if (mine !== seq) return
      data.value = result
      if (primary) lastSync.value = serverNow()
      failure.value = ''
    } catch (e) {
      if (mine === seq) failure.value = (data.value === undefined ? '' : '刷新失败，仍显示上次读取的数据。') + describe(e)
    } finally {
      if (mine === seq) loading.value = false
    }
  }
  const reload = () => { void load() }
  const tick = () => {
    if (!document.hidden && !loading.value && !draft.value && user.value) reload()
  }
  function schedule() {
    clearInterval(timer)
    if (live && pollMs.value > 0) timer = setInterval(tick, pollMs.value)
  }
  onMounted(() => { reload(); schedule() })
  onUnmounted(() => { seq++; clearInterval(timer) })
  watch(key, () => { void load(true) })
  watch([refresh, changed], reload)
  watch(pollMs, schedule)
  return { data, loading, failure, reload }
}

const pad = (n: number) => String(n).padStart(2, '0')
export const full = (t?: string | number | null) => {
  if (!t) return '—'
  const d = new Date(t)
  if (Number.isNaN(d.getTime())) return '—'
  return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + ' ' +
    pad(d.getHours()) + ':' + pad(d.getMinutes()) + ':' + pad(d.getSeconds())
}
export const short = (t?: string | number | null) => t ? full(t).slice(5, 16) : '—'
export const time = (t?: string | number | null) => t ? full(t).slice(11) : '—'
export const local = (t?: string | null) => t ? full(t).slice(0, 16).replace(' ', 'T') : ''
export const iso = (t: string) => t ? new Date(t).toISOString() : null
export const count = (n: number) => n.toLocaleString('zh-CN')
export const ratio = (a: number, b: number) => b > 0 ? (100 * a / b).toFixed(1).replace('.0', '') + '%' : '—'
export const pct = (num: number) => Math.min(100, Math.max(0, num)) + '%'
export const fixed = (n: number | null | undefined, places = 1) => n != null && Number.isFinite(n) ? n.toFixed(places) : '—'
export function duration(n: number) {
  if (!Number.isFinite(n)) return '—'
  const s = Math.max(0, Math.floor(n))
  return s >= 3600 ? Math.floor(s / 3600) + ' 小时 ' + Math.floor(s / 60) % 60 + ' 分' :
    s >= 60 ? Math.floor(s / 60) + ' 分 ' + s % 60 + ' 秒' : s + ' 秒'
}
export const elapsed = (s?: string | null) => s ? duration((now.value - Date.parse(s)) / 1000) : '—'
const noBudget = (n: NodeInfo) => !!n.unitBudget && (n.unitUsed ?? 0) >= n.unitBudget
export const free = (n: NodeInfo) => n.healthy && n.compatible !== false && !n.draining && !n.warning && !noBudget(n)
  ? Math.max(0, n.capacity - n.running - n.reserved) : 0
export const nodeStatus = (n: NodeInfo) => !n.healthy ? '未就绪' : n.compatible === false ? '仅旧局'
  : n.draining ? n.running + n.reserved ? '停接中' : '已排空'
  : n.warning ? '负载保护' : noBudget(n) ? '预算已满' : free(n) ? '可接局' : '已满载'
export const isBanned = (p: Player) => !!p.bannedUntil && Date.parse(p.bannedUntil) > now.value
export const pretty = (value: unknown) => value == null ? '—' : JSON.stringify(value, null, 2)
