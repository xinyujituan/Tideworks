<script setup lang="ts">
import { computed, ref, useId, watch } from 'vue'
import { Activity } from '@lucide/vue'
import { api, fixed, full, short, time, useLoad } from './data'
import type { Trend } from './data'
import Feedback from './Feedback.vue'
const props = defineProps<{ node?: string }>()
const key = ref(props.node ? 'step' : 'online')
const hours = ref(1)
const periods = [{ h: 1, name: '1 小时' }, { h: 6, name: '6 小时' }, { h: 24, name: '24 小时' }, { h: 168, name: '7 天' }]
const choices = computed(() => props.node ? [
  { id: 'step', label: '模拟耗时', unit: 'ms', dp: 2 }, { id: 'stepP99Ms', label: '模拟 P99', unit: 'ms', dp: 2 },
  { id: 'waitP99Ms', label: '等待 P99', unit: 'ms', dp: 2 }, { id: 'running', label: '在局', unit: '局', dp: 0 },
  { id: 'entities', label: '存活实体', unit: '个', dp: 0 }, { id: 'unitUsed', label: '已占预算', unit: '点', dp: 0 },
  { id: 'cpu', label: 'CPU', unit: '%', dp: 1 }, { id: 'memory', label: '内存', unit: 'MB', dp: 1 },
  { id: 'network', label: '网络', unit: 'kbps', dp: 1 }, { id: 'timeout', label: '超时率', unit: '%', dp: 2 }
] : [
  { id: 'online', label: '在线玩家', unit: '人', dp: 0 }, { id: 'running', label: '进行中', unit: '局', dp: 0 },
  { id: 'queued', label: '排队', unit: '间', dp: 0 }, { id: 'cpu', label: '节点 CPU', unit: '%', dp: 1 },
  { id: 'alerts', label: '异常', unit: '项', dp: 0 }, { id: 'queueSeconds', label: '最长排队', unit: '秒', dp: 1 }
])
const choice = computed(() => choices.value.find(c => c.id === key.value)!)
const { data, loading, failure, reload } = useLoad(
  () => api<Trend>('trend', { target: props.node || '', hours: hours.value }),
  () => [props.node, hours.value], true, false)
const series = computed(() => (data.value?.values ?? []).flatMap((p, index) => {
  const v = p[key.value]
  return typeof v === 'number' && Number.isFinite(v) ? [{ index, at: Date.parse(p.at), val: v }] : []
}))
const peak = computed(() => Math.max(0, ...series.value.map(p => p.val)))
const ceil = computed(() => {
  const scale = 10 ** Math.floor(Math.log10(peak.value || 1))
  return Math.max(choice.value.dp === 0 ? 4 : .1, Math.ceil(peak.value / scale * 1.1) * scale)
})
const span = computed(() => Math.max(1000, (series.value.at(-1)?.at ?? 0) - (series.value[0]?.at ?? 0)))
const points = computed(() => series.value.map(p => ({
  ...p, x: series.value.length === 1 ? 0 : 600 * (p.at - series.value[0].at) / span.value,
  y: 164 - 152 * p.val / ceil.value
})))
const pieces = computed(() => {
  const parts: string[] = []
  points.value.forEach((p, i) => {
    if (!i || p.index !== points.value[i - 1].index + 1 || p.at - points.value[i - 1].at > (data.value?.seconds ?? 15) * 2200)
      parts.push('M' + p.x + ' ' + p.y)
    else parts[parts.length - 1] += ' L' + p.x + ' ' + p.y
  })
  return parts
})
const pos = ref<number | null>(null)
const hovered = computed(() => {
  if (pos.value === null || !points.value.length) return points.value.at(-1)
  return points.value.reduce((a, b) => Math.abs(b.x - pos.value!) < Math.abs(a.x - pos.value!) ? b : a)
})
const cursor = computed(() => hovered.value ? points.value.indexOf(hovered.value) : -1)
watch([key,hours,() => props.node], () => { pos.value = null })
function move(e: KeyboardEvent) {
  const last = points.value.length - 1
  if (last < 0) return
  const positions: Record<string,number> = {
    ArrowLeft: cursor.value-1, ArrowRight: cursor.value+1,
    ArrowDown: cursor.value-1, ArrowUp: cursor.value+1,
    Home: 0, End: last, PageDown: cursor.value-10, PageUp: cursor.value+10
  }
  if (!Object.hasOwn(positions,e.key)) return
  e.preventDefault()
  pos.value = points.value[Math.max(0,Math.min(last,positions[e.key]))].x
}
const ticks = computed(() => {
  const n = Math.min(5, points.value.length)
  return Array.from({length: n}, (_, i) => {
    const at = points.value[0].at + span.value * (i / Math.max(n - 1, 1))
    return span.value > 86400000 ? short(at) : time(at)
  })
})
const id = useId()
const accent = computed(() => ['alerts','timeout'].includes(key.value) ? '#c95b31' : '#077f80')
function hover(e: PointerEvent) {
  const rect = (e.currentTarget as HTMLElement).getBoundingClientRect()
  if (rect.width) pos.value = (e.clientX - rect.left) / rect.width * 600
}
function leave(e: PointerEvent) {
  if (e.pointerType === 'mouse') pos.value = null
}
</script>

<template>
  <section class="card trend">
    <div class="section-heading">
      <h2><Activity/>{{node ? '节点趋势' : '运行趋势'}}</h2>
      <select v-model="hours" class="small-select" aria-label="趋势时间范围">
        <option v-for="p in periods" :value="p.h" :key="p.h">近 {{p.name}}</option>
      </select>
    </div>
    <div class="tabs" :class="{ 'node-tabs': node }">
      <button v-for="opt in choices" :key="opt.id" :class="{ active: key===opt.id }" :aria-pressed="key===opt.id" @click="key=opt.id">{{opt.label}}</button>
    </div>
    <Feedback :failure="failure" :loading="loading && !data" :empty="!points.length" title="暂无趋势采样"
      :help="key.endsWith('P99Ms') ? '有运行中的对局时，服务每 15 秒采样一次。' : '服务每 15 秒记录一次真实状态。'" @retry="reload"/>
    <template v-if="points.length && hovered">
      <div class="plot-readout">
        <span><b :style="{color:accent}">{{fixed(hovered.val,choice.dp)}}</b> {{choice.unit}}</span>
        <span>{{full(hovered.at)}}</span>
        <span>峰值 {{fixed(peak,choice.dp)}} {{choice.unit}}</span>
      </div>
      <div class="plot">
        <div class="y-labels">
          <span v-for="n in [1,.75,.5,.25,0]" :key="n">{{Number((ceil*n).toFixed(3))}}</span>
        </div>
        <div class="canvas" @pointerdown="hover" @pointermove="hover" @pointerleave="leave"
          @keydown="move" @blur="pos=null" role="slider" tabindex="0" aria-valuemin="1" :aria-valuemax="points.length"
          :aria-valuenow="cursor+1" :aria-valuetext="full(hovered.at)+'，'+fixed(hovered.val,choice.dp)+' '+choice.unit"
          :aria-label="choice.label+'趋势图'" title="点按或用左右方向键查看采样，Home 与 End 可切到最早或最新一条">
          <svg viewBox="0 0 600 176" preserveAspectRatio="none" aria-hidden="true">
            <defs>
              <linearGradient :id="id" x1="0" y1="0" x2="0" y2="1" gradientUnits="objectBoundingBox">
                <stop :stop-color="accent" stop-opacity=".22"/><stop offset="1" :stop-color="accent" stop-opacity=".02"/>
              </linearGradient>
            </defs>
            <path v-for="n in [0,1,2,3,4]" :key="n" :d="'M0 '+(12+n*38)+' H600'" stroke="#dde6e7" :stroke-dasharray="n===4 ? '' : '4 5'"/>
            <template v-for="line in pieces" :key="line">
              <path v-if="pieces.length===1 && points.length>1" :d="line+'L600 164H0Z'" :fill="'url(#'+id+')'"/>
              <path :d="line+' l0.01 0'" :stroke="accent" stroke-width="2.3" fill="none" stroke-linecap="round" stroke-linejoin="round" vector-effect="non-scaling-stroke"/>
            </template>
            <path v-if="pos!==null" :d="'M'+hovered.x+' 12V164'" :stroke="accent" opacity=".65" stroke-dasharray="4 3"/>
          </svg>
          <i :style="{ left:hovered.x/6+'%', top:hovered.y/176*100+'%', background:accent }"></i>
          <div class="x-labels"><span v-for="(t,i) in ticks" :key="i">{{t}}</span></div>
        </div>
      </div>
      <p class="note">显示已有采样，每 {{data?.seconds}} 秒{{['cpu','network'].includes(key) ? '取均值' : '取最大值'}}。{{key==='alerts' ? '异常为带告警的房间及节点数量。' : ''}}</p>
    </template>
  </section>
</template>
