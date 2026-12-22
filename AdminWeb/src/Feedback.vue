<script setup lang="ts">
import { AlertTriangle, Inbox, RefreshCw, LoaderCircle } from '@lucide/vue'
defineProps<{ failure?: string; loading?: boolean; empty?: boolean; title?: string; help?: string }>()
defineEmits<{ retry: [] }>()
</script>
<template>
  <div v-if="failure" role="alert" class="inline-alert"><AlertTriangle/><span>{{failure}}</span>
    <button class="btn small" @click="$emit('retry')" :disabled="loading"><RefreshCw/>重试</button>
  </div>
  <div v-else-if="empty || loading" class="empty" role="status">
    <template v-if="loading"><LoaderCircle class="spin"/>正在读取数据</template>
    <template v-else><Inbox/><b>{{title || '暂无数据'}}</b><span v-if="help">{{help}}</span></template>
  </div>
</template>
