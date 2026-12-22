<script setup lang="ts">
import { computed, ref } from 'vue'
import { CircleHelp, Gamepad2, History, DoorOpen, PencilLine, Play, Trophy, UserRoundPlus, Users } from '@lucide/vue'
import { api, count, full, permit, start, useLoad } from './data'
import type { Catalog, PlatformStats } from './data'
import Feedback from './Feedback.vue'
import Panel from './Panel.vue'
import PlatformDays from './PlatformDays.vue'
import PlatformUsers from './PlatformUsers.vue'
import PlatformHistory from './PlatformHistory.vue'

const periods = [{days:1,label:'今日'},{days:7,label:'近 7 天'},{days:30,label:'近 30 天'}]
const days = ref(7)
const info = ref(false)
const users = ref<Catalog>()
const history = ref('')
const {data,loading,failure,reload} = useLoad(() => api<PlatformStats>('platform',{days:days.value}), () => days.value)
const current = computed(() => data.value?.games.find(g => g.game.id === history.value)?.game)
const measures = computed(() => {
  if (!data.value) return []
  const {games,totals:t} = data.value
  return [
    {label:'新增账号',value:t.registrations,icon:UserRoundPlus,detail:'累计账号',total:count(t.accounts)+' 个'},
    {label:'启动人数',value:t.players,icon:Users,detail:'累计去重',total:count(t.allPlayers)+' 人'},
    {label:'启动次数',value:games.reduce((n,g)=>n+g.launches,0), icon:Play, detail:'累计启动',
      total:count(games.reduce((n,g)=>n+g.allLaunches,0))+' 次'},
    {label:'已结算对局',value:t.tideFinished,icon:Trophy,detail:'累计结算',total:count(t.allTideFinished)+' 局'}
  ]
})
function edit(catalog: Catalog) {
  start({action:'platform.publish',target:catalog.id,catalog,title:catalog.title+' · v'+catalog.revision})
}
</script>

<template>
  <section class="platform-range" aria-label="启动统计范围">
    <div role="group" aria-label="统计天数" class="period-filter">
      <button v-for="p in periods" :key="p.days" :aria-pressed="days===p.days" @click="days=p.days">{{p.label}}</button>
    </div>
    <span class="note" v-if="data">{{data.first}}{{data.first===data.today?'':' 至 '+data.today}} · UTC</span>
    <button class="link subtle push" @click="info=true"><CircleHelp/>统计口径</button>
  </section>
  <Feedback :loading="loading&&!data" :failure="failure" @retry="reload"/>
  <template v-if="data">
    <div class="metrics platform-metrics">
      <section v-for="metric in measures" :key="metric.label" class="card measure">
        <div class="measure-label"><component :is="metric.icon"/>{{metric.label}}</div>
        <b class="measure-value">{{count(metric.value)}}</b>
        <div class="measure-sub">{{metric.detail}} <strong>{{metric.total}}</strong></div>
      </section>
    </div>
    <section class="card catalog">
      <div class="section-heading">
        <h2><DoorOpen/>启动控制</h2>
        <small v-if="data.totals.tests">含 {{count(data.totals.tests)}} 个测试账号</small>
      </div>
      <p class="entry-guide">Windows 和 Android 共用此入口。暂停后禁止新启动，已有房间、对局和断线重连不受影响。新房间限制请在「运营配置」中设置。</p>
      <article class="catalog-game" v-for="g in data.games" :key="g.game.id">
        <div class="game-info">
          <div class="game-icon"><Gamepad2/></div>
          <div class="game-summary">
            <h3>{{g.game.title}}
              <span class="badge" :class="g.game.available && g.supported ? 'green':'amber'">{{!g.supported ? '客户端暂未支持' : g.game.available ? '开放中':'暂停启动'}}</span>
            </h3>
            <small>{{g.game.genre}}　·　入口版本 v{{g.game.revision}}</small>
          </div>
          <div class="chips catalog-actions">
            <button class="btn small" v-if="permit('reader','support')" @click="users=g.game"><Users/>启动明细</button>
            <template v-if="permit('operator')&&g.supported">
              <button class="btn small" @click="history=g.game.id"><History/>变更记录</button>
              <button class="btn small primary" @click="edit(g.game)"><PencilLine/>编辑入口</button>
            </template>
          </div>
        </div>
        <p class="game-description">{{g.game.description}}</p>
        <dl class="catalog-numbers">
          <div><dt>启动人数</dt><dd>{{count(g.players)}} <small>累计 {{count(g.allPlayers)}} 人</small></dd></div>
          <div><dt>启动次数</dt><dd>{{count(g.launches)}} <small>累计 {{count(g.allLaunches)}} 次</small></dd></div>
          <div><dt>已结算对局</dt><dd v-if="g.finished!=null&&g.allFinished!=null">{{count(g.finished)}} <small>累计 {{count(g.allFinished)}} 局</small></dd><dd v-else>—</dd></div>
          <div><dt>最近一次启动</dt><dd class="catalog-time">{{g.latest ? full(g.latest) : '暂无启动记录'}}</dd></div>
        </dl>
      </article>
      <Feedback :empty="!data.games.length" title="尚未配置游戏入口" help="请核对大厅是否完成数据库迁移。"/>
    </section>
    <PlatformDays :days="data.daily"/>
    <PlatformUsers v-if="users" :game="users" :days="days" @close="users=undefined"/>
    <PlatformHistory v-if="current" :game="current" @close="history=''"/>
  </template>
  <Panel v-if="info" title="统计口径" sub="潮界工事" @close="info=false">
    <dl class="pairs wide-labels">
      <dt>时间范围</dt><dd>按 UTC 自然日统计，包含今日。具体时间按浏览器本地时区显示。</dd>
      <dt>新增账号</dt><dd>按注册时间统计，电脑和手机共用账号。同一账号只计一次，包含测试账号。</dd>
      <dt>启动次数</dt><dd>注册、登录或继续上次登录后，客户端自动申请启动。服务器批准一次记一次。仅登录、启动被拒、从账号管理返回或使用本机离线许可均不计入。</dd>
      <dt>断线重连</dt><dd>对局内重连不增加启动次数。重新登录并获准启动会再记一次，即使返回原房间。</dd>
      <dt>启动人数</dt><dd>按所选期间的账号去重。同一玩家多次启动只计一人，不能将每日人数直接相加。</dd>
      <dt>已结算对局</dt><dd>按《潮界工事》线上对局的结算时间统计，每局一次。作废、排队、离线练习均不计入。玩家可以一次启动后连续比赛，也可以不比赛。</dd>
      <dt>历史数据</dt><dd>保留旧版客户端的启动记录。早期未记录启动的战绩只计入对局，不据此推算启动次数。</dd>
    </dl>
  </Panel>
</template>

<style scoped>
.platform-range,.period-filter,.game-info,.catalog-actions,.catalog .section-heading,.catalog h3 { display:flex; align-items:center; flex-wrap:wrap }
.platform-range,.game-info { gap:14px }
.period-filter { gap:3px; padding:3px; border:1px solid var(--line); border-radius:9px; background:white }
.period-filter button { padding:6px 14px; font-size:13px; border-radius:6px; color:var(--muted) }
.period-filter button[aria-pressed=true] { color:white; background:var(--sea); font-weight:550 }
.period-filter button:hover:not([aria-pressed=true]) { background:var(--soft); color:var(--dark) }
.platform-metrics .measure-value { font-size:clamp(25px,2.45vw,34px); overflow-wrap:anywhere }
.entry-guide { margin:10px 0 0; font-size:13px; line-height:1.7; color:var(--muted) }
.catalog-game { margin-top:17px; padding-top:19px; border-top:1px solid var(--soft) }
.game-icon { width:48px; height:48px; display:grid; place-items:center; border-radius:13px; background:linear-gradient(135deg,#183d49,#156863); color:#e3faf4 }
.game-icon svg { width:29px; height:29px; stroke-width:1.7 }
.catalog h3 { font-size:18px; gap:8px; overflow-wrap:anywhere }
.game-summary { min-width:0; flex:1 1 200px }
.game-description { color:#455f6b; font-size:13px; padding:12px 0 16px; line-height:1.7; overflow-wrap:anywhere }
.catalog-actions { gap:8px }
.catalog-actions .btn { min-height:36px }
.catalog-numbers { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)) minmax(200px,1fr); padding:15px 19px; row-gap:16px; background:#f5f8f9; border-radius:9px }
.catalog-numbers div+div { padding-left:20px; border-left:1px solid var(--line) }
.catalog-numbers dt { color:#536e7a; font-size:12px }
.catalog-numbers dd { margin-top:4px; font-size:21px; font-weight:600; overflow-wrap:anywhere }
.catalog-numbers small { display:inline-block; margin-left:5px }
.catalog-numbers dd.catalog-time { font-size:14px; line-height:2.3 }
@media(max-width:900px) {
  .catalog-numbers { grid-template-columns:repeat(2,minmax(0,1fr)); padding:12px }
  .catalog-numbers div:nth-child(3) { padding:0; border:0 }
}
@media(max-width:600px) {
  .period-filter button { padding:6px 8px }
  .platform-range { gap:8px }
  .platform-range .note { order:3; width:100% }
  .catalog-numbers small { display:block; margin-left:0 }
  .catalog-numbers dd.catalog-time { font-size:13px; line-height:1.6 }
  .catalog-numbers div+div { padding-left:12px }
  .catalog-numbers div:nth-child(3) { padding:0 }
  .catalog-actions .btn { padding:7px 9px; min-height:41px }
  .game-info { gap:10px }
  .game-summary { flex-basis:170px }
  .catalog h3 { font-size:16px }
}
@media(max-width:370px) {
  .catalog-actions { width:100%; gap:5px }
  .catalog-actions .btn { flex:1; padding-inline:4px }
  .catalog-actions .btn svg { display:none }
}
</style>
