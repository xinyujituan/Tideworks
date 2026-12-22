<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Check } from '@lucide/vue'
import type { Policy } from './data'
import { groups, same, type Group } from './policy'
import Panel from './Panel.vue'
import Diff from './Diff.vue'

const props = defineProps<{ original: Policy; draft: Policy; live: Policy }>()
const emit = defineEmits<{ close: []; merge: [policy: Policy] }>()
const choices = ref<Record<string, 'local' | 'live' | undefined>>({})
watch(() => props.live.revision, () => { choices.value = {} })

function part(value: Policy, group: Group) {
  return Object.fromEntries(group.keys.map(key => [key, value[key]]))
}
const local = computed(() => groups.filter(group =>
  !same(props.original, props.draft, group) && !same(props.live, props.draft, group)))
const conflicts = computed(() => local.value.filter(group => !same(props.original, props.live, group)))
const liveOnly = computed(() => groups.filter(group =>
  same(props.original, props.draft, group) && !same(props.live, props.original, group)))
const ready = computed(() => conflicts.value.every(group => !!choices.value[group.name]))
const merged = computed(() => {
  const policy: Policy = { ...props.live }
  for (const group of local.value) {
    if (conflicts.value.includes(group) && choices.value[group.name] !== 'local') continue
    Object.assign(policy, part(props.draft, group))
  }
  policy.maps = [...policy.maps]
  return policy
})
</script>

<template>
  <Panel title="核对草稿" :sub="'草稿基于 v'+original.revision+' · 线上 v'+live.revision" wide @close="emit('close')">
    <div class="stack">
      <p class="notice">合并只更新本页草稿，仍需预览并确认才会发布。</p>
      <p v-if="liveOnly.length" class="note">沿用最新线上配置的项目有{{liveOnly.map(group => group.name).join('、')}}。</p>
      <section v-for="group in conflicts" :key="group.name" class="merge-conflict">
        <h3>{{group.name}}有两份不同的更改</h3>
        <Diff :before="part(live, group)" :after="part(draft, group)" left="线上配置" right="我的草稿" all/>
        <label>{{group.name}}取值
          <select v-model="choices[group.name]">
            <option :value="undefined" disabled>选择保留哪一份</option>
            <option value="live">采用线上配置</option>
            <option value="local">保留我的修改</option>
          </select>
        </label>
      </section>
      <template v-if="ready">
        <h3>合并后相对线上版本的变化</h3>
        <Diff :before="live" :after="merged" left="线上配置" right="合并草稿"/>
      </template>
    </div>
    <template #actions>
      <button class="btn" @click="emit('close')">取消</button>
      <button class="btn primary" :disabled="!ready" @click="emit('merge', merged)"><Check/>合并到草稿</button>
    </template>
  </Panel>
</template>
