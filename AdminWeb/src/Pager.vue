<script setup lang="ts">
import { ChevronLeft, ChevronRight } from '@lucide/vue'
import { watch } from 'vue'
const props = defineProps<{ total: number; limit: number }>()
const offset = defineModel<number>({ required: true })
// When the final item leaves the room list during auto-refresh, move to the
// last available page. Filter changes reset the offset in the owning view.
watch(() => props.total, count => {
  if (offset.value > 0 && offset.value >= count)
    offset.value = Math.max(0, Math.ceil(count / props.limit) - 1) * props.limit
}, { immediate:true })
</script>
<template>
  <div class="pager"><span>共 {{total}} 条</span><div>
    <button class="icon" :disabled="offset === 0" aria-label="上一页" @click="offset=Math.max(0,offset-limit)"><ChevronLeft/></button>
    <span>{{Math.floor(offset/limit)+1}} / {{Math.max(1, Math.ceil(total/limit))}}</span>
    <button class="icon" :disabled="offset+limit>=total" aria-label="下一页" @click="offset+=limit"><ChevronRight/></button>
  </div></div>
</template>
