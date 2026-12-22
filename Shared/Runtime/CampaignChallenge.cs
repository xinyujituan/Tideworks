using System;

namespace Tide.Sim
{
    // Optional distinctions are derived from the final player frame. They add
    // no simulation state and can never prevent the next mission unlocking.
    public static class CampaignChallenge
    {
        public static string Description(int id) => id switch
        {
            1=>"让侦察兵抵达信号箱",
            2=>"两名狙击手均保持满血",
            3=>"运兵车满耐久抵达终点",
            4=>"累计运回至少 432 潮晶",
            5=>"恢复供电且保有满耐久防御塔",
            6=>"值班楼内至少保留三人",
            7=>"在截获的雷达情报失效前撤离",
            8=>"让一名间谍搭接应车返回",
            9=>"敌方断电结束前摧毁前哨",
            10=>"只造两架回声，不生产其他单位",
            11=>"保留一座高炮和两辆防空车",
            12=>"保留两辆满耐久攻城车",
            13=>"采矿车满耐久抵达站台",
            14=>"在雷达站八格内留下两名侦察兵",
            15=>"让医疗兵搭运兵车撤离",
            16=>"山口塔位六格内有两座通电防御塔",
            17=>"己方有电且在敌方断电时取胜",
            18=>"只造三架回声，不生产其他单位",
            19=>"让一名间谍抵达撤离点",
            20=>"保持供电并保留三辆攻城车",
            _=>throw new ArgumentOutOfRangeException(nameof(id))
        };

        public static bool Earned(Snapshot s)
        {
            if (s==null || !s.ended || s.winner!=0 || s.seat!=0 || s.story.id==0 ||
                s.story.reason!=MissionFailure.None || s.players==null || s.players.Length!=2) return false;
            var m=s.story;
            var plan=Campaign.Get(m.id);
            if (m.stage!=plan.goals.Length-1 || m.value!=m.Goal.number) return false;
            var p=s.players[0];
            int Count(Kind kind,bool intact=false,float x=0,float z=0,int radius=-1)
            {
                int n=0;
                for(int i=0;i<s.EntityCount;i++)
                {
                    var e=s.entities[i];
                    if(e.owner!=0 || e.kind!=kind || e.hp<=0 || e.progress!=1000 || intact&&e.hp<e.maxHp)continue;
                    float dx=e.x-x,dz=e.z-z;
                    if(radius<0 || dx*dx+dz*dz<=radius*radius)n++;
                }
                return n;
            }
            bool Aboard(Kind passenger)
            {
                for(int i=0;i<s.EntityCount;i++)
                {
                    var e=s.entities[i];
                    if(e.owner!=0 || e.kind!=Kind.Carrier || e.hp<=0)continue;
                    for(int j=0;j<CombinedArms.Capacity(Kind.Carrier);j++)
                        if(CombinedArms.Passenger(e.manifest,j)==passenger)return true;
                }
                return false;
            }
            switch(m.id)
            {
                case 1: return Count(Kind.Scout,false,m.x,m.z,4)>0;
                case 2: return Count(Kind.Sniper,true)>=2;
                case 3: return Count(Kind.Carrier,true)>0;
                case 4: return p.gathered>=432;
                case 5: return p.Powered && Count(Kind.Spire,true)>0;
                case 6:
                    for(int i=0;i<s.EntityCount;i++)
                    {
                        var e=s.entities[i];
                        if (e.kind==Kind.House && e.owner==0 && e.hp>0 && e.x==m.x && e.z==m.z)
                            return CombinedArms.Count(e.manifest)>=3;
                    }
                    return false;
                case 7: return p.scanUntil>s.tick;
                case 8: return Aboard(Kind.Spy);
                case 9: return p.sabotageUntil>s.tick;
                // Training the exact number of drones is a mandatory earlier
                // stage, so any delivery above this count is extra production.
                case 10: return p.produced==2;
                case 11: return Count(Kind.Flak)>0 && Count(Kind.Weaver)>=2;
                case 12: return Count(Kind.Rook,true)>=2;
                case 13: return Count(Kind.Harvester,true)>0;
                case 14:
                    for(int i=0;i<s.EntityCount;i++)
                    {
                        var e=s.entities[i];
                        if(e.owner==0 && e.kind==Kind.Relay && e.hp>0 && e.progress==1000 &&
                            Count(Kind.Scout,false,e.x,e.z,Operations.ScoutRadius)>=2)return true;
                    }
                    return false;
                case 15: return Aboard(Kind.Medic);
                case 16:
                    var pad=plan.goals[1];
                    return p.Powered && Count(Kind.Spire,false,pad.x,pad.z,6)>=2;
                case 17: return p.Powered && p.sabotageUntil>s.tick;
                case 18: return p.produced==3;
                case 19: return Count(Kind.Spy,false,m.x,m.z,4)>0;
                case 20: return p.Powered && Count(Kind.Rook)>=3;
                default: return false;
            }
        }
    }
}
