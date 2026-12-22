using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        // All flight paths, ordnance and parking reservations belong to the
        // same 20 Hz room as the ground battle. No client movement messages.
        // Heading 0 is +Z. A fixed table keeps the turn integrator deterministic.
        static int Sine(int h) => (h & 31) switch
        {
            0 or 16=>0, 1 or 15=>200, 2 or 14=>392, 3 or 13=>569, 4 or 12=>724,
            5 or 11=>851, 6 or 10=>946, 7 or 9=>1004, 8=>1024,
            17 or 31=>-200, 18 or 30=>-392, 19 or 29=>-569, 20 or 28=>-724,
            21 or 27=>-851, 22 or 26=>-946, 23 or 25=>-1004, _=>-1024
        };
        static int AimHeading(int dx,int dz)
        {
            int best=0,angle=0;
            for(int h=0;h<32;h++)
            {
                int score=dx*Sine(h)+dz*Sine(h+8);
                if(score>best){best=score;angle=h;}
            }
            return angle;
        }
        int AirSpeed(Actor a) => a.d.step+(players[a.owner].tech==2?a.d.step*15/100:0);

        // Never resolve a blocked flight by placing it on top of another unit.
        // Shorten the step in a tight pack, bank around, then rejoin the route.
        bool FlyCourse(Actor a,int dx,int dz,bool tighten=false)
        {
            int turn=(AimHeading(dx,dz)-a.azimuth+48)%32-16;
            int h=(a.azimuth+Clamp(turn,tighten?-4:-1,tighten?4:1))&31;
            int speed=AirSpeed(a);
            // Once on course, steer to the exact tangent. Rounding to the
            // nearest of 32 headings all the way to the target used to kick
            // the wingtips left and right on a long, straight attack run.
            if(UsesManeuvers && Math.Abs(turn)<=1 && Dist(dx,dz)>4*speed*speed)
            {
                CapVelocity(dx,dz,speed,out int mx,out int mz);
                if(TryDrive(a,mx,mz,out _)){a.azimuth=h;a.avoidUntil=0;return true;}
            }
            bool nav=a.flight==FlightStage.Sortie && Dist(dx,dz)>Dist(3*U,0);
            // Two parallel aircraft whose inside wings block one another must
            // bank apart, rather than flying side by side past their patrol.
            const int rate=2,threshold=6,duration=6;
            if(nav&&a.avoidUntil>Tick)
            {
                if(Math.Abs(turn)<=2 || Math.Sign(turn)==Math.Sign(a.avoidSide))a.avoidUntil=0;
                else {h=(a.azimuth+a.avoidSide)&31;speed=Math.Max(7,speed*2/5);}
            }
            int side=a.flightSide==0?1:a.flightSide;
            for(int round=0;round<2;round++,speed=Math.Max(3,speed/3))
            for(int i=0;i<32;i++)
            {
                int yaw=(h+side*((i+1)/2)*((i&1)==0?1:-1))&31;
                if(!TryDrive(a,Sine(yaw)*speed/1024,Sine(yaw+8)*speed/1024,out Actor obstacle))
                {
                    if(i==0&&round==0&&nav&&Math.Abs(turn)>=threshold&&obstacle!=null&&a.avoidUntil<=Tick)
                    {
                        speed=Math.Max(7,speed*2/5);
                        a.avoidSide= -Math.Sign(turn)*rate;
                        h=(a.azimuth+a.avoidSide)&31;
                        a.avoidUntil=Tick+duration;
                        i=-1;
                    }
                    continue;
                }
                a.azimuth=yaw;
                if(i>0)a.flightSide=(i&1)==0?side:-side;
                return true;
            }
            return false;
        }

        // Parallel taxi lanes on opposite sides of a diagonal. Even two
        // attack aircraft have more than two hull radii between their centres.
        static int BayOffset(Actor a)=>a.kind==Kind.Tempest?0:a.bay==0?-119:119;
        int FreeBay(Actor field,Actor plane,bool protectQueue)
        {
            int taken=0, free=AirOps.Bays;
            for(int i=0;i<live.Count;i++)
            {
                Actor other=live[i];
                if(!other.alive || other==plane || other.fieldId!=field.id)continue;
                taken|=1<<other.bay;
                free-=AirOps.Slots(other.kind);
            }
            if(protectQueue)for(int j=0;j<field.queueCount;j++)free-=AirOps.Slots(field.queue[j]);
            if(free<AirOps.Slots(plane.kind))return -1;
            return (taken&1)==0?0:1;
        }
        private void AssignHangar(Actor a,Actor field)
        {
            a.flightSide=(a.id&1)==0?1:-1;
            a.bay=FreeBay(field,a,false);
            a.cargo=AirOps.Rounds(a.kind);
            if(a.bay<0){a.altitude=1000;a.flight=FlightStage.Diverting;return;}
            a.fieldId=field.id;
            int x=field.x+BayOffset(a),z=field.z+BayOffset(a);
            if(RoomAt(a.kind,x,z,a))
            {
                MoveBody(a,x,z,true);
                Park(a,false);
            }
            else {a.altitude=1000;a.flight=FlightStage.Returning;}
            if(field.rallyX!=field.x || field.rallyZ!=field.z)
                Execute(a,new Order{op=Op.AttackMove,x=field.rallyX,z=field.rallyZ,fromX=x,fromZ=z});
        }
        void Park(Actor a,bool reload)
        {
            a.flight=reload?FlightStage.Rearming:FlightStage.Ready;
            a.altitude=0; a.azimuth=12; a.victim=0;
            a.service=reload?AirOps.ReloadTicks(a.kind):0;
            a.returnBy=a.runUntil=a.escapeUntil=0;
            a.approachSince=a.fixUntil=a.fixX=a.fixZ=0;
        }
        static void BeginReturn(Actor a,bool finish)
        {
            a.approachSince=a.fixUntil=0;
            if(finish)NextOrder(a);
            a.flight=FlightStage.Returning;
            a.victim=0;
            a.runUntil=0;
        }
        void AssignMission(Actor a, Order order)
        {
            if(order.op==Op.Hold || order.op==Op.Stop || order.op==Op.Retreat)
            {
                Execute(a,default);
                if(a.flight==FlightStage.Sortie) BeginReturn(a,false);
                return;
            }
            // While servicing, accept a next destination, but never let a
            // fresh order cancel the mandatory return or refill a weapon.
            Execute(a,order);
            if(a.flight==FlightStage.Sortie && a.cargo>0)a.runUntil=0;
        }

        void Divert(Actor a)
        {
            if (a.flight==FlightStage.Ready || a.flight==FlightStage.Rearming)
            {
                Remove(a,true);return;
            }
            a.fieldId=0;a.altitude=Math.Min(1000,a.altitude+75);a.flight=FlightStage.Diverting;
            if(a.escapeUntil==0)a.escapeUntil=Tick+45*Hz;
            if((Tick+a.id)%10==0)
            {
                int best=int.MaxValue;
                for(int i=0;i<structures.Count;i++)
                {
                    var f=structures[i];
                    if(f.owner!=a.owner || f.kind!=Kind.Hangar || !f.alive || !f.ready || Dist(a,f)>=best)continue;
                    int bay=FreeBay(f,a,true);
                    if(bay<0)continue;
                    best=Dist(a,f);a.fieldId=f.id;a.bay=bay;
                }
                if(a.fieldId>0){a.escapeUntil=0;BeginReturn(a,false);}
            }
            if(a.escapeUntil!=0 && Tick>=a.escapeUntil){Remove(a,true);return;}
            FlyCourse(a,Sine(a.azimuth+a.flightSide),Sine(a.azimuth+8+a.flightSide));
        }

        bool SafeLoiter(int owner,Kind kind,int x,int z,Actor ignore=null)
        {
            if(!RoomAt(kind,x,z,ignore))return false;
            for(int i=0;i<structures.Count;i++)
            {
                var f=structures[i];
                if(f.kind==Kind.Hangar && f.alive && Friend(owner,f.owner) && Dist(x-f.x,z-f.z)<25*U*U)return false;
            }
            return true;
        }

        // A hovering friendly that is waiting over a reserved bay moves under
        // its own power to the nearest clear side. Keep any queued waypoints.
        // Enemy occupation is a real obstruction and cannot be ordered away.
        void ClearApproach(Actor a,Actor field,int x,int z)
        {
            DivertHover(field,Blocker(a,x,z,a.bodyRadius+12,true),false);
        }
        void DivertHover(Actor field,Actor b,bool congested)
        {
            if(b==null || !Friend(b.owner,field.owner) || AirOps.FixedWing(b.kind))return;
            if(b.order.op!=Op.None && b.order.op!=Op.Hold && b.order.op!=Op.Stop &&
                (b.order.op!=Op.Move || (b.stuck<8 && Dist(b.order.x-field.x,b.order.z-field.z)>Dist(4*U,0))))return;
            int radius=congested?9:6;
            int h=Dist(b.x-field.x,b.z-field.z)<Half*Half?(field.cx<width/2?8:24):AimHeading(b.x-field.x,b.z-field.z);
            for(int i=0;i<32;i++)
            {
                int yaw=(h+((i+1)/2)*((i&1)==0?1:-1))&31;
                int tx=field.x+Sine(yaw)*radius*U/1024,tz=field.z+Sine(yaw+8)*radius*U/1024;
                if(!SafeLoiter(b.owner,b.kind,tx,tz,b) || !OpenFlight(b,b.x,b.z,tx,tz))continue;
                CapVelocity(tx-b.x,tz-b.z,AirSpeed(b),out int firstX,out int firstZ);
                if(!RoomAt(b.kind,b.x+firstX,b.z+firstZ,b))continue;
                Execute(b,new Order{op=Op.Move,x=tx,z=tz});
                return;
            }
        }

        // A helicopter one lane away can close a narrow triangle between
        // two parked wings. Free the outermost idle obstructions too. Only
        // scan this small disk on a missed approach, at most twice a second.
        void UnblockCircuit(Actor field)
        {
            int l=Math.Max(0,field.cx-8),r=Math.Min(width-1,field.cx+8);
            for(int z=Math.Max(0,field.cz-8);z<=Math.Min(Map.height-1,field.cz+8);z++)
            for(int x=l;x<=r;x++)
            for(var b=bodies[z*width+x];b!=null;b=b.bodyNext)
            {
                if(!b.alive || b.kind!=Kind.Rotor && b.kind!=Kind.Jetpack)continue;
                if(Dist(b,field)<81*U*U)
                    DivertHover(field,b,true);
            }
        }
        bool OpenFlight(Actor a,int x,int z,int tx,int tz)
        {
            int dx=tx-x,dz=tz-z;
            int steps=Math.Max(Math.Abs(dx),Math.Abs(dz))/Half+1;
            for(int j=steps;j>0;--j)
                if(!RoomAt(a.kind,x+dx*j/steps,z+dz*j/steps,a))return false;
            return true;
        }

        // Only if the final turn repeatedly misses its bay. Search in reverse
        // from that bay on a local half-tile grid. The two scratch arrays are
        // shared by all approaches in this room, never by different matches.
        const int FixExtent=24, FixWidth=FixExtent*2+1, FixCells=FixWidth*FixWidth;
        int[] approachQueue, approachFrom;
        void FindApproach(Actor a,int x,int z)
        {
            a.fixUntil=Tick+12;
            a.fixX=x;a.fixZ=z;
            if(!RoomAt(a.kind,x,z,a) || OpenFlight(a,a.x,a.z,x,z))return;
            approachQueue??=new int[FixCells];
            approachFrom??=new int[FixCells];
            Array.Clear(approachFrom,0,FixCells);
            int centre=FixCells/2,count=1;
            approachQueue[0]=centre;
            approachFrom[centre]=-1;
            int X(int k)=>x+(k%FixWidth-FixExtent)*Half;
            int Z(int k)=>z+(k/FixWidth-FixExtent)*Half;
            for(int head=0;head<count;head++)
            {
                int k=approachQueue[head],cx=X(k),cz=Z(k);
                if(Dist(cx-a.x,cz-a.z)<4*U*U && OpenFlight(a,a.x,a.z,cx,cz))
                {
                    int next=approachFrom[k];
                    while(next>=0 && OpenFlight(a,a.x,a.z,X(next),Z(next)))
                    {k=next;next=approachFrom[k];}
                    a.fixX=X(k);a.fixZ=Z(k);a.fixUntil=Tick+23;
                    return;
                }
                for(int i=0;i<8;i++)
                {
                    int h=i*4;
                    int ox=Math.Sign(Sine(h)),oz=Math.Sign(Sine(h+8));
                    if((uint)(k%FixWidth+ox)>=FixWidth || (uint)(k/FixWidth+oz)>=FixWidth)continue;
                    int n=k+oz*FixWidth+ox;
                    if(approachFrom[n]!=0)continue;
                    if(!RoomAt(a.kind,X(n),Z(n),a)){approachFrom[n]=-2;continue;}
                    if(ox*oz!=0 && !RoomAt(a.kind,cx+ox*(Half/2),cz+oz*(Half/2),a))continue;
                    approachFrom[n]=k;
                    approachQueue[count++]=n;
                }
            }
        }

        // Complete a full pass down the diagonal. Even a recall directly
        // above the parking mark has to make an approach before descending.
        bool FinalLeg(Actor a,int x,int z)
        {
            int steps=(a.altitude+62)/63;
            if(steps<=0 || !TryDrive(a,(x-a.x)/steps,(z-a.z)/steps,out _))return false;
            a.flight=FlightStage.Landing;
            a.altitude=Math.Max(0,a.altitude-63);
            if(a.altitude==0)Park(a,true);
            return true;
        }

        void ApproachAirfield(Actor a,Actor field)
        {
            int x=field.x+BayOffset(a),z=field.z+BayOffset(a);
            if(UsesManeuvers && FlyCircuit(a,field,x,z))return;
            int dx=x-a.x,dz=z-a.z,dist=Dist(dx,dz);
            int gx=x-143,gz=z+143;
            if(dist<Dist(11*U,0) && (a.id+Tick)%6==0)
            {
                ClearApproach(a,field,x,z);
                ClearApproach(a,field,gx,gz);
            }
            if(a.flight==FlightStage.Landing && FinalLeg(a,x,z))return;
            if(dist<Dist(10*U,0) && a.approachSince==0)a.approachSince=Tick;
            int age=a.approachSince==0?0:Tick-a.approachSince;
            bool alternate=age>4*Hz;
            if(age>9*Hz && (a.id+Tick)%10==0 && dist<Dist(10*U,0))UnblockCircuit(field);
            bool gate=Dist(gx-a.x,gz-a.z)<49*49;
            if(a.altitude==1000 && (gate || alternate && dist>=86*86 && dist<=207*207) &&
                OpenFlight(a,a.x,a.z,x,z) && FinalLeg(a,x,z))return;
            // On an aborted approach, regain height at a bounded rate. Near
            // other parked aircraft the remaining lane can be narrower than
            // one tile. Hold a visible waypoint until it has been passed.
            a.altitude=Math.Min(1000,a.altitude+75);a.flight=FlightStage.Returning;
            if(alternate && dist>185*185){gx=x;gz=z;}
            dx=gx-a.x;dz=gz-a.z;
            if(age>2*Hz && dist<Dist(12*U,0))
            {
                if(a.fixUntil<=Tick || Dist(a.fixX-a.x,a.fixZ-a.z)<34*34)FindApproach(a,gx,gz);
                int rx=a.fixX-a.x,rz=a.fixZ-a.z;
                CapVelocity(rx,rz,AirSpeed(a),out int vx,out int vz);
                if(TryDrive(a,vx,vz,out _)){a.azimuth=AimHeading(rx,rz);return;}
                a.fixUntil=0;
            }
            if(gate && !RoomAt(a.kind,x,z,a))
                FlyCourse(a,-dz*a.flightSide,dx*a.flightSide);
            else FlyCourse(a,dx,dz,Dist(dx,dz)<Dist(4*U,0));
        }

        void FlySortie(Actor a)
        {
            var field=Get(a.fieldId);
            if(field==null || !field.ready || field.owner!=a.owner || field.kind!=Kind.Hangar)
            {Divert(a);return;}
            if(a.flight==FlightStage.Rearming)
            {
                if(!Powered(a.owner) && Tick%3!=0)return;
                if(--a.service>0)return;
                a.cargo=AirOps.Rounds(a.kind);
                Park(a,false);
            }
            if(a.flight==FlightStage.Ready)
            {
                if(a.order.op==Op.None)return;
                a.flight=FlightStage.Takeoff;a.returnBy=Tick+80*Hz;
            }
            if(a.flight==FlightStage.Takeoff)
            {
                if(UsesManeuvers){Depart(a,field);return;}
                int dx=6+a.altitude/108,dz=-dx;
                if(!TryDrive(a,dx,dz,out _))
                {
                    if(!FlyCourse(a,dx,dz))
                    {
                        if(a.altitude==0)a.flight=FlightStage.Ready;
                        return;
                    }
                }
                a.altitude=Math.Min(1000,a.altitude+63);
                if(a.altitude==1000)a.flight=FlightStage.Sortie;
                return;
            }
            if(a.flight==FlightStage.Returning || a.flight==FlightStage.Landing)
            {ApproachAirfield(a,field);return;}
            if(a.cargo==0 || Tick>=a.returnBy || a.order.op==Op.None)
            {
                BeginReturn(a,a.order.op!=Op.Patrol && a.order.op!=Op.Follow);
                if(UsesManeuvers && a.cargo==0 && a.lastAction==Tick-1) a.runUntil=Tick+Math.Max(8,3*U/AirSpeed(a));
                ApproachAirfield(a,field);return;
            }
            ref Order order=ref a.order;
            if(a.runUntil>Tick)
            {
                FlyCourse(a,Sine(a.azimuth),Sine(a.azimuth+8));
                return;
            }
            if(UsesManeuvers && order.op==Op.ForceFire){ForcedSortie(a);return;}
            Actor victim=null;
            if(order.op==Op.Attack)
            {
                victim=Get(order.target);
                if(!HostileContact(a,victim))
                {
                    order.op=Op.AttackMove;order.target=0;victim=null;a.victim=0;
                }
            }
            else if(order.op==Op.Follow)
            {
                var friend=Get(order.target);
                if(friend==null || !Friend(a.owner,friend.owner))NextOrder(a);
                else {order.x=friend.x;order.z=friend.z;}
            }
            if(order.op!=Op.Move && victim==null)
            {
                var old=Get(a.victim);
                if(HostileContact(a,old) && Dist(a,old)<Dist((a.d.sight+1)*U,0))victim=old;
                else if((Tick+a.id)%4==0)victim=Scan(a,a.d.sight*U,false);
            }
            a.victim=victim?.id??0;
            int x=Clamp(order.x+order.slotX,0,(width-1)*U),z=Clamp(order.z+order.slotZ,0,(Map.height-1)*U);
            if(victim!=null)
            {
                x=victim.x; z=victim.z;
                if(order.op==Op.Attack){order.x=x;order.z=z;}
                bool bomber=a.kind==Kind.Tempest;
                int reach=(bomber?2*U:a.d.reach)+victim.d.size/2*U;
                int dx=x-a.x,dz=z-a.z;
                int toward=dx*Sine(a.azimuth)+dz*Sine(a.azimuth+8);
                if(a.cooldown<=Tick && Dist(dx,dz)<=reach*reach && (toward>=0 || Dist(dx,dz)<=Half*Half))
                {
                    RecordContact(a,victim);
                    a.lastAction=Tick;a.cooldown=Tick+(bomber?20:8);
                    a.cargo--;
                    int shot=Catalog.Impact(a.d,victim.d);
                    Strike(a,victim,bomber?shot*3:a.kind==Kind.Wisp?shot*2:shot*3/2);
                    if(bomber)BombArea(a,victim);
                    // Complete the pass with forward momentum. An aircraft
                    // carrying more ordnance must turn back for the next run.
                    if(a.cargo==0 || Dist(dx,dz)<U*U)a.runUntil=Tick+10;
                }
            }
            else if(Dist(x-a.x,z-a.z)<=Dist(2*U,0))
            {
                if(UsesManeuvers && order.op==Op.Patrol)AdvancePatrol(a,true);
                else if(order.op==Op.Patrol && a.orderCount==0)
                {
                    int tx=order.x,tz=order.z;
                    order.x=order.fromX;order.z=order.fromZ;order.fromX=tx;order.fromZ=tz;
                }
                else if(order.op!=Op.Follow || a.orderCount>0)
                {
                    NextOrder(a);
                    if(a.order.op==Op.None)BeginReturn(a,false);
                }
            }
            FlyCourse(a,x-a.x,z-a.z);
        }

        bool HostileContact(Actor a,Actor b)=>b!=null && b.alive && b.owner>=0 && !Friend(a.owner,b.owner) &&
            Visible(a.owner,b) && CanEngage(a,b);
        void BombArea(Actor a,Actor victim)
        {
            for(int z=Math.Max(0,victim.cz-3);z<=Math.Min(Map.height-1,victim.cz+3);z++)
            for(int x=Math.Max(0,victim.cx-3);x<=Math.Min(width-1,victim.cx+3);x++)
            for(int i=grid[z*width+x];i!=0;i=byId[i].next)
            {
                var t=byId[i];
                if(t!=victim && t.alive && t.owner>=0 && !AirborneTarget(t) && !Friend(a.owner,t.owner) &&
                   Dist(t,victim)<=Dist(2*U,0))Strike(a,t,a.d.damage,splash:true);
            }
        }

        // The pack is a flying rifle team, not a passenger. Fire and steering
        // are independent, including while executing an ordinary move order.
        void FlyInfantry(Actor a)
        {
            if(!UsesFrontline && a.service>0 && --a.service==0)a.cargo=AirOps.Rounds(a.kind);
            if(UsesManeuvers && a.order.op==Op.ForceFire){ForceAtPoint(a);return;}
            ref Order o=ref a.order;
            Actor b=Get(o.op==Op.Attack?o.target:a.victim);
            if(!HostileContact(a,b))
            {
                if(o.op==Op.Attack){o.op=Op.AttackMove;o.target=0;}
                b=null;
            }
            if(b!=null && o.op!=Op.Attack && Dist(a,b)>Dist(a.d.reach+2*U,0))b=null;
            if(b==null && (a.id+Tick)%4==0)b=Scan(a,a.d.reach,false);
            a.victim=b?.id??0;
            bool advance=true;
            if(b!=null)
            {
                // Rifle teams must close across the external apron rather
                // than exploiting the command building's large footprint.
                int reach=a.d.reach+b.d.size/2*U-(b.d.building?Half:0);
                if(o.op==Op.Attack){o.x=b.x;o.z=b.z;}
                if(Dist(a,b)<=reach*reach)
                {
                    if((UsesFrontline || a.cargo>0) && a.cooldown<=Tick)
                    {
                        a.cooldown=Tick+a.d.cooldown;a.lastAction=Tick;
                        RecordContact(a,b);Strike(a,b,Catalog.Impact(a.d,b.d));
                        if(!UsesFrontline && --a.cargo==0)a.service=AirOps.ReloadTicks(a.kind);
                    }
                    if(o.op==Op.Attack || o.op==Op.AttackMove || o.op==Op.Patrol)advance=false;
                }
                else if(o.op==Op.Attack)
                {
                    Travel(a,b.x,b.z,reach);advance=false;
                }
            }
            if(advance)Advance(a);
        }
    }
}
