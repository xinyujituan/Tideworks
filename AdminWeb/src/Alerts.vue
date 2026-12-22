<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ChevronRight, Search } from '@lucide/vue'
import { go } from './data'
import Panel from './Panel.vue'
import Pager from './Pager.vue'
import Feedback from './Feedback.vue'

type Alert = { page:'nodes'|'rooms'; key:string; label:string; text:string; urgent:boolean }
const props = defineProps<{ items:Alert[]; failure:string }>()
const emit = defineEmits<{ close: []; retry: [] }>()
const input = ref('')
const type = ref('')
const offset = ref(0)
const limit = 12
const filtered = computed(() => {
  const text = input.value.trim().toLowerCase()
  return props.items.filter(item => (!type.value || item.page===type.value) &&
    (item.label+' '+item.text).toLowerCase().includes(text))
})
watch([input,type],()=>{ offset.value = 0 })
watch(filtered, list=>{
  if (offset.value>=list.length) offset.value=Math.floor(Math.max(0,list.length-1)/limit)*limit
})
function inspect(item: Alert) {
  emit('close')
  go(item.page,item.key)
}
</script>

<template>
  <Panel title="运行提示" :sub="'全部 '+items.length+' 项 · 未就绪节点与停滞对局优先'" wide @close="emit('close')">
    <div class="toolbar">
      <label class="search"><Search/><input type="search" aria-label="搜索运行提示" placeholder="节点、房号或提示内容" v-model="input" maxlength="100"/></label>
      <select v-model="type" aria-label="运行提示类型">
        <option value="">全部类型</option>
        <option value="nodes">对局节点</option>
        <option value="rooms">房间与对局</option>
      </select>
    </div>
    <Feedback :failure="failure" :empty="!filtered.length" :title="items.length?'没有匹配的提示':'当前提示已全部消失'"
      help="可以修改筛选条件或返回总览查看最新数据。" @retry="emit('retry')"/>
    <button v-for="item in filtered.slice(offset,offset+limit)" :key="item.label" class="alert-row" @click="inspect(item)">
      <strong>{{item.label}}</strong><span>{{item.text}}</span><ChevronRight/>
    </button>
    <Pager v-if="filtered.length" v-model="offset" :total="filtered.length" :limit="limit"/>
  </Panel>
</template>
