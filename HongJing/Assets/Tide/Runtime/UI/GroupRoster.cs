using System;
using System.Collections.Generic;
using Tide.Sim;

namespace Tide.Client
{
    // Reserve the key and total first. Move +N below the second portrait
    // only when the top line would otherwise lose a digit.
    internal readonly struct GroupTile
    {
        internal readonly float digits,extraX,extraY,extraWidth,portrait;
        internal GroupTile(float width,int total,int types)
        {
            digits=total>=100?28:total>=10?19:11;
            extraWidth=types>=12?24:17;
            float room=width-digits-17;
            bool below=room<extraWidth;
            extraX=below?width-extraWidth:15+(room-extraWidth)*.5f;
            extraY=below?32:1;
            portrait=types>1?Math.Min(34,width*.55f):Math.Min(40,width-2);
        }
    }

    // Member IDs are already unique. Resolve them against the filtered view,
    // including after a restore or a same-size replacement of the group.
    internal sealed class GroupRoster
    {
        readonly int[] counts=new int[Catalog.KindCount];
        readonly int[] next=new int[Catalog.KindCount];
        readonly Kind[] order=new Kind[Catalog.Units.Length];
        public int Total {get;private set;}
        public int Types {get;private set;}
        public Kind this[int index]=>(uint)index<(uint)Types?order[index]:Kind.None;
        public int Count(Kind k)=>counts[(int)k];

        public bool Matches(HashSet<int> selected,List<int> members)
        {
            if(Total==0||Total!=members.Count||selected.Count!=Total)return false;
            foreach(int id in members)if(!selected.Contains(id))return false;
            return true;
        }

        public bool Read(Snapshot view,int seat,List<int> members)
        {
            if(members.Count==0&&Total==0)return false;
            Array.Clear(next,0,next.Length);
            foreach(int id in members)
            {
                var unit=view.Find(id);
                if(unit.id>0&&unit.owner==seat&&unit.hp>0&&(int)unit.kind<next.Length)
                    next[(int)unit.kind]++;
            }
            bool changed=false;
            foreach(var k in Catalog.Units)
                if(next[(int)k]!=Count(k)){changed=true;break;}
            if(!changed)return false;
            Total=Types=0;
            // Equal counts retain catalogue order, independent of selection order.
            foreach(var k in Catalog.Units)
            {
                int n=counts[(int)k]=next[(int)k];
                if(n==0)continue;
                Total+=n;
                int pos=Types++;
                while(pos>0&&Count(order[pos-1])<n){order[pos]=order[pos-1];pos--;}
                order[pos]=k;
            }
            return true;
        }
    }
}
