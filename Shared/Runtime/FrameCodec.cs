using System;
using System.Buffers;
using System.IO;
using System.Text;

namespace Tide.Sim
{
    // A frame depends on one acknowledged per-seat baseline only. Lost intermediate
    // updates never become implicit dependencies. Both arguments are immutable inputs.
    public static partial class FrameCodec
    {
        // Same payload layout. TID2 identifies the production tree even
        // before the first barracks is visible. TID1 stays byte-identical.
        private const uint EarlierMagic = 0x31444954, Magic = 0x32444954, NationsMagic = 0x33444954,
                           CombinedMagic = 0x34444954, TrafficMagic = 0x35444954, AirMagic = 0x36444954,
                           ManeuverMagic = 0x37444954, RefineryMagic = 0x38444954, TowerMagic = 0x39444954,
                           FrontlineMagic = 0x41444954, FieldMagic = 0x42444954, VeteranMagic = 0x43444954,
                           OperationsMagic = 0x44444954, LogisticsMagic = 0x45444954;
        private const int All = 255, MaxEntities = 4096;
        private const int Identity = 1, Position = 2, Health = 4, Flags = 8, Orders = 16, Production = 32,
                          Timing = 64, Status = 128;
        private const int FrameLimit = 1024 * 1024;
        private const byte EdgeCells = 0xB3;

        // A writer owns its scratch lease for exactly one call. Packets
        // returned to callers never reference the shared pool.
        private sealed class PacketWriter : IDisposable
        {
            private byte[] data;
            private int length;
            internal PacketWriter(Snapshot current, Snapshot basis)
            {
                if (current == null) throw new ArgumentNullException(nameof(current));
                int estimate = 512 + current.EntityCount * (basis == null ? 30 : 8);
                data = ArrayPool<byte>.Shared.Rent(Math.Min(FrameLimit, estimate));
            }

            private void Grow(int additional)
            {
                int need = checked(length + additional);
                if (need > FrameLimit) throw new InvalidDataException("快照长度无效");
                byte[] next = ArrayPool<byte>.Shared.Rent(Math.Max(need, data.Length * 2));
                Buffer.BlockCopy(data, 0, next, 0, length);
                Release();
                data = next;
            }

            internal void Write(byte value)
            {
                if (length == data.Length) Grow(1);
                data[length++] = value;
            }
            internal void Write(bool value) => Write((byte)(value ? 1 : 0));
            internal void Write(int value) => Write(unchecked((uint)value));
            internal void Write(uint value)
            {
                if (length + 4 > data.Length) Grow(4);
                data[length++] = unchecked((byte)value);
                data[length++] = unchecked((byte)(value >> 8));
                data[length++] = unchecked((byte)(value >> 16));
                data[length++] = unchecked((byte)(value >> 24));
            }
            internal void Name(string name)
            {
                int n = Encoding.UTF8.GetByteCount(name);
                Put(this,n);
                if (length + n > data.Length) Grow(n);
                length += Encoding.UTF8.GetBytes(name,0,name.Length,data,length);
            }
            internal byte[] ToArray()
            {
                var bytes = new byte[length];
                Buffer.BlockCopy(data,0,bytes,0,length);
                return bytes;
            }
            internal string Base64() => Convert.ToBase64String(data,0,length);
            private void Release()
            {
                if (data == null) return;
                Array.Clear(data,0,length);
                ArrayPool<byte>.Shared.Return(data);
                data = null;
            }
            public void Dispose() => Release();
        }

        private static void Put(PacketWriter b, int value)
        {
            uint n = (uint)value;
            while (n >= 128) { b.Write((byte)(n | 128)); n >>= 7; }
            b.Write((byte)n);
        }

        private static int Get(BinaryReader b)
        {
            uint n = 0;
            for (int i = 0; i <= 28; i += 7)
            {
                uint c = b.ReadByte();
                if (i == 28 && c > 15) throw new InvalidDataException("帧内数字溢出");
                n |= (c & 127) << i;
                if (c < 128) return (int)n;
            }
            throw new InvalidDataException("帧内数字无效");
        }

        private static int Count(BinaryReader b, int max)
        {
            int n = Get(b);
            if ((uint)n > (uint)max) throw new InvalidDataException("帧内数量超出范围");
            return n;
        }

        private static void Signed(PacketWriter b, int n) => Put(b, unchecked((n << 1) ^ (n >> 31)));
        private static int Signed(BinaryReader b)
        {
            int code = Get(b);
            return (int)((uint)code >> 1) ^ -(code & 1);
        }
        private static int Q(float x) => (int)(x * 128 + 0.5f);
        private static float F(int q) => q / 128f;

        private static void WritePlayer(PacketWriter w, PlayerState p)
        {
            w.Name(p.name ?? "");
            w.Write((byte)p.team); w.Write((byte)p.faction); w.Write((byte)p.ai); w.Write(p.eliminated);
            Put(w,p.credits); Put(w,p.power); Put(w,p.used); Put(w,p.tech);
            Put(w,p.units); Put(w,p.buildings); Put(w,p.kills); Put(w,p.losses);
            Put(w,p.gathered); Put(w,p.produced); Signed(w,p.spent); Put(w,p.lastSeq);
        }

        private static PlayerState ReadPlayer(BinaryReader r)
        {
            int size = Count(r, 256);
            var name = r.ReadBytes(size);
            if (name.Length != size) throw new EndOfStreamException();
            return new PlayerState {
                name = Encoding.UTF8.GetString(name), team = r.ReadByte(), faction = r.ReadByte(),
                ai = r.ReadByte(), eliminated = r.ReadBoolean(), credits = Get(r), power = Get(r), used = Get(r), tech = Get(r),
                units = Get(r), buildings = Get(r), kills = Get(r), losses = Get(r), gathered = Get(r),
                produced = Get(r), spent = Signed(r), lastSeq = Get(r)
            };
        }

        private static void ValidateLoad(Snapshot s, in EntityState e)
        {
            if ((e.order==Op.Scatter || e.order > (s.UsesOperations ? Op.Infiltrate : s.UsesManeuvers ? Op.ForceFire : s.UsesCombinedArms ? Op.Disembark : Op.Surrender)) ||
                (e.queue?.Length ?? 0)>Catalog.Capacity(s) ||
                !Catalog.Known(e.kind) || e.kind > (s.UsesOperations ? Kind.Drone : s.UsesCombinedArms ? Kind.House : s.UsesBarracks ? Kind.Barracks : Kind.Rook))
                throw new InvalidDataException("兵种或命令与规则不符");
            if (e.order==Op.Infiltrate && e.kind!=Kind.Spy ||
                Operations.Special(e.kind) && (e.owner<0 || e.owner>=s.players.Length ||
                !AirOps.Available(s.players[e.owner].faction,e.kind,s.UsesAirOps)))
                throw new InvalidDataException("特战单位或命令无效");
            if (!s.UsesAirOps && AirOps.NewKind(e.kind) || !s.UsesFieldDamage && e.kind==Kind.Medic)
                throw new InvalidDataException("兵种版本不符");
            if ((e.impactTarget!=0 || e.impactPoint!=0) && (!s.UsesLogistics || !Catalog.FiresProjectile(e.kind) ||
                e.impactTarget<0 || e.impactTarget==e.id || e.lastAction<=0 || e.lastAction>s.tick || s.tick-e.lastAction>=6))
                throw new InvalidDataException("弹着目标无效");
            if (e.impactPoint!=0)
            {
                int edge=MapData.Side(s.map,s.UsesFrontline)-1;
                if (e.impactTarget!=0 || e.impactPoint<0 || s.seat>=0 && e.owner!=s.seat ||
                    e.impactX>edge || e.impactZ>edge)
                    throw new InvalidDataException("强攻落点无效");
            }
            if ((uint)e.weaponDamage > FieldDamage.Broken || e.weaponDamage != 0 &&
                (!s.UsesFieldDamage || !FieldDamage.HasWeapon(e.kind) || e.owner<0))
                throw new InvalidDataException("武器损伤无效");
            bool own=s.seat<0 || s.seat==e.owner;
            if((uint)e.experience>Veterancy.Third || e.experience!=0 &&
                (!s.UsesVeterancy || e.owner<0 || !Catalog.Trainable(e.kind) ||
                 !own && e.experience!=Veterancy.Threshold(e.stars)))
                throw new InvalidDataException("单位经验无效");
            if(e.waitingFunds && (!s.UsesVeterancy || !own || e.owner<0 || !Catalog.Get(e.kind).building ||
                e.progress!=1000 || e.blocked || e.queue==null || e.queue.Length==0))
                throw new InvalidDataException("生产待款状态无效");
            if(e.queue!=null)
                foreach(var k in e.queue)
                    if(!Catalog.Trainable(k) || Operations.Special(k) && (!s.UsesOperations || e.owner<0 || e.owner>=s.players.Length ||
                        !AirOps.Available(s.players[e.owner].faction,k,s.UsesAirOps)) || !s.UsesAirOps && AirOps.NewKind(k) || !s.UsesFieldDamage && k==Kind.Medic)
                        throw new InvalidDataException("队列兵种版本不符");
            if(s.UsesAirOps && AirOps.FixedWing(e.kind))
            {
                if (e.flight>FlightStage.Diverting || e.airfield<0 || (uint)e.altitude>1000 ||
                    (s.seat>=0 && e.owner!=s.seat && (e.airfield!=0 || e.train!=0 || e.cargo!=0)))
                    throw new InvalidDataException("飞机状态无效");
            }
            else if(e.flight!=FlightStage.None || e.airfield!=0 || e.altitude!=0)
                throw new InvalidDataException("机位状态与单位不符");
            if (e.manifest == 0 && e.module == Kind.None) return;
            if (!s.UsesCombinedArms || !CombinedArms.ValidBay(e,s.UsesFieldDamage,s.UsesOperations) ||
                (e.manifest != 0 && s.seat >= 0 && s.seat != e.owner) ||
                (e.kind == Kind.Modular && (s.seat < 0 || s.seat == e.owner) && e.manifest == 0))
                throw new InvalidDataException("乘员或战车模块无效");
        }

        private static bool SameQueue(Kind[] a, Kind[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; ++i) if (a[i] != b[i]) return false;
            return true;
        }

        private static int Diff(in EntityState a, in EntityState b)
        {
            int mask = 0;
            if (a.kind != b.kind || a.owner != b.owner || a.maxHp != b.maxHp) mask |= Identity;
            if (Q(a.x) != Q(b.x) || Q(a.z) != Q(b.z)) mask |= Position;
            if (a.hp != b.hp || a.cargo != b.cargo) mask |= Health;
            if (a.idle != b.idle || a.repairing != b.repairing || a.blocked != b.blocked ||
                a.manifest != b.manifest || a.module != b.module || a.weaponDamage != b.weaponDamage ||
                a.experience != b.experience || a.waitingFunds != b.waitingFunds) mask |= Flags;
            if (a.order != b.order || a.target != b.target || Q(a.dx) != Q(b.dx) || Q(a.dz) != Q(b.dz)) mask |= Orders;
            if (!SameQueue(a.queue, b.queue)) mask |= Production;
            if (a.lastHit != b.lastHit || a.lastAction != b.lastAction ||
                a.impactTarget != b.impactTarget || a.impactPoint!=b.impactPoint) mask |= Timing;
            if (a.progress != b.progress || a.train != b.train || a.flight!=b.flight ||
                a.airfield!=b.airfield || a.altitude!=b.altitude) mask |= Status;
            return mask;
        }

        private static void WriteEntity(PacketWriter w, int mask, in EntityState a, in EntityState basis, bool airOps, bool logistics)
        {
            if ((mask & Identity) != 0) { w.Write((byte)a.kind); Signed(w,a.owner); Put(w,a.maxHp); }
            if ((mask & Position) != 0) { Signed(w,Q(a.x) - Q(basis.x)); Signed(w,Q(a.z) - Q(basis.z)); }
            if ((mask & Health) != 0) { Put(w,a.hp); Put(w,a.cargo); }
            if ((mask & Flags) != 0)
            {
                w.Write((byte)((a.idle ? 1 : 0) | (a.repairing ? 2 : 0) | (a.blocked ? 4 : 0) |
                    (a.manifest != 0 ? 8 : 0) | (a.module != Kind.None ? 16 : 0) | (a.weaponDamage != 0 ? 32 : 0) |
                    (a.experience != 0 ? 64 : 0) | (a.waitingFunds ? 128 : 0)));
                if (a.manifest != 0) Put(w,a.manifest);
                if (a.module != Kind.None) w.Write((byte)a.module);
                if (a.weaponDamage != 0) w.Write((byte)a.weaponDamage);
                if (a.experience != 0) Put(w,a.experience);
            }
            if ((mask & Orders) != 0)
            {
                w.Write((byte)a.order); Put(w,a.target);
                Signed(w,Q(a.dx)-Q(basis.dx)); Signed(w,Q(a.dz)-Q(basis.dz));
            }
            if ((mask & Production) != 0)
            {
                w.Write((byte)(a.queue == null ? 0 : a.queue.Length + 1));
                if (a.queue != null)
                    for (int i = 0; i < a.queue.Length; ++i) w.Write((byte)a.queue[i]);
            }
            if ((mask & Timing) != 0)
            {
                Signed(w,a.lastHit); Signed(w,a.lastAction);
                if (logistics && a.lastAction>0 && Catalog.FiresProjectile(a.kind))
                    Signed(w,a.impactTarget!=0?a.impactTarget:-a.impactPoint);
            }
            if ((mask & Status) != 0)
            {
                Put(w,a.progress); Put(w,a.train);
                if(airOps && AirOps.FixedWing(a.kind))
                {
                    w.Write((byte)a.flight); Put(w,a.airfield); Put(w,a.altitude);
                }
            }
        }

        private static EntityState ReadEntity(BinaryReader r, int mask, int id, EntityState a, Kind maxKind, bool airOps, bool fieldDamage, bool veterancy, bool logistics)
        {
            a.id = id;
            if ((mask & Identity) != 0)
            {
                a.kind = (Kind)r.ReadByte(); a.owner = Signed(r); a.maxHp = Get(r);
                if (a.kind < Kind.Ore || !Catalog.Known(a.kind) || a.kind > maxKind || a.owner < -1 || a.owner >= 8) throw new InvalidDataException("实体信息无效");
            }
            if ((mask & Position) != 0)
            {
                a.x = F(Q(a.x) + Signed(r)); a.z = F(Q(a.z) + Signed(r));
            }
            if ((mask & Health) != 0) { a.hp = Get(r); a.cargo = Get(r); }
            if ((mask & Flags) != 0)
            {
                byte flags = r.ReadByte();
                if (!veterancy && flags > (fieldDamage ? 63 : maxKind == Kind.House ? 31 : 7)) throw new InvalidDataException("实体标记无效");
                a.manifest = (flags & 8) == 0 ? 0 : Count(r,0xffffff);
                a.module = (flags & 16) == 0 ? Kind.None : (Kind)r.ReadByte();
                a.weaponDamage = (flags & 32) == 0 ? 0 : r.ReadByte();
                a.experience = (flags & 64) == 0 ? 0 : Count(r,Veterancy.Third);
                a.waitingFunds = (flags & 128) != 0;
                a.idle = (flags & 1) != 0; a.repairing = (flags & 2) != 0; a.blocked = (flags & 4) != 0;
            }
            if ((mask & Orders) != 0)
            {
                a.order = (Op)r.ReadByte(); a.target = Get(r);
                a.dx = F(Q(a.dx) + Signed(r)); a.dz = F(Q(a.dz) + Signed(r));
            }
            if ((mask & Production) != 0)
            {
                int n = r.ReadByte() - 1;
                if (n > Catalog.QueueLimit) throw new InvalidDataException("队列长度无效");
                a.queue = n < 0 ? null : n == 0 ? Array.Empty<Kind>() : new Kind[n];
                for (int i = 0; i < n; ++i)
                {
                    var unit = (Kind)r.ReadByte();
                    if (unit > maxKind || !Catalog.Trainable(unit)) throw new InvalidDataException("队列兵种无效");
                    a.queue[i] = unit;
                }
            }
            if ((mask & Timing) != 0)
            {
                a.lastHit = Signed(r); a.lastAction = Signed(r);
                int impact=logistics && a.lastAction>0 && Catalog.FiresProjectile(a.kind) ? Signed(r) : 0;
                a.impactTarget=impact>0?impact:0;
                a.impactPoint=impact<0?-impact:0;
            }
            if ((mask & Status) != 0)
            {
                a.progress = Count(r, 1000); a.train = Count(r,1000);
                if (airOps && AirOps.FixedWing(a.kind))
                {
                    a.flight=(FlightStage)r.ReadByte(); a.airfield=Get(r); a.altitude=Count(r,1000);
                }
                else { a.flight=FlightStage.None; a.airfield=a.altitude=0; }
            }
            return a;
        }

        private static void WriteFog(PacketWriter w, byte[] current, byte[] old)
        {
            int cursor = 0;
            for (int k = 0; k < current.Length; ++k)
            {
                byte value = current[k];
                if (value == (old == null ? 0 : old[k])) continue;
                int head = k;
                while (k + 1 < current.Length && current[k + 1] == value && (old == null || old[k + 1] != value)) ++k;
                Put(w, head - cursor + 1);
                Put(w, ((k - head) << 2) | value);
                cursor = k + 1;
            }
            Put(w, 0);
        }

        private static byte[] ReadFog(BinaryReader r, int length, byte[] old, byte[] buffer)
        {
            bool reuse = buffer != null && buffer.Length == length;
            var result = reuse ? buffer : new byte[length];
            if (old != null) Array.Copy(old, result, length);
            else if (reuse) Array.Clear(result,0,length);
            int cursor = 0;
            for (;;)
            {
                int skip = Count(r, length + 1);
                if (skip == 0) break;
                cursor += skip - 1;
                int code = Count(r, length * 4 + 2);
                int n = (code >> 2) + 1;
                byte value = (byte)(code & 3);
                if (cursor + n > length || value > 2) throw new InvalidDataException("视野区域无效");
                for (int i = 0; i < n; ++i) result[cursor++] = value;
            }
            return result;
        }

        private static int ValidateBaseline(Snapshot s, Snapshot old, int tick)
        {
            if ((uint)s.map >= (uint)MapData.Widths.Length) throw new InvalidDataException("快照地图无效");
            int width = MapData.Side(s.map, s.UsesFrontline);
            int area = width * width;
            if ((old == null ? -1 : old.tick) != tick ||
                (old != null && (old.seat != s.seat || old.map != s.map || old.seed != s.seed || old.victory != s.victory ||
                                 old.UsesBarracks != s.UsesBarracks || old.UsesNations != s.UsesNations || old.UsesCombinedArms != s.UsesCombinedArms || old.UsesTraffic != s.UsesTraffic || old.UsesAirOps != s.UsesAirOps || old.UsesManeuvers != s.UsesManeuvers ||
                                 old.UsesRefinerySlots != s.UsesRefinerySlots || old.UsesTowerRange != s.UsesTowerRange || old.UsesFrontline != s.UsesFrontline ||
                                 old.UsesFieldDamage != s.UsesFieldDamage || old.UsesVeterancy != s.UsesVeterancy || old.UsesOperations != s.UsesOperations || old.UsesLogistics != s.UsesLogistics ||
                                 old.tick > s.tick || old.fog == null || old.fog.Length != area)))
                throw new InvalidDataException("快照基线失配，需要请求完整帧");
            return area;
        }

        // Never truncate an invalid country/team into a byte on write. A delta
        // cannot change the roster, even if the map, seed and seat still match.
        private static void ValidateRoster(Snapshot s, Snapshot baseline)
        {
            var seats = s.players;
            if (seats == null || seats.Length < 2 || seats.Length > MapData.Seats(s.map,s.UsesFrontline) || s.seat < -1 || s.seat >= seats.Length ||
                s.UsesNations && !s.UsesBarracks || s.UsesCombinedArms && !s.UsesNations || s.UsesTraffic && !s.UsesCombinedArms || s.UsesAirOps && !s.UsesTraffic || s.UsesManeuvers && !s.UsesAirOps ||
                s.UsesRefinerySlots && !s.UsesManeuvers || s.UsesTowerRange && !s.UsesRefinerySlots || s.UsesFrontline && !s.UsesTowerRange ||
                s.UsesFieldDamage && !s.UsesFrontline || s.UsesVeterancy && !s.UsesFieldDamage || s.UsesOperations && !s.UsesVeterancy || s.UsesLogistics && !s.UsesOperations || s.map >= 7 && !s.UsesCombinedArms)
                throw new InvalidDataException("快照席位无效");
            if (baseline != null && baseline.players?.Length != seats.Length)
                throw new InvalidDataException("席位数量与基线不符");
            if (baseline!=null && baseline.story.id!=s.story.id || !s.UsesOperations && s.story.id!=0 ||
                !Campaign.ValidProgress(s))
                throw new InvalidDataException("战役进度与快照不符");
            for (int q = 0; q < seats.Length; ++q)
            {
                var p = seats[q];
                bool ValidTimer(int until,int duration) => until==0 ||
                    s.UsesOperations && until>s.tick && until<=s.tick+duration && (s.ended || s.seat<0 || s.seat==q);
                if (!ValidTimer(p.outageUntil,Operations.Outage) || !ValidTimer(p.sabotageUntil,Operations.Outage) ||
                    !ValidTimer(p.scanUntil,Operations.IntelDuration))
                    throw new InvalidDataException("特战计时无效");
                if ((uint)p.team > 7 || (uint)p.faction >= (s.UsesNations ? Nations.Limit(s.UsesOperations) : 2) ||
                    baseline != null && (baseline.players[q].team != p.team || baseline.players[q].faction != p.faction))
                    throw new InvalidDataException("国家或同盟与规则不符");
            }
        }

        public static byte[] Encode(Snapshot current, Snapshot baseline = null)
        {
            using (var w = new PacketWriter(current,baseline))
            {
                WritePacket(w,current,baseline);
                return w.ToArray();
            }
        }

        public static string EncodeBase64(Snapshot current, Snapshot baseline = null)
        {
            using (var w = new PacketWriter(current,baseline))
            {
                WritePacket(w,current,baseline);
                return w.Base64();
            }
        }

        private static void WritePacket(PacketWriter w, Snapshot current, Snapshot baseline)
        {
            int baseTick = baseline?.tick ?? -1;
            int area = ValidateBaseline(current, baseline, baseTick);
            ValidateRoster(current, baseline);
            if (current.fog == null || current.fog.Length != area) throw new InvalidDataException("视野大小与地图不匹配");
            w.Write(current.UsesLogistics ? LogisticsMagic : current.UsesOperations ? OperationsMagic : current.UsesVeterancy ? VeteranMagic : current.UsesFieldDamage ? FieldMagic : current.UsesFrontline ? FrontlineMagic : current.UsesTowerRange ? TowerMagic : current.UsesRefinerySlots ? RefineryMagic : current.UsesManeuvers ? ManeuverMagic :
                current.UsesAirOps ? AirMagic : current.UsesTraffic ? TrafficMagic : current.UsesCombinedArms ? CombinedMagic : current.UsesBarracks ? (current.UsesNations ? NationsMagic : Magic) : EarlierMagic);
            Put(w, current.tick); Signed(w, baseTick); Signed(w, current.seat);
            Put(w,current.map); w.Write(current.seed); Signed(w,current.winner);
            Put(w,current.tideTicks); Put(w,current.timeLimit); Put(w,current.victory);
            w.Write(current.ended); w.Write(current.tideOpen);
            Put(w,current.players.Length);
            foreach (var p in current.players)
            {
                WritePlayer(w,p);
                if (current.UsesOperations) { Put(w,p.outageUntil); Put(w,p.sabotageUntil); Put(w,p.scanUntil); }
            }
            if (current.UsesOperations)
            {
                var m=current.story;
                Put(w,m.id);
                if (m.id!=0)
                {
                    Put(w,m.stage); Put(w,m.value); Put(w,m.x); Put(w,m.z);
                    Put(w,m.since); Put(w,m.waves); Put(w,m.nextWave); w.Write((byte)m.reason);
                }
            }
            WriteFog(w, current.fog, baseline?.fog);
            if (current.UsesFrontline)
            {
                var changes = current.terrainDamage ?? Array.Empty<int>();
                Put(w, changes.Length);
                int previousCell = -1;
                foreach (int value in changes)
                {
                    int cell = value >> 8;
                    if (cell <= previousCell || cell >= area || (value & 255) == 0)
                        throw new InvalidDataException("地形变更无效");
                    Put(w, cell - previousCell);
                    w.Write((byte)(value & 255));
                    previousCell = cell;
                }
            }
            var now = current.entities;
            var old = baseline?.entities ?? Array.Empty<EntityState>();
            int currentCount = current.EntityCount, oldCount = baseline?.EntityCount ?? 0;
            Put(w, currentCount);
            int i = 0, j = 0, last = 0;
            while (i < currentCount || j < oldCount)
            {
                int left = i < currentCount ? now[i].id : int.MaxValue;
                int right = j < oldCount ? old[j].id : int.MaxValue;
                if (left > right)
                {
                    Put(w, right - last); w.Write((byte)0); last = right; j++;
                }
                else
                {
                    EntityState basis = left == right ? old[j++] : default;
                    int mask = left == right ? Diff(now[i], basis) : All;
                    if (mask != 0)
                    {
                        Put(w, left - last); w.Write((byte)mask);
                        ValidateLoad(current,now[i]);
                        WriteEntity(w, mask, now[i], basis,current.UsesAirOps,current.UsesLogistics);
                        last = left;
                    }
                    i++;
                }
            }
            Put(w,0);
            Put(w,current.events.Length);
            foreach (var e in current.events)
            {
                if (!Catalog.Known(e.type) || !current.UsesOperations && Operations.Special(e.type) ||
                    e.kind > (current.UsesOperations ? EventKind.Relief : current.UsesCombinedArms ? EventKind.Disembarked : EventKind.LineRestored) ||
                    !current.UsesAirOps && AirOps.NewKind(e.type) || !current.UsesFieldDamage && e.type==Kind.Medic)
                    throw new InvalidDataException("事件类型版本不符");
                Put(w,e.id); Put(w,e.tick); Signed(w,e.owner); Put(w,e.entity); Put(w,e.target);
                Put(w,Q(e.x)); Put(w,Q(e.z)); w.Write((byte)e.kind); w.Write((byte)e.type);
            }
            // Absolute replacement, never an implicit carry-over. Omit the
            // extension entirely for ordinary and historical packets. Write a
            // zero count explicitly when an acknowledged edge set disappears.
            int n = current.blockedCells?.Length ?? 0;
            if (current.victory != TideLine.Mode && n == 0 && (baseline?.blockedCells?.Length ?? 0) == 0) return;
            if (n > current.fog.Length) throw new InvalidDataException("占地格数目无效");
            w.Write(EdgeCells);
            Put(w,n);
            int prior = -1;
            for (int k = 0; k < n; ++k)
            {
                int cell = current.blockedCells[k];
                if (cell <= prior || cell >= current.fog.Length || current.fog[cell] != 2)
                    throw new InvalidDataException("占地格必须为可见的有序地块");
                Put(w,cell - prior);
                prior = cell;
            }
            if (current.victory == TideLine.Mode) WriteLine(w, current);
        }

        // Decode returns an exact snapshot. DecodeInto is intended for
        // alternating caller-owned buffers. Never present a failed scratch
        // frame, nor refill the currently accepted baseline or a live frame.
        public static Snapshot Decode(byte[] data, Snapshot baseline = null) =>
            DecodePacket(data,data?.Length ?? 0,baseline,null);

        public static Snapshot DecodeInto(byte[] data, Snapshot target, Snapshot baseline = null) =>
            ReadInto(data,data?.Length ?? 0,target,baseline);

        public static Snapshot DecodeBase64Into(string encoded, Snapshot target, Snapshot baseline = null)
        {
            if (encoded == null || encoded.Length > (FrameLimit+2) / 3 * 4)
                throw new InvalidDataException("快照长度无效");
            byte[] bytes = ArrayPool<byte>.Shared.Rent(encoded.Length / 4 * 3 + 3);
            int used = 0;
            try
            {
                if (!Convert.TryFromBase64String(encoded,bytes,out used))
                    throw new InvalidDataException("快照编码无效");
                return ReadInto(bytes,used,target,baseline);
            }
            finally
            {
                if (used > 0) Array.Clear(bytes,0,used);
                ArrayPool<byte>.Shared.Return(bytes);
            }
        }

        private static Snapshot ReadInto(byte[] data, int length, Snapshot target, Snapshot baseline)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (baseline != null && (ReferenceEquals(baseline,target) ||
                target.players != null && ReferenceEquals(baseline.players,target.players) ||
                target.fog != null && ReferenceEquals(baseline.fog,target.fog) ||
                target.nodes != null && target.nodes.Length > 0 && ReferenceEquals(baseline.nodes,target.nodes) ||
                target.scores != null && target.scores.Length > 0 && ReferenceEquals(baseline.scores,target.scores) ||
                target.blockedCells != null && target.blockedCells.Length != 0 && ReferenceEquals(baseline.blockedCells,target.blockedCells) ||
                target.entities != null && target.entities.Length > 0 && ReferenceEquals(baseline.entities,target.entities) ||
                target.events != null && target.events.Length > 0 && ReferenceEquals(baseline.events,target.events)))
                throw new ArgumentException("读取目标不可与基线共享存储",nameof(target));
            try
            {
                return DecodePacket(data,length,baseline,target);
            }
            catch
            {
                target.active = 0;
                target.nodes = Array.Empty<LineNode>();
                target.scores = Array.Empty<int>();
                target.blockedCells = Array.Empty<int>();
                target.terrainDamage = Array.Empty<int>();
                if (target.entities != null) Array.Clear(target.entities,0,target.entities.Length);
                throw;
            }
        }

        private static Snapshot DecodePacket(byte[] data, int length, Snapshot baseline, Snapshot buffer)
        {
            if (data == null || length > FrameLimit) throw new InvalidDataException("快照长度无效");
            using (var ms = new MemoryStream(data,0,length,false,false))
            using (var r = new BinaryReader(ms))
            {
                var magic = r.ReadUInt32();
                if (magic != LogisticsMagic && magic != OperationsMagic && magic != VeteranMagic && magic != FieldMagic && magic != FrontlineMagic && magic != TowerMagic && magic != RefineryMagic && magic != ManeuverMagic && magic != AirMagic && magic != TrafficMagic && magic != CombinedMagic && magic != NationsMagic && magic != Magic && magic != EarlierMagic) throw new InvalidDataException("快照版本无效");
                int tick = Count(r,7200 * World.Hz);
                int baseTick = Signed(r);
                var result = buffer ?? new Snapshot();
                result.UsesBarracks = magic != EarlierMagic;
                result.UsesLogistics = magic == LogisticsMagic;
                result.UsesOperations = result.UsesLogistics || magic == OperationsMagic;
                result.UsesVeterancy = result.UsesOperations || magic == VeteranMagic;
                result.UsesFieldDamage = result.UsesVeterancy || magic == FieldMagic;
                result.UsesFrontline = result.UsesFieldDamage || magic == FrontlineMagic;
                result.UsesTowerRange = result.UsesFrontline || magic == TowerMagic;
                result.UsesRefinerySlots = result.UsesTowerRange || magic == RefineryMagic;
                result.UsesManeuvers = result.UsesRefinerySlots || magic == ManeuverMagic;
                result.UsesAirOps = result.UsesManeuvers || magic == AirMagic;
                result.UsesTraffic = result.UsesAirOps || magic == TrafficMagic;
                result.UsesCombinedArms = result.UsesTraffic || magic == CombinedMagic;
                result.UsesNations = result.UsesCombinedArms || magic == NationsMagic;
                var maxKind = result.UsesOperations ? Kind.Drone : result.UsesCombinedArms ? Kind.House : result.UsesBarracks ? Kind.Barracks : Kind.Rook;
                result.tick = tick;
                result.seat = Signed(r);
                result.map = Count(r,MapData.Names.Length - 1);
                result.seed = r.ReadInt32();
                result.winner = Signed(r);
                result.tideTicks = Get(r);
                result.timeLimit = Get(r);
                result.victory = Count(r, TideLine.Mode);
                result.ended = r.ReadBoolean();
                result.tideOpen = r.ReadBoolean();
                int area = ValidateBaseline(result, baseline, baseTick);
                int seats = Count(r,8);
                if (result.players == null || result.players.Length != seats)
                    result.players = new PlayerState[seats];
                for (int q = 0; q < seats; ++q)
                {
                    result.players[q] = ReadPlayer(r);
                    if (result.UsesOperations)
                    {
                        result.players[q].outageUntil=Get(r);
                        result.players[q].sabotageUntil=Get(r);
                        result.players[q].scanUntil=Get(r);
                    }
                }
                result.story=default;
                if (result.UsesOperations)
                {
                    int mission=Count(r,Campaign.Count);
                    if (mission!=0)
                        result.story=new MissionProgress { id=mission, stage=Get(r), value=Get(r), x=Get(r), z=Get(r),
                            since=Get(r), waves=Get(r), nextWave=Get(r), reason=(MissionFailure)r.ReadByte() };
                }
                ValidateRoster(result, baseline);
                result.fog = ReadFog(r,area,baseline?.fog,result.fog);
                int changed = result.UsesFrontline ? Count(r, area) : 0;
                if (changed == 0) result.terrainDamage = Array.Empty<int>();
                else
                {
                    int cell = -1;
                    var changes = new int[changed];
                    for (int k = 0; k < changed; ++k)
                    {
                        int gap = Count(r, area - 1 - cell);
                        int damage = r.ReadByte();
                        if (gap == 0 || damage == 0) throw new InvalidDataException("地形变更无效");
                        cell += gap;
                        changes[k] = (cell << 8) | damage;
                    }
                    result.terrainDamage = changes;
                }
                var old = baseline?.entities ?? Array.Empty<EntityState>();
                int oldCount = baseline?.EntityCount ?? 0;
                int required = Count(r,MaxEntities);
                int previous = result.EntityCount;
                var now = result.entities;
                if (now == null || now.Length < required)
                {
                    now = result.entities = new EntityState[buffer == null ? required : (required + 63) & ~63];
                    previous = 0;
                }
                int i = 0, j = 0, last = 0;
                for (;;)
                {
                    int gap = Count(r,int.MaxValue - last);
                    if (gap == 0) break;
                    int id = last += gap;
                    while (j < oldCount && old[j].id < id)
                    {
                        if (i >= required) throw new InvalidDataException("增量数量不一致");
                        now[i++] = old[j++];
                    }
                    bool present = j < oldCount && old[j].id == id;
                    byte mask = r.ReadByte();
                    if (!present && mask != All) throw new InvalidDataException("增量基线缺少实体");
                    EntityState basis = present ? old[j++] : default;
                    if (mask == 0) continue;
                    if (i >= required) throw new InvalidDataException("增量超出目标帧");
                    now[i] = ReadEntity(r, mask, id, basis, maxKind,result.UsesAirOps,result.UsesFieldDamage,result.UsesVeterancy,result.UsesLogistics);
                    ValidateLoad(result,now[i]);
                    i++;
                }
                if (oldCount - j != required - i) throw new InvalidDataException("增量帧未对齐");
                Array.Copy(old, j, now, i, oldCount - j);
                if (previous > required) Array.Clear(now,required,previous-required);
                result.active = buffer == null ? -1 : required;
                if (baseline != null && (baseline.active >= 0 || buffer != null))
                    for (int k = 0; k < required; ++k)
                        if (now[k].queue != null && now[k].queue.Length > 0)
                            now[k].queue = (Kind[])now[k].queue.Clone();
                int eventCount = Count(r,World.RingSize);
                if (result.events == null || result.events.Length != eventCount)
                    result.events = eventCount == 0 ? Array.Empty<SimEvent>() : new SimEvent[eventCount];
                for (int q = 0; q < result.events.Length; ++q)
                {
                    result.events[q] = new SimEvent { id = Get(r), tick = Get(r), owner = Signed(r), entity = Get(r),
                        target = Get(r), x = F(Get(r)), z = F(Get(r)), kind = (EventKind)r.ReadByte(), type = (Kind)r.ReadByte() };
                    if (!result.UsesFieldDamage && result.events[q].type==Kind.Medic ||
                        !result.UsesAirOps && AirOps.NewKind(result.events[q].type) || !Catalog.Known(result.events[q].type) || result.events[q].type > maxKind || result.events[q].kind > (result.UsesOperations ? EventKind.Relief : result.UsesCombinedArms ? EventKind.Disembarked : EventKind.LineRestored)) throw new InvalidDataException("事件类型无效");
                }
                int edges = 0;
                if (ms.Position < ms.Length)
                {
                    if (r.ReadByte() != EdgeCells) throw new InvalidDataException("快照末尾包含多余数据");
                    edges = Count(r,result.fog.Length);
                }
                if (edges == 0) result.blockedCells = Array.Empty<int>();
                else
                {
                    if (result.blockedCells == null || result.blockedCells.Length != edges)
                        result.blockedCells = new int[edges];
                    int cell = -1;
                    for (int k = 0; k < edges; ++k)
                    {
                        int gap = Count(r,result.fog.Length - cell - 1);
                        if (gap == 0) throw new InvalidDataException("占地格序号重复");
                        cell += gap;
                        if (result.fog[cell] != 2) throw new InvalidDataException("占地格超出当前视野");
                        result.blockedCells[k] = cell;
                    }
                }
                ReadLine(r, result);
                if (ms.Position != ms.Length) throw new InvalidDataException("快照末尾包含多余数据");
                return result;
            }
        }
    }
}
