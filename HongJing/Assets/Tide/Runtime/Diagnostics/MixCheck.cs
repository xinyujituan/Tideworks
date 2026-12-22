#if !TIDE_PUBLIC
using System;
using System.IO;
using System.Threading;
using UnityEngine;
namespace Tide.Client
{
    // Attached to this player's AudioListener only for -tideJourney -tideSound.
    // The audio thread copies the game mix into fixed storage, then silences the test output.
    public sealed class MixCheck:MonoBehaviour
    {
        short[] pcm;
        volatile bool ready;
        int written,channels,rate,clipped,invalid;
        float peak;
        double sum;
        public void Prepare()
        {
            rate=AudioSettings.outputSampleRate;
            pcm=new short[Mathf.Max(8000,rate)*2*95];
            ready=true;
        }
        void OnAudioFilterRead(float[] data,int layout)
        {
            if(ready)
            {
                int start=written;
                if(layout>0&&(channels==0||channels==layout)&&start+data.Length<=pcm.Length)
                {
                    channels=layout;
                    for(int i=0;i<data.Length;i++)
                    {
                        float x=data[i];
                        if(float.IsNaN(x)||float.IsInfinity(x)){invalid++;x=0;}
                        float v=Math.Abs(x);
                        if(v>peak)peak=v;
                        if(v>=1){clipped++;x=Math.Sign(x);}
                        sum+=x*x;
                        pcm[start+i]=(short)(x*32767);
                    }
                    Volatile.Write(ref written,start+data.Length);
                }
            }
            Array.Clear(data,0,data.Length);
        }
        public bool SaveMix(string folder)
        {
            ready=false;
            int n=Volatile.Read(ref written);
            if(n<1||channels<=0||rate<=0)
            {
                File.WriteAllText(Path.Combine(folder,"mix.txt"),"no mixer blocks\n");
                return false;
            }
            double rms=Math.Sqrt(sum/n),duration=n/(double)(channels*rate);
            File.WriteAllText(Path.Combine(folder,"mix.txt"),FormattableString.Invariant(
                $"rate={rate} channels={channels} seconds={duration:F3} peak={peak:F6} rms={rms:F6} clipped={clipped} invalid={invalid}\n"));
            using(var stream=new BinaryWriter(File.Create(Path.Combine(folder,"battle.wav"))))
            {
                stream.Write(0x46464952);stream.Write(36+2*n);stream.Write(0x45564157);
                stream.Write(0x20746d66);stream.Write(16);stream.Write((short)1);stream.Write((short)channels);
                stream.Write(rate);stream.Write(rate*channels*2);stream.Write((short)(channels*2));stream.Write((short)16);
                stream.Write(0x61746164);stream.Write(2*n);
                var block=new byte[16384];
                for(int i=0;i<n;i+=8192)
                {
                    int len=Math.Min(8192,n-i)*2;
                    Buffer.BlockCopy(pcm,i*2,block,0,len);stream.Write(block,0,len);
                }
            }
            return duration>2&&rms>.0009&&invalid==0&&clipped==0;
        }
    }
}
#endif
