<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ChevronRight, Search } from '@lucide/vue'
import { elapsed, full, go, maps } from './data'
import type { Room } from './data'
import { goal } from './competition'
import Panel from './Panel.vue'
import Pager from './Pager.vue'
import Feedback from './Feedback.vue'

const props = defineProps<{ items:Room[]; failure:string }>()
const emit = defineEmits<{ close: []; retry: [] }>()
const input = ref('')
const offset = ref(0)
const limit = 10
const ranked = computed(() => props.items.length>0 && props.items.every(r => (r.queuePosition ?? 0)>0))
const filtered = computed(() => {
  const q = input.value.trim().toLowerCase()
  return props.items.filter(room => [room.id, room.name, maps[room.map] || '',goal(room.victory)].some(s => s.toLowerCase().includes(q)))
})
watch(input,()=>{ offset.value = 0 })
function inspect(room: Room) {
  emit('close')
  go('rooms',room.id,'queued')
}
</script>

<template>
  <Panel title="排队时长" :sub="'当前 '+items.length+' 间 · '+(ranked?'按大厅队列顺序':'最早进入队列的房间在前')" wide @close="emit('close')">
    <div class="toolbar">
      <label class="search"><Search/><input type="search" aria-label="搜索排队房间" placeholder="房号、房名、地图或规则" v-model="input" maxlength="100"/></label>
    </div>
    <p class="note"><template v-if="ranked">搜索和翻页保留全局排位。</template>时长从本次进入队列起算。实际开局还取决于房型、版本与可用容量。</p>
    <Feedback :failure="failure" :empty="!filtered.length" :title="items.length?'没有匹配的排队房间':'当前没有房间排队'"
      help="可以修改搜索条件或返回总览查看最新状态。" @retry="emit('retry')"/>
    <button v-for="room in filtered.slice(offset,offset+limit)" :key="room.id" class="queue-row" @click="inspect(room)">
      <span><strong class="mono">{{room.id}}</strong><small>{{maps[room.map]}}</small><small v-if="room.victory!=null">{{goal(room.victory)}}</small></span>
      <span>{{room.name}}<small>{{room.seats.length}} 席<template v-if="room.unitCost"> · 预算 {{room.unitCost}} 点</template></small>
        <small v-if="room.queueReason" class="queue-note">{{room.queueReason}}</small>
      </span>
      <span><strong><template v-if="room.queuePosition">第 {{room.queuePosition}} 位 · </template>{{elapsed(room.queuedAt)}}</strong>
        <small>{{full(room.queuedAt)}} 进入</small>
      </span>
      <ChevronRight/>
    </button>
    <Pager v-if="filtered.length" v-model="offset" :total="filtered.length" :limit="limit"/>
  </Panel>
</template>
