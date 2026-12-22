using UnityEngine;
using Tide.Sim;
namespace Tide.Client
{
    // Values here are authored in sRGB, including model vertex paint. A model's alpha is its paint channel.
    public static class Palette
    {
        public static Color C(uint rgb, float a = 1f) =>
            new Color((rgb >> 16 & 255)/255f, (rgb >> 8 & 255)/255f, (rgb & 255)/255f, a);
        public static Color Fade(Color color,float a) { color.a=a; return color; }
        public static Color Ink => C(0x081722);
        public static Color Navy => C(0x102534);
        public static Color Deck => C(0x183646);
        public static Color Steel => C(0x284A5A);
        public static Color Line => C(0x426372);
        public static Color Text => C(0xF3F6ED);
        public static Color Muted => C(0xA8C3CA);
        public static Color Mint => C(0x5CE6D6);
        public static Color Amber => C(0xFFBC54);
        public static Color Orange => C(0xE67239);
        public static Color Danger => C(0xFF7C69);
        public static Color Ok => C(0x93E99E);
        public static Color Dark => C(0x02121C,.76f);
        public static Color Clear => C(0,0);
        public static Color White => C(0xffffff);
        // Mesh paint flags for Ceramic.shader. Vertex colors use this
        // channel for their finish. UI colors are independent.
        public const float RubberFinish=.929f, SteelFinish=.955f, GlazingFinish=.98f;
        public static Color Ceramic => C(0xE1E8DF);
        public static Color Seam => C(0x263B48,RubberFinish);
        public static Color Rail => C(0x698391,SteelFinish);
        public static Color Glass => C(0x154353,GlazingFinish);
        public static Color Sun => C(0xFFE3BC);
        public static Color Shadow => C(0x102D3B);
        public static Color TeamPaint => C(0xFFFFFF,.5f);
        public static Color Window => C(0x62FBF4,0);
        public static Color Lamp => C(0xFFBC54,0);
        public static Color LineTint(int owner,int mine,bool accessible)=>
            owner<0?C(0xDFE5DD):owner==mine?(accessible?C(0x62C9FF):Mint):(accessible?C(0xFFAC48):Danger);
        public static Color Team(int seat,int self,PlayerState[] players,bool accessible=false)
        {
            if(seat<0) return Amber;
            if(seat==self) return accessible ? C(0x4CB8FF) : C(0x05BCC5);
            if(self>=0 && players[seat].team==players[self].team)
                return accessible ? C(0x86F3C5) : C(0x75CC53);
            if(accessible) return C(0xFF9F41);
            if(players.Length<=2) return C(0xF24E38);
            return (seat%8) switch
            {
                0=> C(0xFF8053), 1=> C(0xF44E39), 2=> C(0xA687FF), 3=> C(0xFFBC27),
                4=> C(0xFE6BB1), 5=> C(0x4267FA), 6=> C(0xDD8041), _=> C(0xAD5ED4)
            };
        }
        public static Color Terrain(TerrainKind t,bool tide) => t switch
        {
            TerrainKind.Cliff => C(0x4C5655), TerrainKind.Water => C(0x105368),
            TerrainKind.Tide => tide?C(0xD3B575):C(0x2189A3), TerrainKind.Bridge => C(0xb9cbbe),
            _=> C(0x938D75)
        };
        public static string TimeLabel(int tick) => (tick/1200).ToString("00")+":"+(tick/20%60).ToString("00");
    }
}
