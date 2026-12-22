using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        public string Submit(int seat, Cmd cmd) => SubmitCore(seat, cmd, false);

        private string SubmitCore(int seat, Cmd cmd, bool internalControl)
        {
            if (Ended) return "对局已经结束";
            if ((uint)seat >= (uint)players.Length || players[seat].eliminated) return "席位不可操作";
            if (cmd == null || cmd.op <= Op.None || cmd.op > (UsesOperations ? Op.Infiltrate : UsesManeuvers ? Op.ForceFire : UsesCombinedArms ? Op.Disembark : Op.Surrender)) return "指令无效";
            if (config.mission!=0)
            {
                string restriction=MissionOrder(seat,cmd);
                if (restriction.Length>0) return restriction;
            }
            if (!UsesOperations && Operations.Special(cmd.kind) || !Catalog.Known(cmd.kind) || !UsesAirOps && AirOps.NewKind(cmd.kind) || !UsesCombinedArms && cmd.kind > Kind.Barracks ||
                !UsesBarracks && cmd.kind == Kind.Barracks || !UsesFieldDamage && cmd.kind == Kind.Medic) return "单位或建筑类型无效";
            if (!internalControl && players[seat].ai > 0 && cmd.op != Op.Surrender) return "当前由领航员控制";
            if (cmd.seq < 0 || (cmd.seq > 0 && cmd.seq <= players[seat].lastSeq)) return "指令已处理";
            if (cmd.ids != null && cmd.ids.Length > 2048) return "一次选择的单位过多";
            if (cmd.op==Op.ForceFire && cmd.target!=0) return "强制开火只接受地面坐标";
            if (!Rules.Inside(Map, cmd.x, cmd.z)) return "目标超出地图边界";
            string result;
            switch (cmd.op)
            {
                case Op.Surrender:
                    Eliminate(seat);
                    CheckEnd();
                    result = "";
                    break;
                case Op.Disembark:
                    result = Disembark(seat,cmd);
                    break;
                case Op.Ping:
                    AddEvent(new SimEvent { owner = seat, x = cmd.x, z = cmd.z, kind = EventKind.Ping }, 1 << players[seat].team);
                    result = "";
                    break;
                case Op.Build:
                    result = Rules.CanBuild(Map, Current(seat), cmd.kind, cmd.x, cmd.z);
                    if (result.Length == 0)
                    {
                        int cx = Rules.Snap(cmd.x), cz = Rules.Snap(cmd.z);
                        int radius = Catalog.Get(cmd.kind).size / 2;
                        // The public legality check above must match the board.
                        // Recheck authoritative occupancy before stamping so no
                        // stale view can overwrite an existing ground footprint.
                        if (!legacyPlacement && (!FreeArea(cx,cz,radius) || !Unoccupied(cx,cz,radius)))
                            return Rules.BlockedSite;
                        var a = Spawn(seat, cmd.kind, cx, cz, false);
                        Spend(seat, a.d.cost);
                    }
                    break;
                case Op.Train:
                case Op.Cancel:
                case Op.Sell:
                case Op.Promote:
                case Op.Repair:
                case Op.Research:
                case Op.Rally:
                    if (cmd.ids == null || cmd.ids.Length != 1) return "请选择一座建筑";
                    Actor b = Get(cmd.ids[0]);
                    if (b == null || b.owner != seat || b.kind == Kind.House || !b.d.building) return "请选择己方建筑";
                    result = Manage(b, cmd);
                    break;
                default: result = Issue(seat, cmd); break;
            }
            if (result.Length != 0) return result;
            if (cmd.seq > 0) players[seat].lastSeq = cmd.seq;
            if (!playingBack && benchmarkScenario < 0)
                recording.Add(new ReplayAction { seat = seat, tick = Tick, level = -1, cmd = cmd.Copy() });
            return "";
        }

        private void Spend(int seat, int value)
        {
            players[seat].credits -= value;
            players[seat].spent += value;
            if (value != 0) lastEconomyChange = Tick;
        }

        private string Manage(Actor b, Cmd c)
        {
            int seat = b.owner;
            ref PlayerState p = ref players[seat];
            if (UsesManeuvers && (c.op==Op.Cancel || c.op==Op.Promote) && c.kind!=Kind.None)
            {
                // A click may cross a production tick or an earlier reorder in
                // transit. Never cancel/promote a different recipe at that index.
                if (!b.ready ? c.kind!=b.kind : (uint)c.index>=(uint)b.queueCount || b.queue[c.index]!=c.kind)
                    return "生产项目已变更";
            }
            if (!b.ready)
            {
                if (c.op != Op.Cancel) return "建筑尚未竣工";
                Spend(seat, -b.d.cost);
                Remove(b, false);
                CheckEnd();
                return "";
            }
            switch (c.op)
            {
                case Op.Train:
                    string refusal = Rules.CanTrain(Current(seat), b.id, c.kind);
                    if (refusal.Length > 0) return refusal;
                    Def d = Recipe(c.kind,p.faction);
                    if (b.queue == null)
                    {
                        b.queue = new Kind[Catalog.QueueLimit];
                        b.work = new int[Catalog.QueueLimit];
                        if (UsesVeterancy) b.unpaid = new bool[Catalog.QueueLimit];
                    }
                    b.queue[b.queueCount] = c.kind;
                    if (UsesVeterancy) b.unpaid[b.queueCount] = true;
                    else Spend(seat, d.cost);
                    b.work[b.queueCount++] = d.ticks;
                    if (b.queueCount == 1) FundHead(b);
                    return "";
                case Op.Cancel:
                    if ((uint)c.index >= (uint)b.queueCount) return "生产项目已变更";
                    RefundJob(b, c.index);
                    DeleteJob(b, c.index);
                    return "";
                case Op.Promote:
                    if (c.index <= 0 || c.index >= b.queueCount) return "请选择后续队列项目";
                    Kind k = b.queue[c.index]; int work = b.work[c.index];
                    Array.Copy(b.queue, 0, b.queue, 1, c.index);
                    Array.Copy(b.work, 0, b.work, 1, c.index);
                    if (b.unpaid != null)
                    {
                        bool pending = b.unpaid[c.index];
                        Array.Copy(b.unpaid, 0, b.unpaid, 1, c.index);
                        b.unpaid[0] = pending;
                    }
                    b.queue[0] = k; b.work[0] = work;
                    b.blocked = false;
                    FundHead(b);
                    return "";
                case Op.Repair:
                    if (!b.repairing && b.hp >= b.d.hp) return "建筑状态完好";
                    if (!b.repairing && p.credits == 0) return "潮晶不足";
                    b.repairing = !b.repairing;
                    return "";
                case Op.Sell:
                    if (b.kind == Kind.Core) return "不能出售指挥中心";
                    Spend(seat, -SaleValue(b));
                    Remove(b, false);
                    CheckEnd();
                    return "";
                case Op.Research:
                    if (b.kind != Kind.Lab || (c.index != 1 && c.index != 2)) return "请选择研究路线";
                    if (p.tech != 0) return "研发路线已锁定";
                    if (p.credits < Catalog.ResearchCost) return "潮晶不足";
                    if (!Powered(seat)) return "供能不足";
                    Spend(seat, Catalog.ResearchCost);
                    p.tech = c.index;
                    Emit(EventKind.Research, b, true);
                    return "";
                case Op.Rally:
                    if (b.kind != Kind.Yard && b.kind != Kind.Core && b.kind != Kind.Hangar &&
                        b.kind != Kind.Workshop && b.kind != Kind.Barracks)
                        return "该建筑无法设置集结点";
                    var point = Get(c.target);
                    if (c.target != 0 && (!Visible(seat, point) || point.kind != Kind.Ore)) return "请选择可见的潮晶矿场";
                    b.rallyX = point?.x ?? Fix(c.x);
                    b.rallyZ = point?.z ?? Fix(c.z);
                    b.rallyTarget = c.target;
                    return "";
                default: return "未知建筑操作";
            }
        }

        // The payment follows the job through promotions. Work remaining is
        // not a payment receipt: a factory changeover can shorten an unpaid job.
        private bool FundHead(Actor a)
        {
            if (a.queueCount == 0 || a.unpaid == null || !a.unpaid[0]) return true;
            ref var p = ref players[a.owner];
            int cost = Recipe(a.queue[0],p.faction).cost;
            if (p.credits < cost) return false;
            Spend(a.owner,cost);
            a.unpaid[0] = false;
            return true;
        }

        private void RefundJob(Actor a, int index)
        {
            if (a.unpaid != null && a.unpaid[index]) return;
            Spend(a.owner,-Recipe(a.queue[index],players[a.owner].faction).cost);
        }

        private void DeleteJob(Actor a, int index)
        {
            a.queueCount--;
            int count = a.queueCount - index;
            if (count > 0)
            {
                Array.Copy(a.queue, index + 1, a.queue, index, count);
                Array.Copy(a.work, index + 1, a.work, index, count);
                if (a.unpaid != null) Array.Copy(a.unpaid, index + 1, a.unpaid, index, count);
            }
            a.queue[a.queueCount] = Kind.None;
            if (a.unpaid != null) a.unpaid[a.queueCount] = false;
            if (index == 0 || !UsesVeterancy) a.blocked = false;
            if (index == 0) FundHead(a);
        }

        private string Issue(int seat, Cmd c)
        {
            if (c.ids == null || c.ids.Length == 0) return "请先选择部队";
            var target = Get(c.target);
            // An explicit "resume automatic mining" button. A missed click
            // (no target and no recipe) remains invalid. Older rules only
            // accept a visible ore target. No request may specify a hidden pit.
            bool resume=UsesManeuvers && c.op==Op.Harvest && c.kind==Kind.Harvester && c.target==0;
            if(resume && c.append)return "自动采矿不能追加到队尾";
            bool explicitTarget = c.op == Op.Infiltrate || c.op == Op.Board || c.op == Op.Attack || c.op == Op.Follow || (c.op == Op.Harvest && !resume);
            if (explicitTarget)
            {
                if (!Visible(seat, target)) return "目标已不在视野内";
                if (c.op==Op.Infiltrate && (target.owner<0 || Friend(seat,target.owner) || !target.ready || !Operations.Entry(target.kind)))
                    return Operations.Effect(Kind.None);
                if (c.op == Op.Board)
                {
                    if (CombinedArms.Capacity(target.kind) == 0 || target.owner != seat &&
                        !(target.kind == Kind.House && target.owner == -1)) return "只能进入空楼或己方载具";
                    if (CombinedArms.Count(target.manifest) >= CombinedArms.Capacity(target.kind)) return "已经满员";
                }
                if (c.op == Op.Harvest && target.kind != Kind.Ore) return "请选择潮晶矿场";
                if(c.op==Op.Harvest && UsesManeuvers && target.remaining==int.MaxValue)return "这座矿已采尽，请选择其他矿场";
                if (c.op == Op.Follow && !Friend(seat, target.owner)) return "只能跟随己方或盟友";
                if (c.op == Op.Attack && (target.owner < 0 || Friend(seat, target.owner))) return "请选择敌方目标";
            }
            if (++token == 0) ++token;
            int active = 0, survivors = 0, maxHull = 0;
            bool avoidInlets=UsesOperations && c.op==Op.Move && !c.append;
            bool rankFoot=UsesLogistics && !c.append && (c.op==Op.Move || c.op==Op.AttackMove);
            Actor agent=null;
            int nearest=int.MaxValue;
            bool append = c.append && c.op != Op.Stop && c.op != Op.Hold && c.op != Op.Retreat && c.op != Op.Scatter;
            long sumX=0, sumZ=0;
            for (int i = 0; i < c.ids.Length; ++i)
            {
                int id = c.ids[i];
                if ((uint)id >= (uint)controller.Length || controller[id] != seat + 1) return "请选择存活的己方部队";
                if (selectionStamp[id] == token) return "指令中出现重复单位";
                selectionStamp[id] = token;
                var a = Get(id);
                if (a == null) continue;
                survivors++;
                if (append && c.op!=Op.Infiltrate && a.orderCount >= Catalog.CommandLimit) return "连续命令队列已满";
                if (CanReceive(a, c.op, target))
                {
                    // One entry consumes one operative, even when the player
                    // box-selects a whole patrol. Tie breaks are independent of selection order.
                    if (c.op==Op.Infiltrate)
                    {
                        int distance=Dist(a,target);
                        if (agent==null || distance<nearest || (distance==nearest && a.id<agent.id))
                        {
                            nearest=distance;
                            agent=a;
                        }
                    }
                    active++;
                    if(c.op==Op.Scatter){sumX+=a.x;sumZ+=a.z;}
                    if (a.kind!=Kind.Harvester && !CollisionRules.IsFoot(a.kind)) avoidInlets=false;
                    if (a.bodyRadius!=Half) rankFoot=false;
                    if (a.bodyRadius>maxHull) maxHull=a.bodyRadius;
                }
            }
            if (agent!=null && append && agent.orderCount>=Catalog.CommandLimit) return "连续命令队列已满";
            if (survivors == 0) return "请选择存活的己方部队";
            if (active == 0) return c.op == Op.Harvest ? "需要采矿车" : c.op==Op.ForceFire ? "编队中没有能对地开火的单位" : "当前编队无法执行该命令";
            int x = explicitTarget ? target.x : Fix(c.x), z = explicitTarget ? target.z : Fix(c.z);
            if (c.op == Op.Retreat) { x = homeX[seat] * U; z = homeZ[seat] * U; }
            int columns = (int)Math.Ceiling(Math.Sqrt(active)), rows = (active + columns - 1) / columns, slot = 0;
            int gap = legacySpacing ? U : active <= 20 ? 222 : active <= 48 ? 196 : active <= 96 ? 160 : U;
            if (UsesTraffic && active>1) gap=Math.Max(gap,maxHull*2+20);
            bool wideInlet=UsesLogistics && avoidInlets && maxHull==U;
            bool redirect=avoidInlets && ReserveInlets(seat,x,z,wideInlet);
            bool ranked=rankFoot && active>1;
            if(ranked)RankInfantry(c.ids,active,columns);
            for (int i = 0; i < (ranked?active:c.ids.Length); ++i)
            {
                var a = ranked?footRanks[i]:Get(c.ids[i]);
                if (a == null || agent!=null && a!=agent || !CanReceive(a, c.op, target)) continue;
                if (resume)
                {
                    a.orderCount=0;
                    // Return even a partial load first. Empty trucks enter the
                    // ordinary staggered search in WaitForOre, one id cohort per tick.
                    SetHarvest(a,null);
                    a.unloading=a.cargo>0;
                    continue;
                }
                if (c.op==Op.Scatter)
                {
                    Scatter(a,(int)(sumX/active),(int)(sumZ/active));
                    continue;
                }
                var order = new Order { op = c.op, fixedMine = c.op == Op.Harvest, x = x, z = z, target = explicitTarget ? c.target : 0, fromX = a.x, fromZ = a.z };
                if (UsesFrontline && c.op == Op.ForceFire) order.demolish = DemolitionOrder(seat, Cell(x), Cell(z));
                if (!legacySpacing && !explicitTarget) order.gap = gap;
                if (!explicitTarget && (active > 1 || redirect) && c.op != Op.ForceFire)
                {
                    order.slotX = (slot % columns - (columns - 1) / 2) * U;
                    order.slotZ = (slot / columns - (rows - 1) / 2) * U;
                    if (gap > U)
                    {
                        int countInRow = Math.Min(columns, active - slot / columns * columns);
                        order.slotX = (2 * (slot % columns) - countInRow + 1) * gap / 2;
                        order.slotZ = (2 * (slot / columns) - rows + 1) * gap / 2;
                    }
                    if (legacyRoutes)
                    {
                        order.slotX = (2 * (slot % columns) - columns + 1) * 61;
                        order.slotZ = (2 * (slot / columns) - rows + 1) * 61;
                    }
                    else if (!a.d.air && c.op != Op.Hold && c.op != Op.Stop)
                    {
                        int col = Clamp(Cell(x + order.slotX), 0, width - 1);
                        int row = Clamp(Cell(z + order.slotZ), 0, Map.height - 1);
                        int legal = Nearby(col, row, 8, false, true,clearance:wideInlet?a.bodyRadius:0);
                        if (legal >= 0)
                        {
                            reserved[legal] = token;
                            if (gap <= U || legal != row * width + col)
                            {
                                order.slotX = legal % width * U - x;
                                order.slotZ = legal / width * U - z;
                            }
                        }
                    }
                }
                slot++;
                // A new explicit order, including one queued during the
                // ferry flight, supersedes the airfield's parking behaviour.
                if (a.airRally) { a.airRally = false; a.settleUntil = 0; }
                if (append && a.order.op != Op.None)
                {
                    if (a.orders == null) a.orders = new Order[Catalog.CommandLimit];
                    a.orders[a.orderCount++] = order;
                    continue;
                }
                a.orderCount = 0;
                if (UsesAirOps && AirOps.FixedWing(a.kind)) AssignMission(a,order);
                else Execute(a, order);
            }
            if(ranked)Array.Clear(footRanks,0,active);
            return "";
        }

        private bool CanReceive(Actor a, Op op, Actor target)
        {
            if (op == Op.Infiltrate) return a.kind==Kind.Spy;
            if (op == Op.ForceFire) return a.kind!=Kind.Drone && !a.disarmed && a.d.damage>0 && CombinedArms.CanHit(a.kind,a.module,Kind.Core);
            if (op == Op.Scatter) return !AirOps.FixedWing(a.kind);
            if (op == Op.Harvest) return a.kind == Kind.Harvester;
            if (op == Op.Board) return CanBoard(a,target);
            if (op == Op.Attack) return CanEngage(a,target);
            if (op == Op.Follow) return a != target;
            return op == Op.Move || op == Op.AttackMove || op == Op.Patrol || op == Op.Hold || op == Op.Stop || op == Op.Retreat;
        }

        private static void Execute(Actor a, Order order)
        {
            a.patrolTail=default;
            a.pathLeft=a.planTick=a.yieldTo=a.intentX=a.intentZ=0;
            a.clearUntil=a.settledGoal=0;
            a.dockId=a.dockRetry=a.steerTick=a.avoidUntil=a.avoidSide=a.progressTick=a.retryTick=0;
            a.tipStart=a.rejectedDepot=a.reconsiderAt=0;
            a.autoGather = order.op == Op.Harvest;
            a.unloading = a.cargo >= Pickup;
            a.stuck = 0;
            a.routeWait = 0;
            a.slotActive = false;
            a.victim = 0;
            if (order.op == Op.Stop || order.op == Op.Hold) a.settleUntil = 0;
            a.order = order.op == Op.Stop ? default : order;
        }

        private static void NextOrder(Actor a)
        {
            if (a.orderCount == 0) Execute(a, default);
            else
            {
                var next = a.orders[0];
                a.orderCount--;
                if (a.orderCount > 0) Array.Copy(a.orders, 1, a.orders, 0, a.orderCount);
                next.fromX = a.x; next.fromZ = a.z;
                Execute(a, next);
            }
        }

        private static void SetHarvest(Actor miner, Actor deposit)
        {
            Execute(miner, new Order { op = Op.Harvest, target = deposit?.id ?? 0,
                x = deposit?.x ?? miner.x, z = deposit?.z ?? miner.z });
        }
    }
}
