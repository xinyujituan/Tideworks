<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { ArrowUpRight, ChevronRight, Search } from '@lucide/vue'
import { actions, api, full, go, iso, outcomes, receiptLookup, short, useLoad, user } from './data'
import type { Page, Audit, Receipt } from './data'
import Feedback from './Feedback.vue'
import Pager from './Pager.vue'
import Panel from './Panel.vue'
import Diff from './Diff.vue'
const initial = () => ({ actor: '', action: '', target: '', search: '', state: '', from: '', until: '' })
function relatedFilter(item?: Receipt) {
  return { ...initial(), search: item?.id || '',
    actor: item && !item.id ? user.value?.name || '' : '', action: item && !item.id ? item.action : '' }
}
const fields = reactive(relatedFilter(receiptLookup.value))
const filter = ref({ ...fields })
receiptLookup.value = undefined
const selected = ref<Audit>()
const related = computed(() => {
  const item = selected.value
  if (!item || !item.target || item.target.length > 100) return
  switch (item.action.split('.')[0]) {
    case 'node': return { label: '查看节点', open: () => go('nodes',item.target) }
    case 'room': return { label: '查看房间', open: () => go('rooms',item.target) }
    case 'player': return { label: '查看玩家', open: () => go('players',item.target) }
    case 'policy': return { label: '查看当前配置', open: () => { location.hash='operations' } }
  }
})
const allFields = ref(false)
function view(item: Audit) { allFields.value = false; selected.value = item }
const offset = ref(0)
const limit = 15
const { data, failure, loading, reload } = useLoad(() => api<Page<Audit>>('audit', {
  ...filter.value, from: iso(filter.value.from), until: iso(filter.value.until), offset: offset.value, limit
}), () => [filter.value,offset.value], false)
function search() { offset.value = 0; filter.value = { ...fields } }
function reset() { Object.assign(fields,initial()); search() }
watch(receiptLookup, item => {
  if (!item) return
  receiptLookup.value = undefined
  selected.value = undefined
  Object.assign(fields,relatedFilter(item))
  search()
})
const tone = (s: string) => s==='success'?'green':s==='pending'?'amber':s==='rejected'?'':'red'
</script>

<template>
  <section class="card listing">
    <form class="audit-form" @submit.prevent="search">
      <label>管理员<input v-model="fields.actor" placeholder="操作账号" maxlength="32"/></label>
      <label>操作类型<select v-model="fields.action">
        <option value="">全部操作</option><option v-for="(name,k) in actions" :key="k" :value="k">{{name}}</option>
      </select></label>
      <label>操作对象<input v-model="fields.target" maxlength="120" placeholder="对象编号或账号"/></label>
      <label>执行结果<select v-model="fields.state">
        <option value="">全部结果</option><option v-for="(name,k) in outcomes" :key="k" :value="k">{{name}}</option>
      </select></label>
      <label>开始时间<input type="datetime-local" v-model="fields.from"/></label>
      <label>结束时间<input type="datetime-local" v-model="fields.until"/></label>
      <label>请求 ID<input v-model="fields.search" maxlength="32" placeholder="支持部分编号"/></label>
      <div class="chips"><button class="btn primary" :disabled="loading"><Search/>查询</button><button type="button" class="link subtle" @click="reset">重置</button></div>
    </form>
    <Feedback :failure="failure" :loading="loading&&!data" :empty="!data?.items.length" title="没有符合条件的记录" help="调整时间范围或减少筛选条件。" @retry="reload"/>
    <div class="table-wrap" v-if="data?.items.length">
      <table>
        <thead><tr><th>时间</th><th>管理员</th><th>操作</th><th>对象</th><th>结果</th><th>理由或说明</th><th>记录</th></tr></thead>
        <tbody><tr v-for="item in data.items" :key="item.requestId" @dblclick="view(item)">
          <td :title="full(item.at)">{{short(item.at)}}</td>
          <td>{{item.actor}}</td><td>{{actions[item.action] || item.action}}</td>
          <td><span class="ellip mono" :title="item.target">{{item.target||'—'}}</span></td>
          <td><span class="badge" :class="tone(item.outcome)">{{outcomes[item.outcome]}}</span></td>
          <td><span class="ellip" :title="item.reason||item.message">{{item.reason||item.message}}</span></td>
          <td><button class="link" @click="view(item)">详情<ChevronRight/></button></td>
        </tr></tbody>
      </table>
    </div>
    <Pager v-if="data" v-model="offset" :limit="limit" :total="data.total"/>
    <Panel v-if="selected" :title="actions[selected.action] || selected.action" :sub="'审计记录 · '+full(selected.at)" wide @close="selected=undefined">
      <dl class="pairs">
        <dt>请求 ID</dt><dd class="mono">{{selected.requestId}}</dd>
        <dt>管理员</dt><dd>{{selected.actor}}</dd>
        <dt>操作类型</dt><dd class="mono">{{selected.action}}</dd>
        <dt>操作对象</dt><dd>{{selected.target||'—'}}</dd>
        <dt>操作理由</dt><dd>{{selected.reason||'—'}}</dd>
        <dt>执行结果</dt><dd><span class="badge" :class="tone(selected.outcome)">{{outcomes[selected.outcome]}}</span> {{selected.message}}</dd>
      </dl>
      <div v-if="selected.outcome==='pending'" class="notice caution">执行结果尚未确认。请先核对对象的实际状态，避免重复操作。</div>
      <div v-if="selected.before || selected.after" class="line audit-diff">
        <h3>{{allFields ? '完整记录' : '变更字段'}}</h3>
        <button class="link" @click="allFields=!allFields">{{allFields ? '只看变化' : '查看全部字段'}}</button>
      </div>
      <Diff :before="selected.before" :after="selected.after" :all="allFields"/>
      <template #actions v-if="related">
        <button class="btn" @click="related.open">{{related.label}}<ArrowUpRight/></button>
      </template>
    </Panel>
  </section>
</template>
