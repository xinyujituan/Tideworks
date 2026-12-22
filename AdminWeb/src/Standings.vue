<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { nationTotals } from './nations'
import { Search } from '@lucide/vue'
import { api, count, full, maps, permit, ratio, session, short, useLoad } from './data'
import { modes } from './competition'
import type { Table } from './competition'
import Panel from './Panel.vue'
import Feedback from './Feedback.vue'
import Pager from './Pager.vue'

const emit = defineEmits<{ close:[]; profile:[id:string] }>()
const mode = ref(-1)
const map = ref(-1)
const days = ref(7)
const test = ref(!!session.value?.test)
const input = ref('')
const search = ref('')
const offset = ref(0)
const limit = 15
// Recalculate on an explicit filter, page or refresh action, not on the
// live machine heartbeat. A user searching must retain their global rank.
const { data, failure, loading, reload } = useLoad(() => api<Table>('standings',{
  victory:mode.value, days:days.value, testAccounts:test.value, search:search.value, offset:offset.value, limit,
  ...(session.value?.mapStandings ? {map:map.value} : {})
}),()=>[mode.value,map.value,days.value,test.value,search.value,offset.value],false,false)
const choices = computed(()=>nationTotals(data.value?.nations))
watch([mode,map,days,test],()=>{offset.value=0},{flush:'sync'})
function filter() {
  if (!offset.value && search.value === input.value.trim()) reload()
  else { offset.value=0; search.value=input.value.trim() }
}
</script>
<template>
  <Panel title="胜场榜" sub="潮界工事 · 已结算对局" wide side @close="emit('close')">
    <div class="stack standings">
      <div class="filters" :class="{legacy:!session?.mapStandings}">
        <label>胜利规则<select v-model="mode">
          <option :value="-1">全部规则</option>
          <option v-for="(name,key) in modes" :key="key" :value="key">{{name}}</option>
        </select></label>
        <label v-if="session?.mapStandings">地图<select v-model="map">
          <option :value="-1">全部地图</option>
          <option v-for="(name,key) in maps" :key="key" :value="key">{{name}}</option>
        </select></label>
        <label>统计区间<select v-model="days">
          <option :value="1">今日</option><option :value="7">近 7 天</option>
          <option :value="30">近 30 天</option><option :value="0">全部时间</option>
        </select></label>
        <label>账号类型<select v-model="test">
          <option :value="false">正式账号</option><option :value="true">测试账号</option>
        </select></label>
      </div>
      <form class="toolbar" @submit.prevent="filter">
        <label class="search"><Search/><input v-model="input" aria-label="搜索榜单" type="search" placeholder="昵称或玩家 ID" maxlength="100" @search="filter"/></label>
        <button type="submit" class="btn primary" :disabled="loading">查询</button>
        <button v-if="search" class="link subtle" type="button" @click="input='';filter()">清除</button>
      </form>
      <div class="summary" v-if="data">
        <span>{{data.first ? data.first+' 至 ' : '截至 '}}{{data.today}} · UTC</span>
        <b>{{count(data.players)}} 人 · {{count(data.finished)}} 场</b>
      </div>
      <details v-if="choices.length" class="country-panel">
        <summary>参战国家统计</summary>
        <p class="note">按当前筛选项统计真人出场人次，每人每局计一次。只含支持国家选择的已结算对局，不受玩家搜索和翻页影响。</p>
        <ol class="national-results">
          <li v-for="s in choices" :key="s.faction">
            <strong>{{s.name}}</strong>
            <span>{{count(s.picks)}} 次</span>
            <small v-if="s.picks">{{count(s.wins)}} 胜 · {{count(s.draws)}} 平 · {{count(s.picks-s.wins-s.draws)}} 负</small>
            <small v-else>暂无出场</small>
          </li>
        </ol>
      </details>
      <p v-else-if="data?.nations?.length" class="notice caution">国家统计记录异常，本页已隐藏这项统计。</p>
      <p class="note">按个人胜场排名，同胜场并列。搜索和翻页保留名次。含人机对局，胜率按全部有效场次计算，含平局。作废局和电脑席位不计。</p>
      <Feedback :failure="failure" :loading="loading&&!data" :empty="!data?.items.length"
        :title="search?'榜单中未找到该玩家':'该范围内暂无战绩'" help="可切换筛选项。" @retry="reload"/>
      <div v-if="data?.items.length" class="board" role="table" aria-label="个人胜场排名">
        <div class="head" role="row">
          <span v-for="field in ['名次','玩家','胜 / 平 / 负','胜率','最近结算']" :key="field" role="columnheader">{{field}}</span>
        </div>
        <div v-for="p in data.items" role="row" :key="p.id">
          <b role="cell" :class="{ top:p.rank<=3 }">{{p.rank}}</b>
          <span role="cell" class="name">
            <button v-if="permit('support')" class="record-link" @click="emit('profile',p.id)">{{p.name}}</button>
            <strong v-else>{{p.name}}</strong>
            <small :title="p.id" class="mono">{{p.id.slice(0,11)}}…</small>
          </span>
          <span role="cell" class="wl"><strong>{{count(p.wins)}}</strong> / {{count(p.draws)}} / {{count(p.losses)}}
            <small>共 {{count(p.matches)}} 局</small></span>
          <span role="cell">{{ratio(p.wins,p.matches)}}</span>
          <span role="cell" class="ended" :title="full(p.latest)">{{short(p.latest)}}</span>
        </div>
      </div>
      <Pager v-if="data" :total="data.total" :limit="limit" v-model="offset"/>
    </div>
  </Panel>
</template>
<style scoped>
.country-panel { border-block:1px solid var(--line); padding:12px 0 }
.country-panel summary { color:var(--sea); font-weight:650; cursor:pointer }
.country-panel p { margin:12px 0 }
.national-results { list-style:none; display:grid; grid-template-columns:repeat(auto-fit,minmax(150px,1fr)); gap:10px; margin:0; padding:0 }
.national-results li { display:grid; grid-template-columns:1fr auto; gap:5px; background:#f2f7f8; padding:10px 12px; border-radius:6px; font-size:13px; font-variant-numeric:tabular-nums }
.national-results small { grid-column:1/-1; font-size:12px; color:var(--muted) }
.standings { gap:15px }
.filters { display:grid; grid-template-columns:repeat(auto-fit,minmax(130px,1fr)); gap:12px }
.toolbar .search { flex:1 1 120px; min-width:0 }
.summary { display:flex; justify-content:space-between; flex-wrap:wrap; gap:8px;
  background:#edf6f5; color:#215f60; padding:10px 12px; border-radius:7px; font-size:13px }
.board { border:1px solid var(--line); border-radius:9px; overflow:hidden }
.board>div { display:grid; grid-template-columns:minmax(35px,auto) minmax(96px,1.3fr) minmax(80px,1fr) minmax(55px,auto) minmax(93px,auto);
  gap:10px; align-items:center; padding:13px 14px; font-size:13px }
.board>div+div { border-top:1px solid var(--line) }
.board>.head { background:#f4f8f9; color:#546b77; padding-block:9px; font-size:12px }
.name>* { display:block; overflow-wrap:anywhere; white-space:normal; text-align:left; max-width:100% }
.board small { display:block; font-size:12px; margin-top:3px }
.top,.wl strong { color:var(--sea) }
.board>div>b { text-align:center; margin-right:10px }
.ended { color:var(--muted); font-size:12px }
@media(max-width:560px) {
  .filters { grid-template-columns:repeat(2,minmax(0,1fr)); gap:10px }
  .filters.legacy>label:first-child { grid-column:1/-1 }
  .board>div { grid-template-columns:26px minmax(70px,1fr) minmax(0,.84fr) minmax(44px,auto);
    padding:11px 8px; column-gap:8px; row-gap:6px; font-size:12px }
  .board>div>b { margin-right:0 }
  .board .head span:last-child { display:none }
  .board .ended { grid-column:2/-1 }
  .ended::before { content:"最近结算　" }
  .board .mono { white-space:nowrap; overflow:hidden; text-overflow:ellipsis }
}
</style>
