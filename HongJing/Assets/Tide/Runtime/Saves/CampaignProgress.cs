using System;
using System.IO;
using System.Text;
using Tide.Sim;
using UnityEngine;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        // This log belongs to the same local account as its saves. Replay data and
        // online career statistics never grant campaign progress.
        CampaignRecord campaign;
        bool keepCampaignBackup, campaignDirty, campaignUnreadable;
        int storyChoice;
        string CampaignPath=>Path.Combine(progressRoot,"Coast.json");
        bool LiveStory=>LocalMatch&&Game.View.story.id!=0;
        int UnlockedMission=>campaign.Unlocked;
        bool Medal(int id)=>(campaign.medals & (1<<(id-1)))!=0;
        bool Challenge(int id)=>(campaign.challenges & (1<<(id-1)))!=0;
        static string StoryCaption(int id)=>id.ToString("00")+"  ·  "+Campaign.Get(id).title;

        void ReadCampaign()
        {
            if(campaign!=null)return;
            foreach(var file in new[]{CampaignPath,CampaignPath+".prev"})
            {
                try
                {
                    var info=new FileInfo(file);
                    if(!info.Exists)continue;
                    if(info.Length<=8192)
                    {
                        var saved=JsonUtility.FromJson<CampaignRecord>(File.ReadAllText(file,Encoding.UTF8));
                        if(saved!=null&&saved.Valid){campaign=saved;keepCampaignBackup=file!=CampaignPath;return;}
                    }
                }
                catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException){}
                keepCampaignBackup=campaignUnreadable=true;
            }
            campaign=new CampaignRecord();
        }
        void WriteCampaign()
        {
            if(isolated||checking||campaign==null)return;
            try
            {
                var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(campaign));
                WatchFiles.Publish(CampaignPath,file=>file.Write(bytes,0,bytes.Length),keepCampaignBackup);
                keepCampaignBackup=campaignDirty=campaignUnreadable=false;
            }
            catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                ex is NotSupportedException)
            {
                campaignDirty=true;
            }
        }
        bool FirstCampaignVisit()
        {
            if(isolated||checking)return false;
            ReadCampaign();
            if(campaign.introduced||campaign.cleared>0)return false;
            OpenCampaign();
            return true;
        }
        void OpenCampaign(int id=0)
        {
            if(Session)Port();
            ReadCampaign();
            storyChoice=Mathf.Clamp(id==0?UnlockedMission:id,1,Campaign.Count);
            bool lost=campaignUnreadable;
            if(!campaign.introduced||campaignDirty)
            {
                campaign.introduced=true;
                WriteCampaign();
            }
            Open(Page.Story);
            if(campaignDirty)Note("剧情记录未能写入，请检查本机存储空间",true);
            else if(lost)Note("剧情记录有损坏，已保留原文件",true);
        }
        void CreditMission()
        {
            ReadCampaign();
            if(campaign.Credit(Game.View,LiveStory))WriteCampaign();
        }
        WatchFiles.Entry RecentMission(int id)
        {
            try
            {
                foreach(var item in WatchFiles.List(SaveDirectory,out _))
                    if(item.header.mission==id)return item;
            }
            catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException){}
            return null;
        }
    }
}
