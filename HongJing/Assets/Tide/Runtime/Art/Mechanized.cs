using Tide.Sim;
using UnityEngine;
using V=UnityEngine.Vector3;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class FleetRenderer
    {
        // Same pivots as FleetAssembly. Each part and detail level has a unique
        // batch key. All infantry in transport are absent from the world view.
        Mesh[] armoredSupport;
        const int BusBody=0,BusGun=1,KitBody=2,KitGun=3,KitScout=4,KitGuard=5,KitTech=6,KitSAM=7;
        const int Flats=8,Gate=33;
        void FitSupport()
        {
            string[] models={"ArcCarrier_Body","ArcCarrier_Gun","ArcModular_Body",
                FleetAssembly.Head(Kind.None),FleetAssembly.Head(Kind.Scout),FleetAssembly.Head(Kind.Guard),
                FleetAssembly.Head(Kind.Engineer),FleetAssembly.Head(Kind.Missile),"ArcHouseA","ArcHouseB","ArcHouseC"};
            var list=new string[Gate+2];
            for(int i=0;i<models.Length;++i)
                for(int k=0;k<3;++k)list[3*i+k]=models[i]+reductions[k];
            list[Gate]="ArcCarrier_Gate";
            list[Gate+1]="ArcCarrier_Gate_M";
            armoredSupport=MotorAssets(list);
        }

        static bool CrewVehicle(Kind kind)=>kind==Kind.Carrier||kind==Kind.Modular;
        static bool RepairTool(EntityState e)=>e.kind==Kind.Mender||e.kind==Kind.Engineer||e.kind==Kind.Medic||
            e.module==Kind.Engineer||e.module==Kind.Medic;
        static int RoofKit(Kind crew)=>crew switch{
            Kind.Scout=>KitScout,Kind.Guard=>KitGuard,Kind.Engineer or Kind.Medic=>KitTech,Kind.Missile=>KitSAM,_=>KitGun};
        internal static int BlockAt(float x,float z)=>((int)x/4+2*((int)z/5))%3;
        static int Block(EntityState e)=>BlockAt(e.x,e.z);
        static float RoofMarker(int type)=>type==0?2.434f:type==1?2.684f:2.135f;

        // Surveyed external glazing, in model metres, clockwise from north.
        static readonly V[] Embrasures={
            new(.34f,6.94f,6.13f),new(6.52f,6.94f,-.73f),new(.34f,6.94f,-5.51f),new(-6.52f,6.94f,-.73f),
            new(1.73f,8.96f,6.63f),new(7.52f,8.96f,.71f),new(3.82f,8.96f,-6.01f),new(-5.90f,8.96f,-.86f),
            new(.34f,4.73f,5.64f),new(7.09f,4.73f,-.61f),new(.34f,4.73f,-5.02f),new(-7.09f,4.73f,-.61f)
        };
        static V Window(EntityState e,V origin,V direction)
        {
            int face=Mathf.Abs(direction.z)>Mathf.Abs(direction.x)?direction.z>0?0:2:direction.x>0?1:3;
            return origin+Embrasures[4*Block(e)+face]/6;
        }
        void SupportPiece(int part,int coat,V p,Quaternion q,V s,bool shadows=true,Loss role=Loss.None) =>
            Coated(armoredSupport[part],13000+part,coat,p,q,s,shadows,role);

        void StreetBlock(EntityState e,V pos,int team,bool far,float pixel,int self,Snapshot snap)
        {
            int t=Block(e),lod=rig.Size>15.2f?2:far||rig.Size>9?1:0;
            SupportPiece(3*(Flats+t)+lod,team,pos,Quaternion.identity,V.one);
            if(HideSignals)return;
            bool empty=e.owner<0, mine=e.owner==self;
            var shade=empty?C(0xf6d393):Team(e.owner,self,snap.players,Accessible);
            var up=camera.transform.up*pixel;
            var right=camera.transform.right*pixel;
            float zoom=Mathf.Clamp(Screen.height/725f,.98f,1.78f);
            V pin=pos+V.up*RoofMarker(t)+up*((empty?17:22)*zoom)+camera.transform.up*.383f;
            if(empty)zoom*=1.359f;
            V x=right*zoom,z=up*zoom;
            // A hollow doorway for a block that is still vacant. Claimed
            // blocks fly a pennant. Only the local seat gets the four dots.
            if(empty)
            {
                V a=pin-5*x-3*z,b=pin-5*x+4*z,c=pin+5*x+4*z,d=pin+5*x-3*z;
                markers.ScreenBeam(pin-6*x,pin+6*x,pixel*zoom*11.5f,Ink);
                markers.ScreenBeam(pin-4*x-5*z,pin-8*z,pixel*zoom*1.8f,shade);
                markers.ScreenBeam(pin+4*x-5*z,pin-8*z,pixel*zoom*1.8f,shade);
                for(int pass=0;pass<2;pass++)
                {
                    var tint=pass==0?Ink:shade;
                    float stroke=pixel*zoom*(pass==0?4.7f:2.1f);
                    markers.ScreenBeam(a,b,stroke,tint);markers.ScreenBeam(b,c,stroke,tint);
                    markers.ScreenBeam(c,d,stroke,tint);
                    markers.ScreenBeam(pin-2*z,pin+2*z,stroke,tint);
                }
            }
            else
            {
                V a=pin-6*x;
                markers.ScreenBeam(a-7*z,a+7*z,pixel*3.2f*zoom,Ink);
                markers.ScreenBeam(a-7*z,a+7*z,pixel*1.4f*zoom,Text);
                markers.ScreenBeam(a+3*z,pin+6*x+3*z,pixel*9*zoom,Ink);
                markers.ScreenBeam(a+3*z,pin+6*x+3*z,pixel*6.3f*zoom,shade);
            }
            if(mine)CrewLights(e,pin-5*z,pixel,zoom);
        }

        void CrewLights(EntityState e,V p,float pixel,float zoom)
        {
            int n=CombinedArms.Count(e.manifest);
            if(n==0)return;
            V dx=camera.transform.right*pixel*zoom;
            markers.ScreenBeam(p-dx*(2.5f*n),p+dx*(2.5f*n),pixel*5.4f*zoom,Ink);
            for(int i=0;i<n;i++)
            {
                V q=p+dx*((i+.5f-n*.5f)*5);
                Kind k=CombinedArms.Passenger(e.manifest,i);
                markers.ScreenBeam(q-1.45f*dx,q+1.45f*dx,pixel*3.1f*zoom,
                    k==Kind.Engineer||k==Kind.Medic?Ok:k==Kind.Missile?Amber:k==Kind.Scout?Text:Mint);
            }
        }

        void PersonnelVehicle(ref Pose p,EntityState e,V pos,Quaternion facing,int team,
            float alpha,float pixel,bool far,int tick,int count,bool own)
        {
            int lod=rig.Size>16||pixel>.033f||count>750?2:far||rig.Size>6.5f||pixel>.016f||count>230?1:0;
            float size=VehicleScale,unit=size/6;
            V scale=V.one*size;
            var bearing=Quaternion.Euler(0,Mathf.LerpAngle(p.heading,p.toHeading,alpha),0);
            bool bus=e.kind==Kind.Carrier;
            var mount=pos+facing*(FieldKit3D.Ring(e.kind)*unit);
            if(e.module==Kind.Scout)bearing=facing*Quaternion.Euler(0,Mathf.Sin((tick+alpha+e.id)*.051f)*59,0);
            FieldPart(e.kind,"Hull",lod,team,pos,facing,scale,travel:Mathf.LerpUnclamped(p.odo0,p.odo,alpha)*6/size);
            EmptyRing(mount,facing,size*.66f);
            if(bus||e.module==Kind.None)FieldPart(e.kind,"Mount",lod,team,mount,bearing,scale,Loss.Weapon);
            else SupportPiece(RoofKit(e.module)*3+lod,team,mount,bearing,scale,role:Loss.Weapon);
            if(!HideSignals&&own&&e.manifest!=0)
                CrewLights(e,pos+V.up*1.103f,pixel,Mathf.Clamp(Screen.height/736f,.83f,1.5f));
            if(!bus)return;
            float phase=Mathf.Clamp01((tick+alpha-p.transfer)/19f);
            float angle=p.transfer<=0?0:-104*Mathf.SmoothStep(0,1,Mathf.Min(1,Mathf.Min(phase,1-phase)*3.3f));
            // A sliding hinge under the rear deck preserves the complete
            // 104-degree stroke. Past 90 degrees the inside lip leads.
            float slide=0;
            if(angle<0)
            {
                float sin=Mathf.Sin(-angle*Mathf.Deg2Rad),cos=Mathf.Cos(angle*Mathf.Deg2Rad);
                float lip=cos>=0?(lod==0?.251f:.168f):(lod==0?-.122f:-.074f);
                slide=RearSlide(size,.908f,3.88f+1.356f*sin+lip*cos);
            }
            FieldPart(e.kind,"Gate",lod,team,pos+facing*((FieldKit3D.Door+V.forward*slide)*unit),
                facing*Quaternion.Euler(angle,0,0),scale,Loss.Panel);
        }
    }
}
