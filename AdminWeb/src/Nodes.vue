<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ChevronRight, HardDrive, PauseCircle, PlayCircle, Search, Settings2, TriangleAlert } from '@lucide/vue'
import { api, elapsed, fixed, free, full, go, maps, nodeStatus, pct, permit, phases, query, start, useLoad } from './data'
import type { NodeInfo, Room, Snapshot } from './data'
import Feedback from './Feedback.vue'
import Panel from './Panel.vue'
import Trend from './Trend.vue'
const { data, failure, loading, reload } = useLoad(() => api<Snapshot>('nodes'))
const selected = ref(query.value.nodes)
const text = ref('')
const filter = ref('')
const canManage = computed(() => permit('engineer'))
const nodes = computed(() => (data.value?.nodes ?? []).filter(n => [n.id, n.address, n.region, n.version, n.rules ?? ''].some(s =>
  s.toLowerCase().includes(text.value.toLowerCase().trim())) &&
  (!filter.value || filter.value === 'drain' && n.draining || filter.value === 'open' && free(n) ||
    filter.value === 'legacy' && n.compatible === false ||
    filter.value === 'bad' && (!n.healthy || n.warning || n.compatible === false))))
const node = computed(() => data.value?.nodes.find(n => n.id === selected.value))
// Group once per snapshot. The heartbeat clock re-renders every second.
const byNode = computed(() => {
  const groups = new Map<string,Room[]>()
  for (const room of data.value?.rooms ?? []) {
    if (!room.nodeId) continue
    const group = groups.get(room.nodeId)
    if (group) group.push(room)
    else groups.set(room.nodeId,[room])
  }
  return groups
})
const rooms = (id: string) => byNode.value.get(id) ?? []
watch(() => query.value.nodes, id => { selected.value = id })
function close() { selected.value = ''; query.value = { ...query.value, nodes: '' } }
function toggle(n: NodeInfo) {
  start({ action: n.draining ? 'node.resume' : 'node.drain', target: n.id, title: '节点 ' + n.id,
    context: n.draining ? n.compatible === false ? '取消停接后仍需升级到当前版本，旧版本节点只能继续已有对局。' :
      '通过负载与健康检查后，调度器可以向该节点分配新对局。' :
      '新局将改派其他可用节点，容量不足时会排队。已有 ' + n.running + ' 局和 ' + n.reserved + ' 个预留名额不迁移。' })
}
function limit(n: NodeInfo) {
  start({ action: 'node.capacity', target: n.id, title: '节点 ' + n.id, value: n.capacity, max: n.maxCapacity,
    context: '机器声明的最高容量为 ' + (n.maxCapacity || '—') + ' 局。调低接局上限不会中止现有对局。' })
}
</script>

<template>
  <div class="toolbar">
    <label class="search"><Search/><input type="search" v-model="text" placeholder="搜索节点、区域、地址、版本或规则号" aria-label="搜索节点"/></label>
    <select aria-label="筛选节点状态" v-model="filter">
      <option value="">全部状态</option><option value="open">可接局</option><option value="drain">停接中</option><option value="bad">有异常</option>
      <option value="legacy">仅旧局</option>
    </select>
    <span class="note push">{{nodes.length}} 个节点{{ canManage ? '' : ' · 仅查看' }}</span>
  </div>
  <Feedback :loading="loading && !data" :failure="failure" :empty="!nodes.length" @retry="reload"
    :title="data?.nodes.length ? '没有符合条件的节点' : '等待节点上线'"
    :help="data?.nodes.length ? '请更换搜索条件。' : '对局进程完成注册后会自动出现在此处。'"/>
  <div class="node-grid">
    <section v-for="n in nodes" :key="n.id" class="card node-card">
      <div class="section-heading">
        <div class="node-name">
          <div class="node-icon"><HardDrive/></div>
          <div><h2>节点 {{n.id}}</h2><p>{{n.region}} · v{{n.version}}<template v-if="n.rules"> · 规则 {{n.rules}}</template></p></div>
        </div>
        <span class="badge" :class="!n.healthy ? 'red' : n.draining || n.warning || n.compatible === false ? 'amber' : free(n) ? 'green' : 'blue'">{{nodeStatus(n)}}</span>
      </div>
      <div class="capacity-line">
        <span>可接 <b>{{free(n)}}</b> 局</span><span>已占用 {{n.running}}　预留 {{n.reserved}}　上限 {{n.capacity}}</span>
      </div>
      <div class="bar">
        <i :style="{width:pct(n.running*100/n.capacity)}"></i><i class="reserved" :style="{width:pct(n.reserved*100/n.capacity)}"></i>
      </div>
      <div class="node-metrics">
        <div><span>CPU</span><b>{{fixed(n.cpuPercent)}}<small> %</small></b></div>
        <div><span>内存</span><b>{{fixed(n.memoryMb,0)}}<small> MB</small></b></div>
        <div><span>模拟步耗时</span><b>{{fixed(n.stepMs,2)}}<small> ms</small></b></div>
        <div><span>超时率</span><b>{{fixed(n.timeoutPercent,2)}}<small> %</small></b></div>
        <template v-if="n.rules">
          <div><span>模拟 P99</span><b :class="{ high: n.healthy && (n.stepP99Ms ?? 0) >= 40 }">{{fixed(n.healthy ? n.stepP99Ms : null,2)}}<small v-if="n.healthy && n.stepP99Ms != null"> ms</small></b></div>
          <div><span>等待 P99</span><b :class="{ high: n.healthy && (n.waitP99Ms ?? 0) >= 40 }">{{fixed(n.healthy ? n.waitP99Ms : null,2)}}<small v-if="n.healthy && n.waitP99Ms != null"> ms</small></b></div>
          <div><span>存活实体</span><b>{{fixed(n.healthy ? n.entities : null,0)}}</b></div>
          <div><span>模拟预算</span><b>{{fixed(n.unitUsed,0)}}<small v-if="n.unitBudget"> / {{n.unitBudget}}</small></b></div>
        </template>
      </div>
      <div class="link-line"><span class="mono">{{n.address}}</span><span :title="full(n.lastBeat)">心跳 {{elapsed(n.lastBeat)}}前</span></div>
      <div v-if="n.warning || n.draining" class="notice caution">
        <TriangleAlert/>{{n.warning || (n.running+n.reserved ? '等待现有对局结束，还剩 '+(n.running+n.reserved)+' 个房间。' : '已排空，可以关闭对局进程。')}}
      </div>
      <div class="node-rooms">
        <span class="muted">承载房间</span>
        <button v-for="r in rooms(n.id).slice(0,4)" :key="r.id" class="chip mono" @click="go('rooms',r.id)">{{r.id}}</button>
        <span v-if="!rooms(n.id).length" class="note">当前无房间</span>
        <button v-if="rooms(n.id).length>4" class="link" @click="selected=n.id">更多</button>
      </div>
      <div class="node-footer">
        <button v-if="canManage" class="btn small" @click="limit(n)"><Settings2/>调整上限</button>
        <button v-if="canManage" class="btn small" @click="toggle(n)"><PlayCircle v-if="n.draining"/><PauseCircle v-else/>{{n.draining ? '恢复接局' : '停止接新局'}}</button>
        <button class="link push" @click="selected=n.id">节点详情<ChevronRight/></button>
      </div>
    </section>
  </div>
  <Panel v-if="node" :title="'节点 '+node.id" :sub="node.address" side wide @close="close">
    <div class="stack">
      <div class="notice" :class="{ caution: node.warning || node.draining }">
        {{nodeStatus(node)}}　{{node.warning || (node.draining ? node.running+node.reserved ? '等待现有对局结束' : '可以关闭对局进程' : '上次心跳 '+full(node.lastBeat))}}
      </div>
      <dl class="pairs">
        <dt>区域与版本</dt><dd>{{node.region}} · v{{node.version}}<template v-if="node.rules"> · 规则 {{node.rules}}</template></dd>
        <dt>网络吞吐</dt><dd>{{fixed(node.networkKbps)}} kbps</dd>
        <dt>接局上限</dt><dd>{{node.capacity}} 局，机器声明上限 {{node.maxCapacity}} 局</dd>
        <template v-if="node.rules">
          <dt>模拟预算</dt><dd>已占用 {{node.unitUsed}} 点，{{node.unitBudget ? '总计 '+node.unitBudget+' 点' : '未设上限'}}。含预留与运行中的房间。</dd>
          <dt>存活实体</dt><dd>{{node.healthy ? '单位和建筑共 '+node.entities+' 个' : '节点未就绪'}}</dd>
        </template>
        <dt>心跳时间</dt><dd>{{full(node.lastBeat)}}</dd>
      </dl>
      <p v-if="node.rules" class="note">模拟 P99 与等待 P99 取各局最近 200 步内第 99 百分位耗时的最大值。任一项达到 40 ms 时触发接局保护。无有效样本时显示「—」。</p>
      <Trend :node="node.id"/>
      <h3>承载房间（{{rooms(node.id).length}}）</h3>
      <p v-if="!rooms(node.id).length" class="note">该节点暂未承载房间。</p>
      <button v-for="r in rooms(node.id)" :key="r.id" class="room-line" @click="go('rooms',r.id)">
        <b>{{r.id}} · {{r.name}}</b><span>{{maps[r.map]}}</span><span>{{phases[r.state]}}</span><ChevronRight/>
      </button>
    </div>
    <template #actions v-if="canManage">
      <button class="btn" @click="limit(node)">调整接局上限</button>
      <button class="btn primary" @click="toggle(node)">{{node.draining ? '恢复接局' : '停止接新局'}}</button>
    </template>
  </Panel>
</template>
