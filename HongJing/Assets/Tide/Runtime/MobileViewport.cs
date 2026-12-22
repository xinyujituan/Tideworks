using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Tide.Client
{
    public sealed partial class TideGame
    {
        UniversalRenderPipelineAsset mobilePipeline;
        float originalScale,lastScale;
        // Scale the 3D pass only. Keep the screen-space overlay, touch hit
        // tests, control sizes, camera and vision paths in physical pixels.
        internal static float ResolutionScale(int w,int h,int quality,int mode)
        {
            if(mode==1||w<=0||h<=0)return 1;
            float target=mode==2?768000:quality==0?1048576:2073600;
            return Mathf.Clamp(Mathf.Sqrt(target/((float)w*h)),mode==2?.43f:.54f,1f);
        }
        void FitRenderBudget()
        {
            if(!Application.isMobilePlatform)return;
            var asset=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if(!asset)return;
            if(mobilePipeline!=asset)
            {
                RestoreRenderBudget();
                mobilePipeline=asset;
                originalScale=asset.renderScale;
            }
            lastScale=ResolutionScale(Screen.width,Screen.height,Options.quality,Options.renderBudget);
            if(!Mathf.Approximately(lastScale,asset.renderScale))asset.renderScale=lastScale;
        }
        void RestoreRenderBudget()
        {
            if(mobilePipeline&&Mathf.Approximately(mobilePipeline.renderScale,lastScale))
                mobilePipeline.renderScale=originalScale;
            mobilePipeline=null;
        }
    }
}
