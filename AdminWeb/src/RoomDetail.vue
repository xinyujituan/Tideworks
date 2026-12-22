<script setup lang="ts">
import { computed } from 'vue'
import { Download, TriangleAlert } from '@lucide/vue'
import { download, duration, elapsed, full, go, maps, now, pct, permit, phases, start } from './data'
import { goal, roomResult, scores, seatResult } from './competition'
import { nationName, nationRules, sideName } from './nations'
import type { Room } from './data'
import Panel from './Panel.vue'
const props = defineProps<{ room: Room }>()
const emit = defineEmits<{ close: [] }>()
function navigate(page: 'players' | 'nodes', key: string) {
  emit('close')
  go(page,key)
}
const length = computed(() => props.room.startedAt ? duration(((props.room.endedAt ? Date.parse(props.room.endedAt) : now.value) - Date.parse(props.room.startedAt)) / 1000) : '—')
const canReplay = computed(() => props.room.replayAvailable && permit('engineer','support'))
const canDissolve = computed(() => ['waiting','queued'].includes(props.room.state) && permit('engineer','support'))
const canAbort = computed(() => props.room.canAbort && permit('engineer'))
const board = computed(() => scores(props.room))
function remove() {
  const r = props.room
  start({ action: r.canAbort ? 'room.abort' : 'room.dissolve', target: r.id, reference: r.matchId,
    title: r.name + ' · ' + r.id, context: r.canAbort ? '仅当服务器仍判定该局停滞时才能终止。将通知玩家并作废该局。' : '房间内的所有玩家都会收到系统通知。' })
}
</script>
<template>
  <Panel :title="room.name || '房间详情'" :sub="'房间 '+room.id" wide side @close="$emit('close')">
    <div class="stack">
      <div v-if="room.warning && room.warning!==room.queueReason" class="notice caution"><TriangleAlert/>{{room.warning}}</div>
      <dl class="pairs">
        <dt>当前状态</dt><dd>{{phases[room.state]}}　{{roomResult(room)}}</dd>
        <dt>对局编号</dt><dd class="mono">{{room.matchId || '—'}}</dd>
        <dt>分配节点</dt><dd><button v-if="room.nodeId" class="link" @click="navigate('nodes',room.nodeId)">节点 {{room.nodeId}}</button><span v-else>未分配</span></dd>
        <dt>地图</dt><dd>{{maps[room.map]}}</dd>
        <template v-if="nationRules(room.rules)">
          <dt>分队方式</dt><dd>{{room.freeAlliance ? '战前自由结盟' : '预设队伍'}}</dd>
        </template>
        <template v-if="room.victory != null"><dt>胜利规则</dt><dd>{{goal(room.victory)}}</dd></template>
        <template v-if="room.rules"><dt>模拟版本</dt><dd class="mono">{{room.rules}}</dd></template>
        <dt v-if="!room.endedAt">创建时间</dt><dd v-if="!room.endedAt">{{full(room.createdAt)}}</dd>
        <dt v-if="room.queuedAt">进入队列</dt><dd v-if="room.queuedAt">{{full(room.queuedAt)}}</dd>
        <template v-if="room.state==='queued'">
          <dt>排队时长</dt><dd>{{elapsed(room.queuedAt)}}<template v-if="room.queuePosition">　全局第 {{room.queuePosition}} 位</template></dd>
          <dt v-if="room.queueReason">排队原因</dt><dd v-if="room.queueReason">{{room.queueReason}}</dd>
        </template>
        <dt v-if="room.unitCost">所需预算</dt><dd v-if="room.unitCost">{{room.unitCost}} 点</dd>
        <dt>开局时间</dt><dd>{{full(room.startedAt)}}</dd>
        <dt>结束时间</dt><dd>{{full(room.endedAt)}}</dd>
        <dt>对局时长</dt><dd>{{length}}</dd>
      </dl>
      <section v-if="room.victory===2 && room.state!=='void'" class="entry tides" aria-label="潮线比分">
        <div><h3>{{room.state==='finished'?'终局比分':'潮线争夺'}}</h3><small v-if="room.scoreTarget">目标 {{room.scoreTarget}} 分</small></div>
        <div v-for="s in board" :key="s.team" class="line-score">
          <strong>{{sideName(s.team, room.freeAlliance)}}</strong>
          <span aria-hidden="true"><i v-if="room.scoreTarget" :style="{width:pct(100*s.value/room.scoreTarget)}"/></span>
          <b>{{s.value}} 分</b>
        </div>
        <p v-if="board.length && room.state==='finished'" class="note">以服务器结算为准。投降或指挥核心被摧毁也会影响胜负。</p>
        <p v-else-if="!board.length" class="note">{{room.state==='finished'?'本局未记录比分。':
          ['running','settling'].includes(room.state)?'等待节点同步比分。':'开局后显示两队的实际得分。'}}</p>
      </section>
      <h3>参战阵容（{{room.seats.length}}）</h3>
      <div class="table-wrap bordered room-seats"><table aria-label="参战阵容">
        <thead><tr><th scope="col">玩家</th><th scope="col">{{room.freeAlliance?'同盟':'队伍'}}</th><th scope="col">{{nationRules(room.rules)?'国家':'阵营'}}</th><th scope="col">{{room.endedAt ? '战绩' : '准备状态'}}</th></tr></thead>
        <tbody><tr v-for="(seat,i) in room.seats" :key="i">
          <td><button class="link" v-if="!seat.ai && permit('reader','support')" @click="navigate('players',seat.playerId)">{{seat.name}}</button>
            <span v-else>{{seat.name || '电脑'}}</span><span class="badge blue" v-if="seat.ai">AI</span></td>
          <td>{{sideName(seat.team,room.freeAlliance)}}</td>
          <td>{{nationName(seat.faction,room.rules)}}</td>
          <td>{{room.endedAt ? seatResult(seat.result,room.state) : seat.ready ? '已准备' : '未准备'}}</td>
        </tr></tbody>
      </table></div>
      <p v-if="room.replayAvailable" class="note">仅提供正常结算对局的权威回放，管理后台不能修改比赛结果。</p>
      <p v-else-if="!room.endedAt" class="note">正常对局由服务器自动推进。只有处于异常状态的对局可以申请终止。</p>
    </div>
    <template #actions v-if="canDissolve || canAbort || canReplay">
      <button class="btn primary" v-if="canReplay" @click="download(room.matchId)"><Download/>下载回放</button>
      <button class="btn danger" v-if="canAbort || canDissolve" @click="remove">{{canAbort ? '终止异常局' : '解散房间'}}</button>
    </template>
  </Panel>
</template>
<style scoped>
.tides { background:#f8fbfc }
.line-score { font-size:13px; font-variant-numeric:tabular-nums }
.line-score span { flex:1; background:#e0eaed; height:7px; border-radius:8px; overflow:hidden }
.line-score i { display:block; height:100%; background:var(--sea) }
.line-score:nth-child(3) i { background:#5379a1 }
.line-score b { min-width:46px; text-align:right }
</style>
