<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Search, ChevronRight, TriangleAlert } from '@lucide/vue'
import { api, elapsed, full, maps, phases, query, session, short, useLoad } from './data'
import { goal, modes, roomResult, scoreText } from './competition'
import type { Room, Page } from './data'
import Feedback from './Feedback.vue'
import Pager from './Pager.vue'
import RoomDetail from './RoomDetail.vue'

const input = ref(query.value.rooms)
const search = ref(input.value)
const state = ref(query.value.phase)
const mode = ref(-1)
const selected = ref<Room>()
const offset = ref(0)
const limit = 15
const { data, loading, failure, reload } = useLoad(() => api<Page<Room>>('rooms',
  { search:search.value, state:state.value, limit, offset:offset.value, ...(session.value?.roomModes ? { victory:mode.value } : {}) }),
  () => [search.value,state.value,mode.value,offset.value])
function filter() {
  if (search.value === input.value.trim() && offset.value === 0) reload()
  else { search.value = input.value.trim(); offset.value = 0 }
  query.value = { ...query.value, rooms: search.value }
}
watch([state,mode], () => { offset.value = 0 })
watch(() => query.value.rooms, s => { search.value = input.value = s; offset.value = 0 })
watch(() => query.value.phase, phase => { state.value = phase })
const current = computed(() => selected.value && data.value?.items.find(r => r.id === selected.value!.id &&
  (!selected.value!.matchId || r.matchId === selected.value!.matchId)))
const phaseClass = (r: Room) => r.canAbort || r.state==='void' ? 'red' : r.state==='running' ? 'green' :
  r.state==='queued' ? 'amber' : r.state==='finished' ? '' : 'blue'
function clear() { state.value = ''; mode.value = -1; input.value = ''; filter() }
</script>

<template>
  <section class="card listing">
    <form class="toolbar" @submit.prevent="filter">
      <label class="search"><Search/><input type="search" v-model="input" placeholder="房间号、对局、玩家、节点" aria-label="搜索房间" maxlength="100" @search="filter"/></label>
      <select v-model="state" aria-label="房间状态">
        <option value="">全部状态</option>
        <option v-for="(name,k) in phases" :key="k" :value="k">{{name}}</option>
      </select>
      <select v-if="session?.roomModes" v-model="mode" aria-label="胜利规则">
        <option :value="-1">全部规则</option>
        <option v-for="(name,id) in modes" :key="id" :value="id">{{name}}</option>
      </select>
      <button class="btn primary" :disabled="loading">查询</button>
      <button type="button" class="link subtle" v-if="search || state || mode!==-1" @click="clear">重置</button>
      <span class="note push">当前房间与历史对局</span>
    </form>
    <Feedback :loading="loading && !data" :failure="failure" :empty="!data?.items.length"
      :title="search || state || mode!==-1 ? '没有匹配的房间或对局' : '尚无房间记录'" help="可以使用玩家昵称、玩家 ID 或房间编号查找。" @retry="reload"/>
    <div class="table-wrap" v-if="data?.items.length">
      <table>
        <thead><tr><th>房间 / 编号</th><th>状态</th><th>地图 / 规则</th><th>真人 / AI</th><th>节点</th><th>开局时间</th><th>战绩 / 排队</th><th>操作</th></tr></thead>
        <tbody>
          <tr v-for="r in data.items" :key="r.id+r.matchId" @dblclick="selected=r">
            <td><button class="record-link" @click="selected=r">{{r.name || r.id}}</button><small class="mono">{{r.id}}</small></td>
            <td><span class="badge" :class="phaseClass(r)">{{phases[r.state]}}</span>
              <span v-if="r.warning" class="warn-text" :title="r.warning"><TriangleAlert/></span></td>
            <td>{{maps[r.map]}}<small v-if="r.victory != null">{{goal(r.victory)}}<span v-if="r.freeAlliance"> · 自由结盟</span></small></td>
            <td>{{r.seats.filter(s=>!s.ai).length}} / {{r.seats.filter(s=>s.ai).length}}</td>
            <td class="mono">{{r.nodeId || '—'}}</td>
            <td :title="full(r.startedAt)">{{short(r.startedAt)}}</td>
            <td><template v-if="r.state==='queued' && r.queuePosition">
              第 {{r.queuePosition}} 位<small>{{elapsed(r.queuedAt)}}</small>
            </template><template v-else>{{r.state==='queued' ? elapsed(r.queuedAt) : roomResult(r) || '—'}}
              <small v-if="scoreText(r)">{{scoreText(r)}}</small></template></td>
            <td><button class="link" @click="selected=r">详情<ChevronRight/></button></td>
          </tr>
        </tbody>
      </table>
    </div>
    <Pager v-if="data" :total="data.total" :limit="limit" v-model="offset"/>
    <RoomDetail v-if="current" :room="current" @close="selected=undefined"/>
  </section>
</template>
