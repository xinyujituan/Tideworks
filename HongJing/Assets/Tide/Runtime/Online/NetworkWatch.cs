using Tide.Sim;
using UnityEngine;
using static Tide.Client.Palette;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        void NetBeganWatching()
        {
            // A build preview, drag or hotkey begun before elimination cannot
            // survive the transition. Keep the camera and the server seat.
            input?.DisableUntilRelease();
            Command.Cancel(true);
            if (ScreenPage==Page.Board || ScreenPage==Page.Pause)
                Open(ScreenPage);
            if (ScreenPage==Page.Board) Note("本席已出局，接下来可以观看本队视野");
        }

        void NetWatchPings(Snapshot state)
        {
            // Alerts() is muted for spectators. Keep the team's own live marks
            // audible, without repeating stale events after a reconnection.
            if (state.events==null) return;
            foreach (var e in state.events)
            {
                if (e.id<=lastNotice) continue;
                lastNotice=e.id;
                if (e.kind!=EventKind.Ping || e.owner==Game.Self || (uint)e.owner>=state.players.Length ||
                    state.players[e.owner].team!=Game.Me.team || state.tick-e.tick>40 || ScreenPage!=Page.Board) continue;
                sound.Play(Cue.Beacon,Mathf.Clamp(Rig.Pixel(e.x,e.z).x/Screen.width*2-1,-1,1));
                Note("队友已标记位置");
            }
        }

        void NetWatchPanel()
        {
            ui.Panel(0,-141,344,141,Fade(Navy,.96f),true,"TeamWatch");
            ui.Fill(0,-141,4,141,Mint);
            ui.Label("已出局    /    队内观战",17,-135,311,34,19,Text,bold:true);
            ui.Label("仅显示本队视野，按最终队伍结果结算",17,-98,311,32,15,Muted);
            ui.Button("定位队友",12,-57,151,47,NetLocateAlly,Steel,Mint,Mark.Group,16);
            ui.Button("暂回主菜单",171,-57,161,47,NetStepAway,Deck,Text,Mark.Home,16);
        }

        void NetLocateAlly()
        {
            if (Game==null || !Game.WatchingTeam) return;
            Command.Home();
        }
    }
}
