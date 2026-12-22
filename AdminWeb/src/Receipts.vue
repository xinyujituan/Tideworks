<script setup lang="ts">
import { ArrowUpRight } from '@lucide/vue'
import { actions, full, permit, receipts, traceReceipt } from './data'
import Panel from './Panel.vue'

const emit = defineEmits<{ close: [] }>()
const labels = { success: '成功', unknown: '待核对', declined: '未通过' }
</script>

<template>
  <Panel title="最近操作" sub="本次登录 · 最近 10 次确认" side @close="emit('close')">
    <p class="note">这里只记录本标签页收到的结果。刷新网页或退出登录后清除。以实际状态和审计记录为准。</p>
    <article class="receipt" v-for="(item, index) in receipts" :key="index">
      <div class="line">
        <h3>{{actions[item.action] || item.action}}</h3>
        <span class="badge" :class="item.state==='success'?'green':item.state==='unknown'?'amber':'red'">{{labels[item.state]}}</span>
      </div>
      <time>{{full(item.at)}}</time>
      <span v-if="item.id">请求编号 <code>{{item.id}}</code></span>
      <span v-else>未收到请求编号，可按时间、操作类型和账号核对。</span>
      <p v-if="item.state==='unknown'" class="note">重复操作前，请先核对对象当前状态。</p>
      <button v-if="permit()" class="link" @click="traceReceipt(item);emit('close')">
        {{item.id ? '查看审计' : '查询相关操作'}}<ArrowUpRight/>
      </button>
    </article>
  </Panel>
</template>
