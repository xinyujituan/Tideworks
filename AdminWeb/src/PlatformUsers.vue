<script setup lang="ts">
import { ref, watch } from 'vue'
import { Search } from '@lucide/vue'
import { api, count, full, permit, useLoad } from './data'
import type { Catalog, Page, PlatformUser } from './data'
import Feedback from './Feedback.vue'
import Panel from './Panel.vue'
import Pager from './Pager.vue'
import PlayerDetail from './PlayerDetail.vue'
const props = defineProps<{ game: Catalog; days: number }>()
defineEmits<{close:[]}>()
const search=ref(''), input=ref(''), state=ref(''), selected=ref('')
const offset=ref(0), limit=10
watch(state,()=>{ offset.value=0 })
const {data,loading,failure,reload}=useLoad(()=>api<Page<PlatformUser>&{first:string;today:string}>('platformUsers',{
  target:props.game.id,days:props.days,state:state.value,offset:offset.value,search:search.value,limit
}),()=>[props.game.id,props.days,state.value,offset.value,search.value],true,false)
function filter() {
  if (input.value.trim()===search.value && !offset.value) reload()
  else {offset.value=0; search.value=input.value.trim()}
}
</script>
<template>
  <Panel title="启动明细" :sub="game.title" wide side @close="$emit('close')">
    <div class="stack">
      <form class="game-search" @submit.prevent="filter">
        <label class="search"><Search/><input type="search" aria-label="查询启动明细" v-model="input" maxlength="100" @search="filter" placeholder="按昵称或玩家 ID 查询"/></label>
        <button class="btn primary" :disabled="loading">查询</button>
      </form>
      <div class="chips">
        <button v-for="t in [{id:'',label:'全部账号'},{id:'opened',label:'期间启动'},{id:'never',label:'从未启动'}]"
          :key="t.id" class="chip" :aria-pressed="state===t.id" :class="{active:state===t.id}" @click="state=t.id">{{t.label}}</button>
      </div>
      <p class="note" v-if="data">{{data.first}} 至 {{data.today}} · UTC　按最近启动时间排序，从未启动的账号按注册时间排序。</p>
      <Feedback :loading="loading&&!data" :failure="failure" :empty="!data?.items.length" title="没有匹配的账号" @retry="reload"/>
      <div class="catalog-users" v-if="data?.items.length">
        <article v-for="u in data.items" :key="u.id">
          <div><button v-if="permit('support')" class="record-link" @click="selected=u.id">{{u.name}}</button>
            <b v-else>{{u.name}}</b><span v-if="u.test" class="badge blue">测试</span>
            <small class="mono" :title="u.id">{{u.id}}</small></div>
          <div class="user-kpi"><span>期间启动 <b>{{count(u.launches)}}</b> 次</span>
            <span>累计启动 <b>{{count(u.allLaunches)}}</b> 次</span>
            <span v-if="u.allFinished!=null">累计结算 <b>{{count(u.allFinished)}}</b> 局</span>
          </div>
          <small v-if="u.lastPlayed">最近启动 {{full(u.lastPlayed)}}　·　首次启动 {{full(u.firstPlayed)}}</small>
          <small v-else>尚无启动记录　·　注册于 {{full(u.created)}}</small>
        </article>
      </div>
      <Pager v-if="data" :total="data.total" :limit="limit" v-model="offset"/>
    </div>
    <PlayerDetail v-if="selected && permit('support')" :id="selected" @close="selected=''"/>
  </Panel>
</template>

<style scoped>
.game-search { display:grid; grid-template-columns:minmax(0,1fr) auto; gap:12px }
.game-search .search { width:100%; min-width:0; max-width:none }
.catalog-users article { padding:14px 0; border-top:1px solid var(--soft); overflow-wrap:anywhere }
.catalog-users article:last-child { padding-bottom:0 }
.catalog-users .mono { margin-left:10px; font-size:11px; user-select:all }
.user-kpi { display:flex; gap:4px 18px; flex-wrap:wrap; margin-block:7px; font-size:13px }
.user-kpi b { color:var(--sea) }
@media(max-width:520px) {
  .chips {gap:7px}
  .catalog-users .mono { display:block; margin:4px 0 0 }
  .catalog-users .record-link { white-space:normal; text-align:left; overflow-wrap:anywhere }
}
</style>
