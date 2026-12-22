<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import {
  ChevronDown, ClipboardList, DoorOpen, LayoutDashboard, Gamepad2,
  History, LogOut, Menu, RefreshCw, Server, Settings2, ShieldCheck, Users
} from '@lucide/vue'
import { api, describe, draft, environment, full, lastSync, notify, permit, pollMs, query, refresh,
  receipts, roles, session, sessionChanges, setSession, signOut, time, dialogStack, useClock, user } from './data'
import type { Session } from './data'
import Access from './Access.vue'
import Audit from './Audit.vue'
import Change from './Change.vue'
import Feedback from './Feedback.vue'
import Login from './Login.vue'
import Nodes from './Nodes.vue'
import Operations from './Operations.vue'
import Overview from './Overview.vue'
import Platform from './Platform.vue'
import Players from './Players.vue'
import Receipts from './Receipts.vue'
import Rooms from './Rooms.vue'
import Toast from './Toast.vue'

const pages = computed(() => [
  { key:'overview', name:'运行总览', icon:LayoutDashboard, component:Overview, allowed:true, group:'运行监控' },
  { key:'nodes', name:'对局节点', icon:Server, component:Nodes, allowed:true },
  { key:'rooms', name:'房间与对局', icon:DoorOpen, component:Rooms, allowed:true },
  { key:'platform', name:'游戏入口', icon:Gamepad2, component:Platform, allowed:!!session.value?.platform, group:'运营管理' },
  { key:'players', name:'玩家管理', icon:Users, component:Players, allowed:permit('reader','support'), group:session.value?.platform?'':'运营管理' },
  { key:'operations', name:'运营配置', icon:Settings2, component:Operations, allowed:true, group: session.value?.platform || permit('reader','support') ? '' : '运营管理' },
  { key:'audit', name:'审计日志', icon:ClipboardList, component:Audit, allowed:permit(), group:'系统管理' },
  { key:'access', name:'账号与权限', icon:ShieldCheck, component:Access, allowed:permit() }
])
const hash = ref(location.hash.slice(1))
const page = computed(() => pages.value.find(p => p.key === hash.value) ?? pages.value[0])
const drawer = ref(false)
const historyOpen = ref(false)
const desktop = window.matchMedia('(min-width: 1061px)')
const menuButton = ref<HTMLButtonElement>()
const sidebar = ref<HTMLElement>()
const resize = () => { if (desktop.matches) drawer.value = false }
watch(drawer, async visible => {
  await nextTick()
  if (visible) sidebar.value?.querySelector<HTMLElement>('[aria-current]')?.focus()
  else if (!desktop.matches) menuButton.value?.focus()
})
const syncing = ref(false)
const failure = ref('')
const loading = ref(true)
const logoutBusy = ref(false)
const live = computed(() => ['overview','nodes','rooms','players','platform'].includes(page.value.key))
function handleHash() {
  drawer.value = false
  const last = page.value.key
  hash.value = location.hash.slice(1)
  if (last !== page.value.key) {
    lastSync.value = 0
    if (['rooms','players','nodes'].includes(last))
      query.value = { ...query.value, [last]: '', phase: last === 'rooms' ? '' : query.value.phase }
  }
  window.scrollTo(0, 0)
}
async function init() {
  loading.value = true
  failure.value = ''
  try { setSession(await api<Session>('session')) }
  catch (e) { failure.value = describe(e) }
  finally { loading.value = false }
}
async function logout() {
  logoutBusy.value = true
  try { await api('logout'); signOut(); sessionChanges?.postMessage('verify') }
  catch (e) { notify(describe(e), true) }
  finally { logoutBusy.value = false }
}
function sync() {
  syncing.value = true
  refresh.value++
  setTimeout(() => { syncing.value = false }, 600)
}
useClock()
let timer: ReturnType<typeof setInterval>
async function verifySession(force = false) {
  const owner = user.value
  if (!owner || (!force && document.hidden)) return
  try {
    const { user: latest } = await api<Session>('session')
    if (owner !== user.value) return
    if (!latest || latest.name !== owner.name || latest.role !== owner.role ||
        Date.parse(latest.expiresAt) !== Date.parse(owner.expiresAt))
      signOut('账号已退出或权限已更改，请重新登录。')
  } catch { /* active page refresh shows service failures */ }
}
function onSessionChange() { void verifySession(true) }
function onVisibilityChange() { if (!document.hidden) void verifySession() }
onMounted(() => {
  void init()
  window.addEventListener('hashchange', handleHash)
  desktop.addEventListener('change', resize)
  sessionChanges?.addEventListener('message',onSessionChange)
  document.addEventListener('visibilitychange',onVisibilityChange)
  timer = setInterval(() => void verifySession(), 45000)
})
onUnmounted(() => {
  window.removeEventListener('hashchange', handleHash)
  desktop.removeEventListener('change',resize)
  sessionChanges?.removeEventListener('message',onSessionChange)
  document.removeEventListener('visibilitychange',onVisibilityChange)
  clearInterval(timer)
})
watch(user, () => { drawer.value = historyOpen.value = false })
watch([user,page], () => { document.title = (user.value ? page.value.name : '管理员登录')+' · 《潮界工事》运营管理' }, {immediate:true})
</script>

<template>
  <div v-if="loading || failure" class="init"><Feedback :failure="failure" :loading="loading" @retry="init"/></div>
  <Login v-else-if="!user"/>
  <div v-else class="shell" @keydown.esc="drawer=false">
    <button v-if="drawer" class="scrim" aria-label="关闭导航" @click="drawer=false"></button>
    <aside ref="sidebar" id="sidebar" class="sidebar" :class="{ open: drawer }">
      <a href="#overview" class="brand" @click="drawer=false"><img src="/tide.svg" alt=""/><div>潮界工事<small>运营管理</small></div></a>
      <nav aria-label="后台导航">
        <template v-for="p in pages" :key="p.key">
          <small v-if="p.allowed && p.group">{{p.group}}</small>
          <a v-if="p.allowed" :href="'#'+p.key" :aria-current="page.key===p.key?'page':undefined" @click="drawer=false">
            <component :is="p.icon"/>{{p.name}}
          </a>
        </template>
      </nav>
      <button v-if="receipts.length" class="history-toggle" aria-label="最近操作" aria-haspopup="dialog" @click="drawer=false;historyOpen=true">
        <History/>最近操作<span>{{receipts.length}}</span>
      </button>
      <div class="identity">
        <span class="avatar">{{user.name.at(0)?.toUpperCase()}}</span>
        <div><b :title="user.name">{{user.name}}</b><small>{{roles[user.role]}}</small></div>
        <button class="icon" :title="'退出登录，会话最晚 '+full(user.expiresAt)+' 结束'" aria-label="退出登录" @click="logout" :disabled="logoutBusy"><LogOut/></button>
      </div>
    </aside>
    <main class="workspace" :inert="drawer">
      <header class="page-head">
        <button ref="menuButton" class="icon mobile" aria-label="打开导航" aria-controls="sidebar" :aria-expanded="drawer" @click="drawer=true"><Menu/></button>
        <h1>{{page.name}}</h1>
        <span class="env" :class="{ test:session?.test }"><span class="dot"/>{{environment}}</span>
        <div class="head-actions">
          <small v-if="lastSync" class="sync-time" :title="full(lastSync)">更新于 {{time(lastSync)}}</small>
          <label v-if="live" class="poll">
            <select aria-label="自动刷新间隔" v-model="pollMs">
              <option :value="0">手动刷新</option>
              <option :value="5000">每 5 秒</option><option :value="10000">每 10 秒</option>
              <option :value="30000">每 30 秒</option>
            </select><ChevronDown/>
          </label>
          <button class="icon refresh" @click="sync" :disabled="syncing" aria-label="立即刷新" title="立即刷新"><RefreshCw :class="{spin:syncing}"/></button>
        </div>
      </header>
      <div class="content">
        <component :is="page.component" v-if="page.allowed"/>
        <div class="card empty" v-else><ShieldCheck/><b>没有访问权限</b><span>当前角色无法查看此页面，请联系超级管理员。</span><a class="link" href="#overview">返回总览</a></div>
      </div>
    </main>
    <Change v-if="draft"/>
    <Receipts v-if="historyOpen && receipts.length" @close="historyOpen=false"/>
  </div>
  <Toast v-if="!dialogStack.length"/>
</template>
