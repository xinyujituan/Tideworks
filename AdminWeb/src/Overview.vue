<script setup lang="ts">
import { computed, ref } from 'vue'
import { ArrowUpRight, ChevronRight, CircleHelp, Clock3, DoorOpen, Layers3, Radio, Server, Users, TriangleAlert } from '@lucide/vue'
import { api, count, duration, elapsed, fixed, free, go, nodeStatus, pct, ratio, useLoad } from './data'
import type { Snapshot } from './data'
import Feedback from './Feedback.vue'
import Trend from './Trend.vue'
import Panel from './Panel.vue'
import Alerts from './Alerts.vue'
import QueueTimes from './QueueTimes.vue'

const { data, loading, failure, reload } = useLoad(() => api<Snapshot>('overview'))
const info = ref(false)
const listOpen = ref(false)
const queueOpen = ref(false)
const phases = computed(() => {
  const totals = new Map<string,number>()
  for (const room of data.value?.rooms ?? []) totals.set(room.state,(totals.get(room.state) ?? 0)+1)
  return totals
})
const countStates = (...states: string[]) => states.reduce((n,s) => n + (phases.value.get(s) ?? 0),0)
const metrics = computed(() => [
  { label: '在线玩家', value: data.value?.online ?? 0, icon: Users, sub: '近 24 小时活跃', detail: count(data.value?.active24h ?? 0) + ' 人' },
  { label: '等待房间', state: 'waiting', value: countStates('waiting'), icon: DoorOpen, sub: '预留与加载', detail: countStates('reserved','loading','countdown') + ' 间' },
  { label: '排队房间', state: 'queued', value: queue.value.length, icon: Clock3, sub: '最长等待', detail: elapsed(queue.value[0]?.queuedAt) },
  { label: '正在对局', state: 'running', value: countStates('running'), icon: Radio, sub: '正在结算', detail: countStates('settling') + ' 局' }
])
const queue = computed(() => {
  const queued = data.value?.rooms.filter(r => r.state === 'queued') ?? []
  // The lobby preserves sub-millisecond order and has already ranked the full
  // queue. On older lobbies only the actual admission time is available.
  if (queued.every(r => Number.isInteger(r.queuePosition) && (r.queuePosition ?? 0)>0))
    return queued.sort((a,b) => a.queuePosition! - b.queuePosition! || a.id.localeCompare(b.id))
  const ageKey = (t?: string) => t && Number.isFinite(Date.parse(t)) ? Date.parse(t) : Infinity
  return queued.sort((a,b) => ageKey(a.queuedAt) - ageKey(b.queuedAt) || a.id.localeCompare(b.id))
})
const capacity = computed(() => {
  const nodes = data.value?.nodes ?? []
  return {
    available: nodes.reduce((a,n) => a+free(n),0),
    total: nodes.reduce((a,n) => a+n.capacity,0),
    healthy: nodes.filter(n => n.healthy).length,
    reserved: nodes.reduce((a,n) => a+n.reserved,0),
    running: nodes.reduce((a,n) => a+n.running,0)
  }
})
const alerts = computed(() => [
  ...(data.value?.nodes ?? []).filter(n => !n.healthy || n.warning || n.compatible === false).map(n =>
    ({ page: 'nodes' as const, key: n.id, label: '节点 '+n.id, text: n.warning || nodeStatus(n), urgent: !n.healthy })),
  ...(data.value?.rooms ?? []).filter(r => r.warning).map(r =>
    ({ page: 'rooms' as const, key: r.id, label: '房间 '+r.id, text: r.warning, urgent: r.canAbort }))
].sort((a,b) => Number(b.urgent)-Number(a.urgent)))
</script>

<template>
  <Feedback :loading="loading && !data" :failure="failure" @retry="reload"/>
  <template v-if="data">
    <div class="metrics">
      <section class="card measure" v-for="m in metrics" :key="m.label">
        <div class="measure-label"><component :is="m.icon"/>{{m.label}}</div>
        <b class="measure-value">{{count(m.value)}}</b>
        <div class="measure-sub">{{m.sub}}<strong>{{m.detail}}</strong></div>
        <button v-if="m.state" class="metric-open" :aria-label="'查看'+m.label" :title="'查看'+m.label" @click="go('rooms','',m.state)"><ArrowUpRight/></button>
      </section>
    </div>
    <div v-if="alerts.length" class="notice caution alerts"><TriangleAlert/>
      <span>{{alerts.length}} 项运行提示</span>
      <button v-for="a in alerts.slice(0,3)" :key="a.label" :title="a.text" @click="go(a.page,a.key)"><span>{{a.label}} · {{a.text}}</span><ChevronRight/></button>
      <button class="link push" aria-haspopup="dialog" @click="listOpen=true">查看全部提示<ArrowUpRight/></button>
    </div>
    <Alerts v-if="listOpen" :items="alerts" :failure="failure" @retry="reload" @close="listOpen=false"/>
    <QueueTimes v-if="queueOpen" :items="queue" :failure="failure" @retry="reload" @close="queueOpen=false"/>
    <div class="overview-grid">
      <Trend/>
      <section class="card fleet">
        <div class="section-heading">
          <h2><Server/>节点容量</h2>
          <a class="link" href="#nodes">查看节点<ArrowUpRight/></a>
        </div>
        <div class="fleet-meter">
          <div><span>当前可接新局</span><b>{{capacity.available}}</b><small> / {{capacity.total}} 局</small></div>
          <div class="capacity-ring" :style="{ '--fill': pct(capacity.total ? 100 * capacity.available / capacity.total : 0) }">
            <span>{{ratio(capacity.available, capacity.total)}}</span>
          </div>
          <dl>
            <div><dt>就绪节点</dt><dd>{{capacity.healthy}} / {{data.nodes.length}}</dd></div>
            <div><dt>已预留</dt><dd>{{capacity.reserved}}</dd></div>
            <div><dt>已占用</dt><dd>{{capacity.running}}</dd></div>
          </dl>
        </div>
        <button v-if="queue.length" class="queue-summary" aria-label="查看排队时长" aria-haspopup="dialog" @click="queueOpen=true">
          <Clock3/><strong>{{queue.length}} 间排队</strong><span>最长 {{elapsed(queue[0].queuedAt)}}</span><ChevronRight/>
        </button>
        <Feedback :empty="!data.nodes.length" title="尚无节点上线" help="等待首个对局节点注册。"/>
        <button class="fleet-node" v-for="n in data.nodes.slice(0,4)" :key="n.id" @click="go('nodes',n.id)">
          <span class="node-title"><span class="dot" :class="{ bad: !n.healthy, warn: n.draining || n.warning || n.compatible === false }"/>{{n.id}}</span>
          <span>{{nodeStatus(n)}}</span>
          <span>{{fixed(n.cpuPercent)}}% CPU</span>
          <strong>{{n.running+n.reserved}} / {{n.capacity}}</strong><ChevronRight/>
        </button>
        <p class="note" v-if="data.nodes.length">就绪表示心跳正常且服务可用。可接新局仅统计版本兼容、允许接局且尚有预算的名额，实际分配还取决于房型。</p>
      </section>
    </div>
    <section class="card summary">
      <div class="section-heading">
        <h2><Layers3/>对局质量 <small>近 24 小时</small></h2>
        <button class="link subtle" @click="info=true"><CircleHelp/>统计口径</button>
      </div>
      <div class="summary-row">
        <div><span>开局成功率</span><b>{{ratio(data.started24h,data.starts24h)}}</b><small>{{data.started24h}} 次成功 / {{data.starts24h}} 次尝试</small></div>
        <div><span>掉线率</span><b>{{ratio(data.disconnects24h,data.humanSeats24h)}}</b><small>{{data.disconnects24h}} 次 / {{data.humanSeats24h}} 真人席位</small></div>
        <div><span>重连率</span><b>{{ratio(data.reconnects24h,data.disconnects24h)}}</b><small>{{data.reconnects24h}} 次重连 / {{data.disconnects24h}} 次掉线</small></div>
        <div><span>平均局长</span><b>{{data.finished24h ? duration(data.averageSeconds24h) : '—'}}</b><small>正常结算 {{data.finished24h}} 局</small></div>
        <div><span>异常事件</span><b>{{data.errors24h}}</b><small>作废、加载失败及释放</small></div>
      </div>
    </section>
    <Panel v-if="info" title="统计口径" sub="大厅实时数据与近 24 小时事件" @close="info=false">
      <dl class="pairs wide-labels">
        <dt>在线玩家</dt><dd>45 秒内活跃且会话有效，或仍连接对局节点的真人玩家，按账号去重。</dd>
        <dt>活跃玩家</dt><dd>过去 24 小时在大厅有活动的玩家，按账号去重。</dd>
        <dt>房间</dt><dd>按当前阶段计数。等待房间未申请容量，排队时长从进入队列计算。预留与加载包含倒计时。</dd>
        <dt>可接容量</dt><dd>节点上限减已占用与预留，排除停接和异常节点。仅反映当前房间名额。</dd>
        <dt>开局成功率</dt><dd>窗口内成功进入游戏次数除以申请开局次数。</dd>
        <dt>掉线与重连</dt><dd>按窗口内事件数统计，允许同一席位多次掉线与恢复。跨窗口或重复事件可造成比值大于 100%。</dd>
        <dt>平均局长</dt><dd>正常结算局的权威模拟步数除以每秒 20 步，再按局取平均。</dd>
        <dt>时间</dt><dd>表格按浏览器当地时间显示。趋势按 15 秒采样汇总。无分母或没有有效数据时显示「—」。</dd>
      </dl>
    </Panel>
  </template>
</template>
