<script setup lang="ts">
import { computed, onBeforeUnmount, ref } from 'vue'
import { ArrowRight, Check, Copy, ShieldCheck, LoaderCircle } from '@lucide/vue'
import { actions, api, ApiError, changed, describe, draft, full, notify, now, recordReceipt, refresh, request, roleLimits, roles, serverNow, user } from './data'
import type { Preview, Role } from './data'
import Panel from './Panel.vue'
import Diff from './Diff.vue'
const d = draft.value!
const owner = user.value
const action = d.action
const title = actions[action] || action
const target = ref(d.target)
const text = ref(d.text || '')
const value = ref(d.value)
const catalog = ref(d.catalog ? { ...d.catalog } : undefined)
const catalogPublish = action === 'platform.publish'
const reason = ref('')
const review = ref<Preview>()
const issued = ref<{ invite: string; until: string }>()
const busy = ref(false)
const error = ref('')
const uncertain = ref(false)
const scope = computed(() => ['access.invite','access.role'].includes(action) ? roleLimits[text.value as Role] : '')
const privileged = computed(() => !!scope.value && text.value==='root')
const risky = computed(() => privileged.value || (catalogPublish && catalog.value?.available === false) ||
  ['platform.rollback', 'node.drain', 'player.ban', 'player.kick', 'room.abort', 'room.dissolve',
  'access.disable', 'access.revoke', 'access.revokeInvite', 'policy.rollback'].includes(action))
const expires = ref(0)
const ready = ref(false)
let guard: ReturnType<typeof setTimeout>
onBeforeUnmount(() => clearTimeout(guard))
const seconds = computed(() => Math.max(0,Math.ceil((expires.value - Math.max(serverNow(),now.value)) / 1000)))
const invalidReason = computed(() => {
  const input=reason.value.trim()
  if (/\p{Cc}/u.test(input)) return '理由只能占一行，请将换行或制表符改为空格。'
  if (reason.value.length>=3 && input.length<3) return '去掉首尾空格后，操作理由至少需要 3 个字符。'
  return ''
})
const invalidCatalog = computed(() => {
  if (!catalogPublish || !catalog.value) return ''
  const current = catalog.value.description.trim()
  if (/\p{Cc}/u.test(current)) return '简介须为单段文字，请把换行或制表符改为空格。'
  if (!current) return '请填写游戏简介。'
  return ''
})
const payload = computed(() => ({
  action, target: target.value.trim(), text: text.value.trim(), value: value.value, reference: d.reference,
  policy: d.policy, reason: reason.value.trim(),
  catalog: catalog.value ? {
    revision: catalog.value.revision,
    ...(catalogPublish ? { description: catalog.value.description.trim(), displayOrder: catalog.value.displayOrder, available: catalog.value.available } : {})
  } : undefined
}))
function close() {
  if (busy.value) return
  draft.value = undefined
  if (uncertain.value) refresh.value++
}
async function preview() {
  if (busy.value || invalidReason.value || invalidCatalog.value) return
  error.value = ''
  busy.value = true
  // Count from submission rather than receipt. Server validity remains authoritative.
  const started=serverNow()
  try {
    const response=await api<Preview>('preview', payload.value)
    if (owner!==user.value) return
    expires.value=started+response.validSeconds*1000
    // The new action appears under the pointer. A double click on “预览” must not also submit.
    ready.value=false
    clearTimeout(guard)
    guard=setTimeout(()=>{ ready.value=true },500)
    review.value=response
  }
  catch (e) { review.value=undefined; error.value = describe(e) }
  finally { busy.value = false }
}
async function confirm() {
  if (busy.value || !review.value || !ready.value) return
  if (serverNow() >= expires.value) {
    expires.value=0
    return
  }
  busy.value = true
  error.value = ''
  try {
    const response = await request<{ invite: string; until: string } | null>('confirm', { ...payload.value, ticket: review.value.ticket })
    if (owner !== user.value) return
    recordReceipt(action,'success',response.requestId)
    d.applied?.()
    changed.value++
    if (response.data?.invite) issued.value = response.data
    else {
      notify(response.message)
      draft.value = undefined
    }
  } catch (e) {
    if (owner !== user.value) return
    uncertain.value = !(e instanceof ApiError) || !e.id || [0,408,499].includes(e.status) || e.status >= 500
    recordReceipt(action,uncertain.value ? 'unknown' : 'declined',e instanceof ApiError ? e.id : undefined)
    error.value = describe(e)
    review.value = undefined
  } finally { busy.value = false }
}
async function copy() {
  try {
    await navigator.clipboard.writeText(issued.value!.invite)
    error.value = '已复制，请通过安全方式交付并及时清空剪贴板。'
  } catch { error.value = '无法使用剪贴板，请手动复制凭证。' }
}
</script>

<template>
  <Panel :title="uncertain ? '请先核对操作结果' : issued ? '邀请已生成' : review ? '确认' + title : title"
    :sub="uncertain ? title : issued ? '一次性凭证' : busy ? '等待服务器响应' : review ? (seconds ? '第 2 步，共 2 步 · 剩余 '+seconds+' 秒' : '预览已过期') : '第 1 步，共 2 步'" :locked="busy" @close="close">
    <template v-if="uncertain">
      <div class="notice caution" role="alert">未能确认执行结果，操作可能已经生效。请先刷新并核对对象当前状态，避免重复执行。</div>
      <dl class="pairs"><dt>操作对象</dt><dd>{{d.title || target}}</dd></dl>
      <p v-if="action==='access.invite'" class="note">如果待激活邀请已经生成但没有收到凭证，请先撤销这条邀请。</p>
      <p class="note">侧栏「最近操作」保留本次确认时间和可用的请求编号。必要时请超级管理员核对审计日志。</p>
    </template>
    <template v-else-if="issued">
      <div class="notice">凭证只展示一次，有效期至 {{full(issued.until)}}。请将账号和凭证安全交给对应管理员，在登录页选择「使用邀请激活账号」。</div>
      <div class="stack">
        <label>管理员账号<input readonly :value="target"/></label>
        <label>一次性邀请凭证<textarea readonly :value="issued.invite" rows="2"/></label>
      </div>
    </template>
    <template v-else-if="review">
      <div class="notice" :class="{ caution: risky }"><ShieldCheck/>{{review.summary}}</div>
      <dl class="pairs">
        <dt>对象</dt><dd>{{d.title || target}}</dd>
        <template v-if="scope"><dt>授权范围</dt><dd>{{scope}}</dd></template>
        <dt>操作理由</dt><dd>{{reason}}</dd>
      </dl>
      <Diff :before="review.before" :after="review.after"/>
      <p v-if="busy" role="status" class="note">正在处理，请稍候。</p>
      <p v-else-if="!seconds" class="notice caution review-expired" role="status">预览已过期，尚未执行。请重新预览并核对最新内容。</p>
      <p v-else class="note">确认后将写入审计记录。若对象已变更，需重新预览。</p>
    </template>
    <form v-else class="stack" id="change-form" :inert="busy" @submit.prevent="preview">
      <div v-if="d.context" class="notice">{{d.context}}</div>
      <label v-if="action==='access.invite'">管理员账号
        <input v-model="target" placeholder="3–32 个字符，以小写字母开头" minlength="3" maxlength="32" required autocomplete="off"/>
      </label>
      <dl v-else class="pairs"><dt>操作对象</dt><dd>{{d.title || target}}</dd></dl>
      <template v-if="catalog && catalogPublish">
        <label>游戏简介
          <textarea v-model="catalog.description" maxlength="240" required aria-label="游戏简介" rows="3" :aria-invalid="!!invalidCatalog" :aria-describedby="invalidCatalog?'catalog-error':'catalog-length'"/>
          <small id="catalog-length">简介供旧版客户端使用，请勿换行 · {{catalog.description.length}} / 240</small>
        </label>
        <p v-if="invalidCatalog" class="error" role="alert" id="catalog-error">{{invalidCatalog}}</p>
        <div class="fields">
          <label>展示顺序
            <input type="number" min="0" max="9999" step="1" v-model.number="catalog.displayOrder" required aria-label="展示顺序"/>
            <small>仅供旧版客户端排序，数值越小越靠前</small>
          </label>
          <label>入口状态
            <select v-model="catalog.available" aria-label="入口状态">
              <option :value="true">开放</option><option :value="false">暂停启动</option>
            </select>
          </label>
        </div>
        <div class="notice caution" v-if="!catalog.available" role="status">暂停后，电脑和手机均无法新启动游戏。已有房间、对局和断线重连不受影响。</div>
      </template>
      <label v-if="action==='node.capacity'">接局上限
        <input v-model.number="value" type="number" min="1" :max="d.max || 4096" step="1" required/>
      </label>
      <label v-if="action==='player.ban'">封禁时长（分钟）
        <input v-model.number="value" type="number" min="1" max="525600" step="1" required/>
        <div class="chips">
          <button type="button" v-for="(label, n) in {60:'1 小时',1440:'1 天',10080:'7 天',43200:'30 天'}"
            :key="n" class="chip" @click="value=Number(n)" :class="{ active: value===Number(n) }">{{label}}</button>
        </div>
      </label>
      <label v-if="['player.notify','player.reply'].includes(action)">发送内容
        <textarea v-model="text" placeholder="玩家将收到这条消息" maxlength="400" rows="4" required/>
      </label>
      <label v-if="['access.invite','access.role'].includes(action)">授予角色
        <select v-model="text" required aria-describedby="role-limit">
          <option v-for="(role, key) in roles" :key="key" :value="key">{{role}}</option>
        </select>
      </label>
      <p v-if="scope" id="role-limit" class="notice" :class="{caution:privileged}" role="status">{{scope}}</p>
      <label>操作理由
        <textarea v-model="reason" placeholder="请用一行说明原因，至少 3 个字符。勿填密码、密钥或个人信息。" minlength="3" maxlength="240" rows="3" :aria-invalid="!!invalidReason" :aria-describedby="invalidReason?'reason-error':undefined" required/>
      </label>
      <p v-if="invalidReason" id="reason-error" role="alert" class="error">{{invalidReason}}</p>
      <p class="note">需要再次确认才会执行。操作人、时间、原因与执行结果将写入审计记录。</p>
    </form>
    <div v-if="error && !uncertain" :class="issued ? 'note' : 'error'" role="alert">{{error}}</div>
    <template #actions>
      <button v-if="uncertain" class="btn primary" @click="close">刷新并核对</button>
      <template v-else-if="issued">
        <button class="btn" @click="copy"><Copy/>复制凭证</button>
        <button class="btn primary" @click="close"><Check/>完成</button>
      </template>
      <template v-else-if="review">
        <button class="btn" :disabled="busy" @click="review=undefined">返回修改</button>
        <button v-if="!seconds" class="btn primary" :disabled="busy" @click="preview">
          <LoaderCircle v-if="busy" class="spin"/>重新预览
        </button>
        <button v-else class="btn" :class="risky ? 'danger' : 'primary'" :disabled="busy||!ready" @click="confirm">
          <LoaderCircle v-if="busy" class="spin"/>确认{{title}}
        </button>
      </template>
      <template v-else>
        <button class="btn" @click="close" :disabled="busy">取消</button>
        <button class="btn primary" form="change-form" type="submit" :disabled="busy||!!invalidReason||!!invalidCatalog">
          <LoaderCircle v-if="busy" class="spin"/>预览变更<ArrowRight/>
        </button>
      </template>
    </template>
  </Panel>
</template>
