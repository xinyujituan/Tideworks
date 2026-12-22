<script setup lang="ts">
import { CheckCircle2, CircleAlert, X } from '@lucide/vue'
import { toast } from './data'
</script>
<template>
  <div v-if="toast" role="status" class="toast" :class="{bad:toast.error}">
    <CircleAlert v-if="toast.error"/><CheckCircle2 v-else/><span>{{toast.text}}</span>
    <button class="icon" aria-label="关闭提示" @click="toast=undefined"><X/></button>
  </div>
</template>
