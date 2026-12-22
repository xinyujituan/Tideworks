<script setup lang="ts">
import { computed, ref } from 'vue'
import { ChartColumn, Table2 } from '@lucide/vue'
import { count } from './data'
import type { DayMetrics } from './data'
const props=defineProps<{days: DayMetrics[]}>()
const tabular=ref(false)
const hover=ref('')
const high=computed(() => Math.max(1, ...props.days.map(d=>d.launches)))
const value=computed(() => props.days.find(d=>d.day===hover.value) ?? props.days.at(-1))
const tickLabel = (i:number) => props.days.length<=7 || i%6===0 || i===props.days.length-1
const label = (d:DayMetrics) => d.day+'，启动 '+count(d.launches)+' 次，'+count(d.players)+' 人，新增账号 '+count(d.registrations)+' 个，结算 '+count(d.tideFinished)+' 局'
</script>

<template>
  <section v-if="value" class="card daily">
    <div class="section-heading">
      <h2><ChartColumn/>每日启动</h2>
      <button v-if="days.length>1" class="link subtle" :aria-pressed="tabular" @click="tabular=!tabular">
        <template v-if="tabular"><ChartColumn/>查看图表</template>
        <template v-else><Table2/>查看明细</template>
      </button>
    </div>
    <div v-if="tabular||days.length===1" class="table-wrap bordered">
      <table>
        <thead><tr><th>日期（UTC）</th><th>新增账号</th><th>启动人数</th><th>启动次数</th><th>已结算对局</th></tr></thead>
        <tbody><tr v-for="d in [...days].reverse()" :key="d.day">
          <td>{{d.day}}</td><td>{{count(d.registrations)}}</td><td>{{count(d.players)}}</td><td>{{count(d.launches)}}</td><td>{{count(d.tideFinished)}}</td>
        </tr></tbody>
      </table>
    </div>
    <template v-else>
      <div class="selection">
        <span>{{value.day.slice(5)}}</span><span class="opened">启动 <b>{{count(value.launches)}}</b> 次</span>
        <span class="people">去重 <b>{{count(value.players)}}</b> 人</span>
        <small>新增 {{count(value.registrations)}} 个账号　·　结算 {{count(value.tideFinished)}} 局</small>
      </div>
      <div class="bars" @mouseleave="hover=''">
        <div class="scale" aria-hidden="true"><span>{{count(high)}}</span><span>0</span></div>
        <div class="columns" :class="{month:days.length>7}">
          <button v-for="(d,i) in days" :key="d.day" :class="{selected:value.day===d.day}"
            :aria-label="label(d)" @focus="hover=d.day" @mouseenter="hover=d.day" @click="hover=d.day">
            <i :style="{height:(100*d.launches/high)+'%'}"></i><i :style="{height:(100*d.players/high)+'%'}"></i>
            <span v-if="tickLabel(i)" :class="{odd:i%2===1}">{{d.day.slice(5)}}</span>
          </button>
        </div>
      </div>
      <small v-if="days.every(d=>!d.launches)">所选日期内暂无游戏启动记录。</small>
    </template>
  </section>
</template>

<style scoped>
.daily,.selection,.bars,.columns { display:flex }
.daily { flex-direction:column; gap:15px }
.selection { flex-wrap:wrap; gap:7px 16px; align-items:center; color:#48626d; font-size:13px }
.selection b { font-weight:650; color:#193f49 }
.opened::before,.people::before { content:""; background:#118581; margin-right:6px; display:inline-block; width:9px; height:9px; border-radius:2px }
.people::before { background:#ec9659 }
.bars { gap:12px; padding:9px 8px 22px 0 }
.scale { font-size:11px; color:var(--muted); display:flex; flex-direction:column; justify-content:space-between; margin-block:-8px; text-align:right }
.columns { flex:1; border-block:1px solid #e2eaec; height:126px; background:linear-gradient(transparent 49.5%,#eaf0f1 50%,transparent 50.5%) }
.columns button { flex:1 1 0; min-width:0; align-items:flex-end; position:relative; gap:min(4px,8%) }
.columns button i { width:28%; max-width:26px; background:#118581; border-radius:3px 3px 0 0 }
.columns button i+i { background:#ec9659 }
.columns button.selected { background:#157e810c }
.columns button span { position:absolute; top:calc(100% + 6px); font-size:11px; color:var(--muted) }
.columns.month button:last-child span { right:0 }
.columns.month button:first-child span { left:0 }
.columns button.selected span { color:var(--sea); font-weight:600 }
@media(max-width:540px){
  .columns:not(.month) button span.odd,.columns.month button:nth-child(12n+7) span { display:none }
  .columns.month button { gap:1px }
  .columns.month button i { width:40% }
  .columns.month button:nth-last-child(6) span { display:none }
  .bars { padding-right:0 }
}
</style>
