<script setup lang="ts">
import { computed, ref } from 'vue'
import { Bell, ChevronRight, LogOut, ShieldBan, ShieldCheck } from '@lucide/vue'
import { actions, api, full, go, isBanned, maps, short, start, useLoad } from './data'
import type { Detail, Room } from './data'
import { goal, scoreText, seatResult } from './competition'
import { playerNation } from './nations'
import Panel from './Panel.vue'
import Feedback from './Feedback.vue'
import RoomDetail from './RoomDetail.vue'
const props = defineProps<{ id: string }>()
defineEmits<{ close: [] }>()
const { data, failure, loading, reload } = useLoad(() => api<Detail>('player', { target: props.id }), () => props.id, false, false)
const profile = computed(() => data.value?.player)
const tab = ref('logins')
const room = ref<Room>()
const tabs = computed(() => [
  { id: 'logins', text: '登录记录', n: data.value?.logins.length },
  ...(data.value?.games ? [{ id: 'platform', text: '启动记录', n: data.value.games.reduce((n, g) => n + g.launches, 0) }] : []),
  { id: 'recent', text: '近期战绩', n: data.value?.recent.length },
  { id: 'discipline', text: '处罚历史', n: data.value?.discipline.length },
  { id: 'appeals', text: '申诉', n: data.value?.appeals.filter(a => !a.reply).length }
])
function act(action: string, reference?: string, context?: string) {
  if (!profile.value) return
  start({ action: 'player.'+action, target: props.id, title: profile.value.name+' · '+props.id,
    value: action === 'ban' ? 60 : undefined, reference, context })
}
</script>
<template>
  <Panel :title="profile?.name||'玩家档案'" :sub="'玩家 '+id" wide side @close="$emit('close')">
    <Feedback :failure="failure" :loading="loading&&!data" @retry="reload"/>
    <div class="stack" v-if="profile && data">
      <div v-if="isBanned(profile)" class="notice caution">当前封禁至 {{full(profile.bannedUntil)}}</div>
      <dl class="pairs">
        <dt>账号</dt><dd>{{profile.account}}　{{profile.isTest ? '测试数据' : ''}}</dd>
        <dt>注册时间</dt><dd>{{full(profile.createdAt)}}</dd>
        <dt>在线状态</dt><dd>{{profile.online?'在线':'离线'}}　<button v-if="profile.roomId" class="link" @click="go('rooms',profile.roomId)">房间 {{profile.roomId}}</button></dd>
        <dt>线上战绩</dt><dd>{{profile.wins}} 胜 / {{profile.matches}} 局</dd>
      </dl>
      <div class="chips">
        <button class="btn small" @click="act('notify')"><Bell/>系统通知</button>
        <button class="btn small" v-if="profile.online" @click="act('kick')"><LogOut/>踢下线</button>
        <button class="btn small" v-if="isBanned(profile)" @click="act('unban')"><ShieldCheck/>解除封禁</button>
        <button v-else class="btn small danger-text" @click="act('ban')"><ShieldBan/>限时封禁</button>
      </div>
      <div class="tabs">
        <button v-for="t in tabs" :key="t.id" :class="{ active: tab===t.id }" @click="tab=t.id">{{t.text}} {{t.n}}</button>
      </div>
      <template v-if="tab==='logins'">
        <p class="note">最多显示最近 50 条，设备名称由登录端提供。</p>
        <div class="table-wrap bordered" v-if="data.logins.length">
          <table><thead><tr><th>时间</th><th>设备</th><th>结果</th></tr></thead>
            <tbody><tr v-for="(entry,i) in data.logins" :key="i"><td>{{full(entry.at)}}</td><td>{{entry.device||'未提供'}}</td>
              <td><span class="badge" :class="entry.success ? 'green':'red'">{{entry.success?'成功':'未通过'}}</span></td></tr></tbody>
          </table>
        </div>
        <Feedback v-else empty title="暂无登录记录"/>
      </template>
      <template v-if="tab==='platform' && data.games">
        <p class="note">按服务器批准启动的次数统计。仅登录、在局内重连或从账号管理返回均不计入。</p>
        <article class="entry" v-for="g in data.games" :key="g.id">
          <div><b>{{g.title}}</b><span class="badge green">累计启动 {{g.launches}} 次</span></div>
          <dl class="pairs"><dt>首次启动</dt><dd>{{full(g.firstPlayed)}}</dd><dt>最近启动</dt><dd>{{full(g.lastPlayed)}}</dd></dl>
        </article>
        <Feedback :empty="!data.games.length" title="暂无游戏启动记录"/>
      </template>
      <template v-if="tab==='recent'">
        <p class="note">最多显示最近 30 场，点击可查看阵容和已结算回放。</p>
        <button class="room-line" v-for="r in data.recent" :key="r.matchId" @click="room=r">
          <b>{{r.name}} · {{maps[r.map]}}<small>{{playerNation(r,props.id)}}</small><small v-if="r.victory!=null">{{goal(r.victory)}}<template v-if="scoreText(r)">　{{scoreText(r)}}</template></small></b>
          <span>{{short(r.endedAt)}}</span><span>{{seatResult(r.seats.find(s=>!s.ai && s.playerId===id)?.result,r.state)}}</span><ChevronRight/>
        </button>
        <Feedback :empty="!data.recent.length" title="暂无战绩"/>
      </template>
      <template v-if="tab==='discipline'">
        <p class="note">最近 100 次封禁、解封和踢下线记录。</p>
        <article class="entry" v-for="(item,i) in data.discipline" :key="i">
          <div><b>{{actions[item.action]}}</b><small>{{full(item.at)}}</small></div><p>{{item.reason}}</p>
        </article>
        <Feedback :empty="!data.discipline.length" title="暂无处罚记录"/>
      </template>
      <template v-if="tab==='appeals'">
        <p class="note">最近 50 条申诉，页签数字为其中待回复的数量。</p>
        <article class="entry" v-for="item in data.appeals" :key="item.id">
          <div><span class="badge" :class="item.reply?'green':'amber'">{{item.reply?'已回复':'待回复'}}</span><small>{{full(item.at)}}</small></div>
          <p>{{item.text}}</p>
          <p v-if="item.reply" class="notice">回复　{{item.reply}}</p>
          <button v-else class="btn small primary" @click="act('reply',item.id,item.text)">回复申诉</button>
        </article>
        <Feedback :empty="!data.appeals.length" title="暂无申诉"/>
      </template>
    </div>
    <RoomDetail v-if="room" :room="room" @close="room=undefined"/>
  </Panel>
</template>
<style scoped>
.room-line b { min-width:0; overflow-wrap:anywhere; flex:1 1 130px }
.room-line b small { display:block; font-weight:400; margin-top:4px; line-height:1.65 }
</style>
