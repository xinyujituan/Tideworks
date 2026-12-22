<script setup lang="ts">
import { computed, onBeforeUnmount, ref, shallowRef, watch } from 'vue'
import { History, Megaphone, Save, SlidersHorizontal, Wrench, RotateCcw, ChevronRight, MapPinned } from '@lucide/vue'
import { api, full, iso, levels, local, maps, permit, policyDraft, session, sizes, start, useLoad, user } from './data'
import type { Page, Policy, Version } from './data'
import { same } from './policy'
import Feedback from './Feedback.vue'
import Diff from './Diff.vue'
import Panel from './Panel.vue'
import Pager from './Pager.vue'
import PolicyMerge from './PolicyMerge.vue'

const { data, failure, loading, reload } = useLoad(() => api<Policy>('policy'), () => '', false)
const limit = 6
const offset = ref(0)
const { data: history, failure: historyFailure, loading: historyLoading, reload: historyRetry } =
  useLoad(() => api<Page<Version>>('policyHistory', { offset: offset.value, limit }), () => offset.value, false, false)
const initialUser = user.value
const original = shallowRef<Policy | undefined>(policyDraft.value?.original)
const current = ref<Policy | undefined>(policyDraft.value?.current)
const past = ref<Version>()
const resolving = ref(false)
const pendingRevision = ref<number>()
const stale = computed(() => !!original.value && !!data.value && original.value.revision !== data.value.revision)
const canEdit = computed(() => permit('operator'))
const tideMaps = [0,3,4,5,6,7]
const changed = computed(() => !!current.value && !!original.value && !same(current.value, original.value))
onBeforeUnmount(() => {
  policyDraft.value = initialUser === user.value && canEdit.value && original.value && current.value &&
    changed.value && !pendingRevision.value ? { original: original.value, current: current.value } : undefined
})
function reset() {
  if (data.value) {
    original.value = data.value
    current.value = structuredClone(data.value)
  }
  resolving.value = false
  policyDraft.value = undefined
}
function merge(policy: Policy) {
  if (!data.value || policy.revision !== data.value.revision) return
  reset()
  current.value = policy
}
watch(data, next => {
  if (!next) return
  if (pendingRevision.value && next.revision > pendingRevision.value) {
    pendingRevision.value = undefined
    reset()
  } else if (!current.value || !original.value || !changed.value) reset()
})
function applied(revision: number, keep: boolean) {
  if (!keep) pendingRevision.value = revision
  offset.value = 0
  past.value = undefined
}
function publish() {
  if (!data.value || !current.value || !changed.value || stale.value || pendingRevision.value || loading.value) return
  const revision = data.value.revision
  start({ action: 'policy.publish', target: 'policy', title: '运营配置 v'+revision, value: revision,
    policy: current.value, context: '请核对新版本、维护时间及地图池，再填写变更理由。', applied: () => applied(revision, false) })
}
function rollback() {
  if (!data.value || !past.value || pendingRevision.value) return
  const revision = data.value.revision
  start({ action: 'policy.rollback', target: 'policy', title: '运营配置 v'+past.value.policy.revision,
    value: revision, reference: String(past.value.policy.revision), applied: () => applied(revision, changed.value) })
}
function when(field: 'maintenanceFrom'|'maintenanceUntil', e: Event) {
  if (current.value) current.value[field] = iso((e.target as HTMLInputElement).value)
}
function clear() {
  if (current.value) current.value.maintenanceFrom = current.value.maintenanceUntil = null
}
</script>

<template>
  <Feedback :failure="failure" :loading="loading&&!data" @retry="reload"/>
  <div v-if="current && data" class="ops-layout">
    <form class="card ops-edit" @submit.prevent="publish">
      <div class="section-heading">
        <h2>当前配置 <span class="badge green">v{{data.revision}}</span></h2>
        <span class="note">{{canEdit ? pendingRevision ? '正在读取已发布配置' : changed ? '有未发布的更改' : '已生效' : '仅查看'}}</span>
      </div>
      <p class="notice" v-if="!stale">公告与准入设置发布后生效。地图、房规和 AI 上限只作用于新建房间，已开局规则保持不变。</p>
      <div v-else class="notice caution policy-stale" role="status">
        <span>线上配置已更新。已保留基于 v{{original?.revision}} 的草稿，核对差异后可继续编辑。</span>
        <button type="button" class="btn small" @click="resolving=true">核对草稿</button>
      </div>
      <fieldset :disabled="!canEdit || !!pendingRevision">
        <h3><Megaphone/>大厅公告</h3>
        <label>公告内容
          <textarea v-model="current.announcement" maxlength="500" rows="3" placeholder="留空表示不展示公告"/>
          <small>{{current.announcement.length}} / 500</small>
        </label>
        <h3><Wrench/>维护与准入</h3>
        <div class="fields">
          <label>维护开始<input type="datetime-local" :value="local(current.maintenanceFrom)" @change="when('maintenanceFrom',$event)"/></label>
          <label>维护结束<input type="datetime-local" :value="local(current.maintenanceUntil)" @change="when('maintenanceUntil',$event)"/></label>
        </div>
        <div class="line"><span class="note">按浏览器所在时区设置，维护期内暂停开新局。</span>
          <button type="button" class="link" v-if="canEdit&&(current.maintenanceFrom||current.maintenanceUntil)" @click="clear">移除维护</button></div>
        <label>最低客户端版本<input v-model="current.minimumVersion" maxlength="14" required placeholder="1.0.0"/></label>
        <h3><MapPinned/>开放地图</h3>
        <div class="map-options">
          <label v-for="(name,i) in maps" :key="i" :class="{selected:current.maps.includes(i)}">
            <input type="checkbox" :value="i" v-model="current.maps"/>
            <span>{{name}}<small>最多 {{sizes[i]}} 席 · {{i===6 ? '雪地' : [1,3,5].includes(i) ? '潮汐' : '固定'}}</small>
              <small v-if="session?.roomModes">{{tideMaps.includes(i)?'经典 / 潮线争夺':'经典'}}</small></span>
          </label>
        </div>
        <p class="note" v-if="session?.roomModes">勾选并发布后，新建房间即可使用对应地图。已有房间沿用创建时的地图池。</p>
        <p v-if="session?.roomModes && !current.maps.some(id=>tideMaps.includes(id))" class="notice caution">当前地图池没有可用于潮线争夺的地图。发布后将无法新建该模式的房间。</p>
        <h3><SlidersHorizontal/>新房间规则</h3>
        <div class="fields triple">
          <label>默认初始资源<input v-model.number="current.startingCredits" type="number" min="300" max="10000" required/></label>
          <label>最大席位<input v-model.number="current.maxSeats" type="number" min="2" max="8" required/></label>
          <label>AI 难度上限<select v-model="current.maxAiDifficulty">
            <option v-for="(level,i) in levels" :key="i" :value="i">{{level}}</option>
          </select></label>
        </div>
      </fieldset>
      <p class="note" v-if="canEdit && changed && !pendingRevision">草稿仅在当前页面内保留。重载网页或退出登录后将清除。</p>
      <div v-if="canEdit" class="ops-actions">
        <button class="btn" type="button" @click="reset" :disabled="(!changed && !stale) || !!pendingRevision"><RotateCcw/>重置草稿</button>
        <button class="btn primary" :disabled="!changed || stale || loading || !!pendingRevision"><Save/>发布配置</button>
      </div>
    </form>
    <aside class="card versions">
      <div class="section-heading"><h2><History/>配置历史</h2></div>
      <Feedback :failure="historyFailure" :loading="historyLoading&&!history" :empty="!history?.items.length" @retry="historyRetry"/>
      <button class="version" v-for="item in history?.items" :key="item.policy.revision" @click="past=item">
        <span><b>v{{item.policy.revision}}</b><span v-if="item.policy.revision===data.revision" class="badge green">当前版本</span>
          <span class="push">{{item.actor==='system' ? '系统' : item.actor}}</span><ChevronRight/></span>
        <p>{{item.reason}}</p><small>{{full(item.at)}}</small>
      </button>
      <Pager v-if="history" v-model="offset" :limit="limit" :total="history.total"/>
    </aside>
    <PolicyMerge v-if="resolving && stale && original" :original="original" :draft="current" :live="data" @close="resolving=false" @merge="merge"/>
    <Panel v-if="past" :title="'配置 v'+past.policy.revision" :sub="past.actor+' · '+full(past.at)" @close="past=undefined">
      <p>{{past.reason}}</p><p class="note">对比当前已生效的配置和所选版本。</p>
      <Diff :before="data" :after="past.policy" all/>
      <template #actions v-if="canEdit && past.policy.revision!==data.revision">
        <button class="btn" @click="past=undefined">关闭</button>
        <button class="btn primary" @click="rollback"><RotateCcw/>回滚至此版本</button>
      </template>
    </Panel>
  </div>
</template>
