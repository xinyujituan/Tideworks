// Flight control in fixed point. A runway is parallel to (+X,-Z), heading
// 12 on the 32-sector compass. Position and height come from the room, so
// replay, reconnect and a player watching at 30 fps see the same manoeuvre.
using System;

namespace Tide.Sim
{
    public sealed partial class World
    {
        const int RunwayBearing=12, ClimbTicks=32, RollTicks=6, FlareTicks=6, DescentTicks=34;
        static int Rise(int i,int n)
        {
            if(i<=0)return 0;
            if(i>=n)return 1000;
            // Smooth velocity at rotation, cruise acquisition and touchdown.
            return (i*i*(3*n-2*i)*1000+n*n*n/2)/(n*n*n);
        }
        static int RollDistance(int remaining)
        {
            // The last 12 ticks brake into the stand, never stepping backwards.
            return remaining<=12?remaining*(remaining+4):remaining*28-144;
        }
        static int FractionStep(int d,int part,int total)
            =>Math.Sign(d)*((Math.Abs(d)*part+total/2)/total);

        void Depart(Actor a,Actor field)
        {
            int t=Tick-a.returnBy+80*Hz+1;
            int thrust=AirSpeed(a)*724/1024;
            int v=2+(thrust-2)*Math.Min(t-1,15)/15;
            if(!TryDrive(a,v,-v,out var obstruction))
            {
                if(t==1)
                {
                    // Hold short with the tyres on the deck. A blocked lane
                    // must not launch the plane sideways into the other stand.
                    if((Tick+a.id)%6==0)DivertHover(field,obstruction,false);
                    Park(a,false);return;
                }
                FlyCourse(a,v,-v);
            }
            else a.azimuth=RunwayBearing;
            a.altitude=Rise(t-RollTicks,ClimbTicks-RollTicks);
            if(t>=ClimbTicks)a.flight=FlightStage.Sortie;
        }

        bool RollIn(Actor a,int x,int z)
        {
            int ticks=a.runUntil-Tick+1;
            int weight=RollDistance(ticks),step=weight-RollDistance(ticks-1);
            int dx=FractionStep(x-a.x,step,weight),dz=FractionStep(z-a.z,step,weight);
            if(!TryDrive(a,dx,dz,out _))
            {
                a.flight=FlightStage.Returning;a.runUntil=0;
                return false;
            }
            a.azimuth=RunwayBearing;
            a.flight=FlightStage.Landing;
            a.altitude=Rise(ticks-1-FlareTicks,DescentTicks-FlareTicks);
            if(ticks==1)Park(a,true);
            return true;
        }

        bool FlyCircuit(Actor a,Actor field,int x,int z)
        {
            if(a.flight==FlightStage.Landing)
            {
                if(a.runUntil<Tick)return false;
                if(RollIn(a,x,z))return true;
            }
            // With released stores, cross the target before banking home.
            if(a.runUntil>Tick)
            {
                FlyCourse(a,Sine(a.azimuth),Sine(a.azimuth+8));return true;
            }
            int speed=AirSpeed(a);
            int dx=x-a.x,dz=z-a.z,dist=Dist(dx,dz);
            int gate=Math.Min(Math.Min(x,(Map.height-1)*U-z)-16,speed*724/1024*RollDistance(DescentTicks)/28);
            if(dist<Dist(17*U,0) && a.approachSince==0)a.approachSince=Tick;
            int age=a.approachSince==0?0:Tick-a.approachSince;
            // Edge sites and protracted traffic can lack the room for a
            // normal approach. Retain the short-field controller, its local
            // obstruction search and explicit lane clearance in these cases.
            if(gate<244 || age>9*Hz)return false;
            if(dist<Dist(14*U,0) && (Tick+a.id)%6==0)
            {
                ClearApproach(a,field,x,z);
                ClearApproach(a,field,x-gate,z+gate);
                ClearApproach(a,field,x-gate/2,z+gate/2);
            }
            if(a.altitude<1000)
            {
                a.altitude=Math.Min(1000,a.altitude+55);
                FlyCourse(a,U,-U);
                return true;
            }
            // Track a point well upstream first, then join the centreline
            // tangentially. Never begin descent while flying away from home.
            int along=(dx-dz)/2,cross=(dx+dz)/2;
            int turn=Math.Abs((a.azimuth-RunwayBearing+48)%32-16);
            int offset=speed*15;
            int clamp=Math.Min(x,(Map.height-1)*U-z)-8;
            int aim=Math.Min(clamp,gate+offset);
            if(along>=gate-4*speed && along<=gate+speed && Math.Abs(cross)<=34 && turn<=2 &&
                OpenFlight(a,a.x,a.z,x,z))
            {
                a.runUntil=Tick+DescentTicks-1;
                if(RollIn(a,x,z))return true;
            }
            int begin=Math.Min(aim-speed,gate+speed*7);
            if(along>=begin && Math.Abs(cross)<offset ||
                along>=gate-4*speed && turn<=5 && Math.Abs(cross)<speed*8)
                aim=Math.Max(0,along-speed*4);
            JoinCircuit(a,dx-aim,dz+aim,speed);
            return true;
        }

        // Avoid occupied airspace ahead of the nose, before a rotor or a
        // second incoming wing forces a last-second reversal. Only sample
        // local air buckets. The usual clear approach costs one lookahead.
        void JoinCircuit(Actor a,int dx,int dz,int speed)
        {
            // Once a tight turn has begun, follow its arc for three ticks.
            // A moving obstruction must not flip the bank on every sample.
            if(a.avoidUntil>Tick)
            {
                int yaw=(a.azimuth+a.avoidSide)&31;
                int thrust=speed*2/3;
                if(TryDrive(a,Sine(yaw)*thrust/1024,Sine(yaw+8)*thrust/1024,out _))
                {a.azimuth=yaw;return;}
                a.avoidUntil=0;
            }
            int turn=(AimHeading(dx,dz)-a.azimuth+48)%32-16;
            int heading=(a.azimuth+Math.Sign(turn))&31;
            int step=speed*6;
            if(!RoomAt(a.kind,a.x+Sine(heading)*step/1024,a.z+Sine(heading+8)*step/1024,a))
            {
                int side=a.flightSide==0?1:a.flightSide;
                // Bank toward the nearest clear tangent, at most two
                // compass sectors per step. The final move still goes
                // through TryDrive, including when both lanes are blocked.
                for(int i=1;i<=12;i++)
                {
                    int delta=side*((i+1)/2)*((i&1)==0?1:-1);
                    int probe=heading+delta;
                    if(!RoomAt(a.kind,a.x+Sine(probe)*step/1024,a.z+Sine(probe+8)*step/1024,a))continue;
                    int yaw=(a.azimuth+Clamp(delta+Math.Sign(turn),-2,2))&31;
                    int thrust=i>6?speed*2/3:speed;
                    if(!TryDrive(a,Sine(yaw)*thrust/1024,Sine(yaw+8)*thrust/1024,out _))continue;
                    a.azimuth=yaw;a.flightSide=Math.Sign(delta);
                    if(i>6){a.avoidUntil=Tick+4;a.avoidSide=2*a.flightSide;}
                    return;
                }
            }
            FlyCourse(a,dx,dz);
        }
    }
}
