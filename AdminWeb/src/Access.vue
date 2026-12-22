<script setup lang="ts">
import { UserPlus, ShieldCheck } from '@lucide/vue'
import { api, full, roleLimits, roles, short, start, user, useLoad } from './data'
import type { Access } from './data'
import Feedback from './Feedback.vue'
const { data, loading, failure, reload } = useLoad(() => api<Access>('access'), () => '', false)
function act(name: string, action: string, text?: string) {
  start({ action: 'access.'+action, target: name, text })
}
</script>

<template>
  <div class="stack">
    <section class="card listing">
      <div class="toolbar"><h2><ShieldCheck/>管理员账号</h2>
        <button class="btn primary push" @click="act('','invite','reader')"><UserPlus/>邀请管理员</button>
      </div>
      <Feedback :failure="failure" :loading="loading&&!data" @retry="reload"/>
      <div v-if="data" class="table-wrap">
        <table>
          <thead><tr><th>账号</th><th>角色</th><th>状态</th><th>最近登录</th><th>操作</th></tr></thead>
          <tbody><tr v-for="a in data.accounts" :key="a.name">
            <td><strong>{{a.name}}</strong><span v-if="a.name===user?.name" class="badge blue">本人</span></td>
            <td>{{roles[a.role]}}</td>
            <td><span class="badge" :class="!a.active?'red':a.online?'green':''">{{!a.active?'停用':a.online?'已登录':'未登录'}}</span></td>
            <td :title="full(a.lastLogin)">{{short(a.lastLogin)}}</td>
            <td><div v-if="a.name!==user?.name" class="chips">
              <button class="link" @click="act(a.name,'role',a.role)">调整角色</button>
              <button class="link" v-if="a.online" @click="act(a.name,'revoke')">撤销会话</button>
              <button class="link" :class="{ 'danger-text':a.active }" @click="act(a.name,a.active?'disable':'enable')">{{a.active?'停用':'启用'}}</button>
            </div><span class="note" v-else>当前会话</span></td>
          </tr></tbody>
        </table>
      </div>
    </section>
    <section v-if="data?.invites.length" class="card listing">
      <div class="toolbar"><h2>待激活邀请</h2></div>
      <div class="table-wrap">
        <table>
          <thead><tr><th>账号</th><th>角色</th><th>邀请人</th><th>有效期至</th><th>操作</th></tr></thead>
          <tbody><tr v-for="a in data.invites" :key="a.name"><td>{{a.name}}</td><td>{{roles[a.role]}}</td><td>{{a.by}}</td>
            <td>{{full(a.until)}}</td><td><button class="link danger-text" @click="act(a.name,'revokeInvite')">撤销邀请</button></td></tr></tbody>
        </table>
      </div>
    </section>
    <section class="card role-grid">
      <h2>权限边界</h2>
      <p class="note">所有角色都可以查看运行总览、节点、房间与运营配置，均不能改写正常比赛结果。每次登录将替换本账号的其他会话。</p>
      <dl class="pairs wide-labels">
        <template v-for="(label,key) in roles" :key="key"><dt>{{label}}</dt><dd>{{roleLimits[key]}}</dd></template>
      </dl>
    </section>
  </div>
</template>
