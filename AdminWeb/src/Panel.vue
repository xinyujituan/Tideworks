<script setup lang="ts">
import { ref, onMounted, onBeforeUnmount, useId, watch } from 'vue'
import { X } from '@lucide/vue'
import { dialogStack } from './data'
import Toast from './Toast.vue'
const props = defineProps<{ title: string; sub?: string; wide?: boolean; locked?: boolean; side?: boolean }>()
const emit = defineEmits<{ close: [] }>()
const dialog = ref<HTMLDialogElement>()
const content = ref<HTMLDivElement>()
watch(()=>props.title,()=>{ content.value?.scrollTo(0,0) },{flush:'post'})
const close = () => { if (!props.locked) emit('close') }
const id = useId()
onMounted(() => {
  dialog.value?.showModal()
  dialogStack.value.push(id)
})
onBeforeUnmount(() => {
  dialogStack.value = dialogStack.value.filter(i => i!==id)
  dialog.value?.close()
})
</script>
<template>
  <dialog ref="dialog" :class="{ wide, side }" :aria-label="title" @cancel.prevent="close" @click.self="close">
    <div class="dialog-body">
      <header><div><small v-if="sub">{{sub}}</small><h2>{{title}}</h2></div><button class="icon" @click="close" :disabled="locked" aria-label="关闭"><X/></button></header>
      <div ref="content" class="dialog-content"><slot/></div>
      <Toast v-if="dialogStack.at(-1)===id"/>
      <footer v-if="$slots.actions"><slot name="actions"/></footer>
    </div>
  </dialog>
</template>
