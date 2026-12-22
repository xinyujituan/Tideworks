<script setup lang="ts">
import { ref } from 'vue'
import { Undo2 } from '@lucide/vue'
import { actions, api, full, start, useLoad } from './data'
import type { Catalog, CatalogChange, Page } from './data'
import Feedback from './Feedback.vue'
import Panel from './Panel.vue'
import Pager from './Pager.vue'
import Diff from './Diff.vue'
const props=defineProps<{game:Catalog}>()
const emit=defineEmits<{close:[]}>()
const offset=ref(0),limit=6
const {data,failure,loading,reload}=useLoad(()=>api<Page<CatalogChange>>('platformHistory',{
  target:props.game.id,offset:offset.value,limit
}),()=>[props.game.id,offset.value,props.game.revision],false,false)
function same(a:Catalog,b:Catalog) {
  return a.available===b.available && a.displayOrder===b.displayOrder && a.description===b.description
}
function restore(c:CatalogChange) {
  const game=props.game
  start({action:'platform.rollback',target:game.id,title:game.title+' · 恢复至 v'+c.before.revision,
    reference:c.requestId, catalog:game, context:'以选定操作前的简介、展示顺序和入口状态生成新版本。保留所有启动记录和战绩。',
    applied:()=>emit('close')})
}
</script>
<template>
  <Panel title="入口变更记录" :sub="game.title+' · 当前版本 v'+game.revision" wide side @close="emit('close')">
    <div class="stack">
      <p class="note">按发布先后倒序排列。可以恢复至每次变更之前的版本。</p>
      <Feedback :failure="failure" :loading="loading&&!data" :empty="!data?.items.length" title="尚无入口变更" @retry="reload"/>
      <article class="entry" v-for="c in data?.items" :key="c.requestId">
        <h3>{{actions[c.action]}} <small>v{{c.before.revision}} → v{{c.after.revision}}</small></h3>
        <small>{{full(c.at)}}　·　{{c.actor}}</small>
        <p>{{c.reason}}</p>
        <Diff :before="c.before" :after="c.after"/>
        <button v-if="!same(c.before,game)" class="btn small" @click="restore(c)"><Undo2/>恢复至 v{{c.before.revision}}</button>
        <small v-else>变更前的内容与当前入口配置相同</small>
      </article>
      <Pager v-if="data" :total="data.total" :limit="limit" v-model="offset"/>
    </div>
  </Panel>
</template>

<style scoped>
.entry>.diff { display:block }
.entry { grid-template-columns:minmax(0,1fr) }
</style>
