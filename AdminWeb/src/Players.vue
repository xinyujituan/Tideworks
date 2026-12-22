<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ChevronRight, Search, Trophy } from '@lucide/vue'
import { api, full, isBanned, permit, query, ratio, session, short, useLoad } from './data'
import type { Player, Page } from './data'
import Feedback from './Feedback.vue'
import Pager from './Pager.vue'
import PlayerDetail from './PlayerDetail.vue'
import Standings from './Standings.vue'
const search = ref(query.value.players)
const input = ref(search.value)
const selected = ref('')
const showStandings = ref(false)
const offset = ref(0)
const limit = 15
const { data, loading, failure, reload } = useLoad(() => api<Page<Player>>('players',
  { search: search.value, offset: offset.value, limit }), () => [search.value,offset.value])
const detail = computed(() => permit('support'))
function filter() {
  if (search.value === input.value.trim() && offset.value === 0) reload()
  else { search.value = input.value.trim(); offset.value = 0 }
  // Keep full account searches only in the visible form, never in URLs.
  query.value = { ...query.value, players: search.value }
}
watch(() => query.value.players, s => { search.value = input.value = s; offset.value = 0; selected.value = '' })
</script>
<template>
  <section class="card listing">
    <form class="toolbar" @submit.prevent="filter">
      <label class="search"><Search/><input type="search" v-model="input" maxlength="100" aria-label="搜索玩家" placeholder="昵称、玩家 ID 或完整账号" @search="filter"/></label>
      <button class="btn primary" :disabled="loading">查询</button>
      <button type="button" v-if="search" class="link subtle" @click="input='';filter()">重置</button>
      <button v-if="session?.standings" type="button" class="btn" @click="showStandings=true"><Trophy/>胜场榜</button>
      <span class="note push">账号已脱敏{{detail ? '' : ' · 仅查看列表'}}</span>
    </form>
    <Feedback :failure="failure" :loading="loading && !data" :empty="!data?.items.length" @retry="reload"
      :title="search ? '未找到匹配玩家' : '尚无玩家注册'" help="完整账号精确匹配，昵称与玩家 ID 支持部分匹配。"/>
    <div class="table-wrap" v-if="data?.items.length">
      <table>
        <thead><tr><th>玩家</th><th>账号</th><th>状态</th><th>战绩</th><th>胜率</th><th>最近登录</th><th>房间</th><th v-if="detail">操作</th></tr></thead>
        <tbody><tr v-for="p in data.items" :key="p.id">
          <td><button v-if="detail" class="record-link" @click="selected=p.id">{{p.name}}</button>
            <strong v-else>{{p.name}}</strong><span v-if="p.isTest" class="badge blue">测试</span>
            <small class="mono" :title="p.id">{{p.id.slice(0,12)}}…</small></td>
          <td class="mono">{{p.account}}</td>
          <td><span class="badge" :class="isBanned(p) ? 'red' : p.online ? 'green' : ''">{{isBanned(p) ? '封禁中' : p.online ? '在线' : '离线'}}</span></td>
          <td>{{p.wins}} 胜 / {{p.matches}} 局</td>
          <td>{{ratio(p.wins,p.matches)}}</td>
          <td :title="full(p.lastLogin)">{{short(p.lastLogin)}}</td>
          <td class="mono">{{p.roomId||'—'}}</td>
          <td v-if="detail"><button class="link" @click="selected=p.id">档案<ChevronRight/></button></td>
        </tr></tbody>
      </table>
    </div>
    <Pager v-if="data" :total="data.total" :limit="limit" v-model="offset"/>
    <Standings v-if="showStandings" @close="showStandings=false" @profile="selected=$event"/>
    <PlayerDetail v-if="selected && detail" :id="selected" @close="selected=''"/>
  </section>
</template>
