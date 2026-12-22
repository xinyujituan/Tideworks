<script setup lang="ts">
import { computed, ref } from 'vue'
import { ArrowRight, ChevronLeft, Eye, EyeOff, KeyRound, LoaderCircle, ShieldCheck } from '@lucide/vue'
import Harbor from './Harbor.vue'
import { api, describe, environment, loginMessage, roles, serverNow, session, sessionChanges, setSession } from './data'
import type { Role, User } from './data'

const initial = computed(() => !!session.value?.first)
const firstRunHint = computed(() => session.value?.local
  ? '输入本机私有目录中的一次性初始化凭证，创建超级管理员。'
  : '为首位管理员设置独立账号。请从安全入口取得一次性初始化凭证，下一步绑定验证器。')
const registering = ref(initial.value)
const name = ref('')
const invite = ref('')
const password = ref('')
const repeat = ref('')
const code = ref('')
const show = ref(false)
const busy = ref(false)
const error = ref(loginMessage.value)
const enrollment = ref('')
const qr = ref('')
const secret = ref('')
const granted = ref<Role>('reader')
const title = computed(() => enrollment.value ? '绑定动态验证器' :
  registering.value ? initial.value ? '创建首个管理员' : '激活邀请' : '管理员登录')
function switchTab(mode: boolean) {
  registering.value = mode
  invite.value = password.value = repeat.value = code.value = enrollment.value = secret.value = qr.value = error.value = ''
  show.value = false
}
async function submit() {
  if (busy.value) return
  busy.value = true
  error.value = ''
  try {
    name.value = name.value.trim().toLowerCase()
    if (registering.value && !enrollment.value) {
      const binding = await api<{ enrollment: string; secret: string; role: Role }>('enroll', {
        name: name.value, invite: invite.value.trim()
      })
      const qrcode = await import('qrcode')
      const uri = 'otpauth://totp/TideWorks:' + encodeURIComponent(name.value) + '?issuer=TideWorks&secret=' + binding.secret
      qr.value = await qrcode.toDataURL(uri, { margin: 2, width: 168 })
      secret.value = binding.secret
      granted.value = binding.role
      enrollment.value = binding.enrollment
      invite.value = ''
      return
    }
    if (registering.value && repeat.value !== password.value) {
      error.value = '两次输入的密码不同。'
      return
    }
    const user = await api<User>(registering.value ? 'activate' : 'login', {
      name: name.value, password: password.value, code: code.value.trim(), enrollment: enrollment.value
    })
    setSession({ ...session.value!, user, first: false, now: new Date(serverNow()).toISOString() })
    sessionChanges?.postMessage('verify')
    loginMessage.value = ''
    switchTab(false)
  } catch (e) {
    error.value = describe(e)
    code.value = ''
  } finally { busy.value = false }
}
</script>

<template>
  <main class="login-layout">
    <section class="login-art">
      <Harbor/>
      <div class="art-brand"><img src="/tide.svg" alt=""/><b>潮界工事</b><span>运营管理</span></div>
      <div class="art-caption"><span>01　盐港浅滩</span><span>群岛通信站　/　海面高度 + 12 m</span></div>
    </section>
    <section class="login-side">
      <form class="login-form" @submit.prevent="submit">
        <div class="login-mini"><img src="/tide.svg" alt=""/>《潮界工事》运营管理</div>
        <div class="login-env"><span class="dot"></span>{{environment}}</div>
        <h1>{{ title }}</h1>
        <p v-if="enrollment">使用验证器应用扫描二维码，完成后请在 5 分钟内提交。</p>
        <p v-else-if="registering">{{ initial ? firstRunHint : '使用超级管理员提供的账号和一次性邀请凭证。' }}</p>
        <p v-else>请使用管理员账号和验证器中的 6 位动态码。玩家请在游戏内登录。</p>
        <div v-if="enrollment" class="binding">
          <img :src="qr" alt="双因素绑定二维码"/>
          <div><strong>{{ name }}</strong><p>{{ roles[granted] }}</p>
            <details><summary>手动输入密钥</summary><code>{{ secret }}</code></details>
          </div>
        </div>
        <label v-if="!enrollment">管理员账号
          <input v-model="name" autocomplete="username" placeholder="输入账号" required minlength="3" maxlength="32" autocapitalize="off" :spellcheck="false"/>
        </label>
        <label v-if="registering && !enrollment">{{ initial ? '初始化凭证' : '邀请凭证' }}
          <input type="password" v-model="invite" :placeholder="initial ? (session?.local ? 'admin.secret.bootstrap 文件内容' : '粘贴一次性初始化凭证') : '输入一次性邀请'" autocomplete="off" required maxlength="128" />
        </label>
        <template v-else>
          <label class="password">{{ registering ? '设置密码' : '登录密码' }}
            <input v-model="password" :type="show ? 'text' : 'password'" :autocomplete="registering ? 'new-password' : 'current-password'"
              :placeholder="registering ? '12–128 个字符' : '输入密码'" required :minlength="registering ? 12 : 1" maxlength="128" />
            <button class="icon" type="button" @click="show=!show" :aria-label="show ? '隐藏密码' : '显示密码'"><EyeOff v-if="show"/><Eye v-else/></button>
          </label>
          <label v-if="registering">确认密码
            <input v-model="repeat" type="password" autocomplete="new-password" placeholder="再次输入密码" required maxlength="128"/>
          </label>
          <label>动态验证码
            <input v-model="code" placeholder="6 位数字" inputmode="numeric" autocomplete="one-time-code" required maxlength="6" pattern="[0-9]{6}"/>
          </label>
        </template>
        <div v-if="error" role="alert" class="error">{{ error }}</div>
        <button class="btn primary login-submit" :disabled="busy">
          <LoaderCircle v-if="busy" class="spin"/>
          {{ registering ? enrollment ? '完成绑定并登录' : '下一步' : '登录后台' }}<ArrowRight/>
        </button>
        <button type="button" v-if="enrollment || !initial" class="link login-back" :disabled="busy" @click="switchTab(!!enrollment || !registering)">
          <ChevronLeft v-if="enrollment || registering"/><KeyRound v-else/>
          {{ enrollment ? '返回上一步' : registering ? '返回登录' : '使用邀请激活账号' }}
        </button>
        <small class="login-meta"><ShieldCheck/>双因素认证　·　30 分钟无操作自动退出</small>
      </form>
    </section>
  </main>
</template>
