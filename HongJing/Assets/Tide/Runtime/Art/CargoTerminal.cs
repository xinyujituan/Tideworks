using UnityEngine;
using static Tide.Client.Palette;
using V=UnityEngine.Vector3;
namespace Tide.Client
{
    // Harbour infrastructure occupies the otherwise unusable shelf seaward
    // of the marked coastline. It does not change placement or pathfinding.
    internal static partial class HarborWorks
    {
        static readonly Color Marine=C(0x236476),Enamel=C(0xbebeb6),Outrigger=C(0x374654),
            Stained=C(0x706c68),Frost=C(0x759eac),Caution=C(0xee932c),Pilot=C(0x98e4e6,0);
        static void Vessel(Hull h,V at,float r,float roof,int index)
        {
            float x=at.x,z=at.z,y=at.y;
            h.Drum(x,y,z,r*1.085f,.126f,r*1.058f,Outrigger,14);
            h.Drum(x,y+.126f,z,r,roof-.201f,r*.984f,Enamel,16);
            h.Drum(x,y+roof-.075f,z,r*1.028f,.082f,r*1.028f,Alloy,16);
            h.Drum(x,y+roof+.007f,z,r*.991f,r*.21f,r*.823f,WhiteStone,16);
            h.Drum(x,y+roof+r*.208f,z,r*.829f,r*.26f,r*.216f,Enamel,16);
            h.Drum(x,y+roof+r*.46f,z,r*.244f,.071f,r*.245f,Coal,10);
            h.Drum(x,y+roof+r*.51f,z,r*.206f,.053f,r*.19f,Gold,10);
            h.Drum(x,y+roof*.29f,z,r+.016f,roof*.178f,r+.012f,Marine,16);
            h.Drum(x,y+roof*.49f,z,r+.017f,.034f,r+.017f,Alloy,16);
            h.Drum(x,y+.133f,z,r+.034f,.049f,r+.034f,Outrigger,16);
            for(int j=0;j<8;j++)
            {
                float theta=(j+.25f)*Mathf.PI*.25f;
                var normal=new V(Mathf.Cos(theta),0,Mathf.Sin(theta));
                h.Rod(at+normal*r+V.up*.16f,at+normal*r*.99f+V.up*(roof+.019f),.028f,Stained);
                h.Rod(at+normal*r*.961f+V.up*(roof+.026f),
                    at+normal*r*.213f+V.up*(roof+r*.459f),.019f,Alloy);
            }
            for(int n=-1;n<=1;n+=2)
            {
                float side=n*.086f;
                h.Rod(at+new V(side,.03f,r+.092f),at+new V(side,roof+.284f,r+.092f),.023f,Gold);
            }
            for(int j=0;j<roof/.147f+1;j++)
                h.Rod(at+new V(-.085f,.155f+j*.147f,r+.093f),at+new V(.085f,.155f+j*.147f,r+.093f),.022f,Alloy);
            var a=at+new V(-r*.31f,roof+r*.424f,0);
            h.Tube(a-V.up*.154f,a+V.up*.161f,.056f,Alloy,7);
            h.Tube(a+V.up*.16f,a+V.up*.192f,.084f,index%2==0?Caution:Lamp,7);
        }
        static void Crane(Hull h,int side)
        {
            // The crane travels along the water-side rail. Only its elevated jib
            // projects beyond the quay. The suspended service cage stays off the road.
            V P(float x,float y,float z)=>new V(x*side,y,z);
            var foot=P(4.917f,.38f,-1.582f);
            h.Drum(foot.x,.286f,foot.z,.817f,.153f,.804f,Coal,14);
            h.Drum(foot.x,.438f,foot.z,.805f,.096f,.788f,Gold,14);
            h.Drum(foot.x,.534f,foot.z,.646f,.117f,.623f,Outrigger,12);
            for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
            {
                V a=P(4.917f+i*.503f,.613f,-1.582f+j*.505f);
                V b=P(4.917f+i*.309f,1.763f,-1.582f+j*.312f);
                h.Rod(a,b,.145f,Marine,.843f);
                h.Rod(a,P(4.917f-i*.303f,1.77f,-1.582f+j*.303f),.063f,Outrigger);
                h.Rod(a,P(4.917f+i*.303f,1.77f,-1.582f-j*.303f),.052f,Alloy);
                h.Tube(a,a+V.up*.123f,.126f,Outrigger,8);
            }
            h.Drum(foot.x,1.693f,foot.z,.584f,.18f,.62f,Marine,12);
            h.Plated(foot.x,1.873f,foot.z,1.806f,.184f,1.614f,Outrigger,.044f,.976f,.132f);
            h.Plated(4.519f*side,2.057f,-2.061f,.858f,.571f,.683f,Marine,.043f,.93f,.164f);
            h.Plated(4.438f*side,2.057f,-1.246f,.872f,.673f,.898f,Enamel,.052f,.83f,.157f);
            h.Pod(4.438f*side,2.351f,-1.181f,.833f,.195f,.844f,Coal,.986f);
            h.Pod(4.438f*side,2.37f,-.754f,.568f,.093f,.029f,Pilot);
            for(int j=0;j<3;j++)h.Pod(4.026f*side,2.369f,-1.33f+j*.187f,.067f,.129f,.153f,Pilot,.968f);
            h.Fence(P(4.026f,2.069f,-.811f),P(5.783f,2.069f,-.811f),.291f,Gold,.022f);
            h.Fence(P(4.026f,2.069f,-.811f),P(4.026f,2.069f,-2.3f),.258f,Gold,.021f);
            h.Rod(P(4.73f,2.02f,-2.168f),P(4.662f,2.085f,-2.923f),.324f,Alloy);
            h.Pod(4.699f*side,1.86f,-2.87f,.954f,.53f,.477f,Outrigger);
            for(int j=-1;j<=1;j+=2)
            {
                V offset=P(.195f*j,0,-.056f*j);
                var root=P(5.173f,2.188f,-1.255f)+offset;
                var end=P(6.181f,3.368f,1.973f)+offset*.596f;
                h.Gantry(root,end,.31f,.089f,Marine);
                h.Rod(root+V.up*.347f,end+V.up*.343f,.039f,Caution);
                h.Rod(root-V.up*.066f,end-V.up*.066f,.04f,Outrigger);
                var peak=P(4.973f,3.482f,-1.865f)+offset*.91f;
                h.Rod(P(4.703f,2.158f,-2.94f)+offset,peak,.073f,Alloy);
                h.Rod(root,peak,.063f,Outrigger);
                h.Rod(peak,end+V.up*.26f,.024f,Coal);
                var hoist=P(5.325f,2.413f,-.839f)+offset;
                h.Rod(hoist,P(5.264f,1.373f,-.839f)+offset*.71f,.018f,Coal);
                h.Tube(end-V.up*.11f,end-V.up*.419f,.014f,Outrigger,6);
            }
            h.Pod(6.181f*side,3.339f,1.958f,.372f,.358f,.279f,Marine);
            h.Drum(6.181f*side,3.696f,1.959f,.053f,.094f,.044f,Lamp,7);
            h.Pod(6.181f*side,2.906f,1.958f,.347f,.127f,.116f,Gold);
            for(int j=-2;j<3;j++)
            {
                V v=P(5.821f+j*.136f,2.978f+.142f*j,.782f+j*.426f);
                h.Rod(v-P(.148f,0,-.05f),v+P(.148f,0,-.05f),.067f,Alloy);
            }
            h.Pod(5.327f*side,1.094f,-.837f,.736f,.364f,.438f,C(0xb76a20),.992f,.06f);
            for(int j=-3;j<=3;j++)h.Pod((5.327f+.095f*j)*side,1.105f,-.837f,.036f,.321f,.469f,Gold);
            h.Pod(5.327f*side,1.454f,-.837f,.742f,.048f,.475f,Alloy);
        }
        public static void Terminal(Hull h,int yaw)
        {
            h.Rotation=Quaternion.Euler(0,yaw,0);
            h.Far=false;
            int s=yaw==90?-1:1;
            h.Pod(4.989f*s,-.129f,-2.74f,6.932f,.355f,4.322f,Outrigger,.993f,.092f);
            h.Pod(4.985f*s,.221f,-2.742f,6.891f,.072f,4.25f,Stained,.996f,.087f);
            h.Pod(4.945f*s,.289f,-.723f,6.582f,.041f,.084f,WhiteStone);
            for(int k=0;k<15;k++)
            {
                float x=s*(1.743f+.451f*k);
                h.Pod(x,.047f,-4.884f,.217f,.239f,.114f,k%3==0?Gold:Coal);
                if(k%4==3)h.Drum(x,.29f,-.792f,.092f,.132f,.057f,Lamp,8);
            }
            Vessel(h,new V(2.617f*s,.31f,-2.596f),.96f,1.718f,0);
            Vessel(h,new V(3.978f*s,.314f,-4.02f),.891f,1.904f,1);
            Vessel(h,new V(5.927f*s,.31f,-3.68f),.947f,1.743f,0);
            Vessel(h,new V(7.716f*s,.317f,-3.492f),.771f,1.227f,1);
            V Point(float x,float y,float z)=>new V(x*s,y,z);
            for(int j=0;j<2;j++)
            {
                float z=-1.126f+j*.207f,y=.778f+j*.199f;
                h.Pipe(Point(1.767f,y,z),Point(4.097f,y,z),.08f,j==0?Stained:WhiteStone);
                h.Pipe(Point(1.767f,y,z),Point(1.767f,.301f,z),.084f,Alloy);
                h.Pipe(Point(4.097f,y,z),Point(4.097f,.301f,z),.083f,Alloy);
                h.Pipe(Point(2.46f+j*.421f,y,z),Point(2.46f+j*.421f,y,-1.827f),.069f,Alloy);
                V corner=Point(3.617f,2.27f+j*.043f,-2.476f+j*.36f);
                h.Pipe(corner,corner-V.up*1.87f,.079f,Outrigger);
                h.Pipe(corner,corner+V.right*s*.98f,.093f,j==0?Alloy:Gold);
                h.Pipe(corner+V.right*s*.98f,Point(4.597f,2.27f+j*.043f,-3.527f),.089f,Alloy);
                V spout=Point(3.786f+j*.384f,.313f,-3.103f);
                h.Drum(spout.x,spout.y,spout.z,.133f,2.468f,.101f,Coal,8);
                h.Drum(spout.x,2.783f,spout.z,.11f,.426f,.081f,WhiteStone,8);
                h.Drum(spout.x,3.121f,spout.z,.108f,.086f,.108f,Caution,8);
                h.Drum(spout.x,3.215f,spout.z,.12f,.096f,.111f,Outrigger,8);
            }
            for(int j=0;j<5;j++)
            {
                var p=Point(1.978f+.486f*j,.301f,-1.087f);
                h.Rod(p,p+V.up*.627f,.088f,Marine);
                h.Rod(p+V.up*.476f-V.forward*.251f,p+V.up*.476f+V.forward*.252f,.046f,Coal);
            }
            h.Plated(7.103f*s,.314f,-1.749f,2.325f,.877f,1.561f,Marine,.077f,.91f,.177f);
            h.Plated(7.103f*s,1.19f,-1.749f,2.18f,.188f,1.423f,Alloy,.04f,.915f,.14f);
            h.Pod(7.103f*s,.735f,-.982f,2.179f,.226f,.146f,Outrigger);
            for(int i=0;i<7;i++)h.Pod((6.213f+i*.302f)*s,.786f,-.905f,.231f,.095f,.063f,Pilot);
            h.Pod(7.228f*s,1.378f,-1.807f,1.513f,.077f,.996f,Coal);
            for(int j=0;j<7;j++)h.Pod(7.228f*s,1.454f,-2.213f+.138f*j,1.419f,.047f,.064f,Enamel);
            // A deck link to the quay and folded bollards, set back from the playable cells.
            h.Pod(3.342f*s,-.021f,-.431f,1.754f,.252f,.967f,Outrigger,.987f,.085f);
            h.Pod(3.342f*s,.228f,-.431f,1.693f,.067f,.961f,Stained,.979f,.062f);
            for(int j=-1;j<=1;j+=2)
            {
                float u=(3.342f+.812f*j)*s;
                h.Fence(new V(u,.293f,-.813f),new V(u,.293f,-.025f),.324f,Rust,.028f);
                h.Drum(u,.296f,-.171f,.079f,.201f,.088f,Coal,8);
                h.Drum(u,.497f,-.171f,.092f,.057f,.084f,Gold,8);
            }
            for(int j=0;j<5;j++)h.Pod(3.342f*s,.291f,-.73f+j*.147f,1.433f,.014f,.049f,Alloy);
            // Keep the boom below the resource strip at the normal starting lens.
            V previous=h.Center;
            h.Center+=h.Rotation*new V(-1.311f*s,0,.546f);
            Crane(h,s);
            h.Center=previous;
            h.Far=true;h.Rotation=Quaternion.identity;
        }
    }
}
