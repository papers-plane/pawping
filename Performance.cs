using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

namespace PawPing {
    enum Gesture { Still, Listen, Look, Wait, Blink, Pet }

    // Absolute deadlines: a missed window message skips late frames, never queues a replay.
    sealed class Performance {
        sealed class Clip {
            public readonly int[] Keys, Ends;
            public Clip(params int[] pairs){
                Keys=new int[pairs.Length/2];Ends=new int[Keys.Length];int ms=0;
                for(int i=0;i<Keys.Length;++i){Keys[i]=pairs[2*i];Ends[i]=ms+=pairs[2*i+1];}
            }
        }
        static readonly Clip[] Clips={
            null,
            new Clip(1,80,2,85,3,95,4,105,5,105,6,290,7,65,8,85,9,440,10,115,11,120,12,120,13,110),
            new Clip(14,45,15,45,16,45,17,50,18,50,19,75,20,460,21,140,22,95,23,85,24,85,25,85),
            new Clip(14,45,15,45,16,45,17,50,18,50,19,75,20,120,21,90,22,65,23,830,24,105,25,100),
            new Clip(26,45,27,50,28,100,27,55,26,55),
            new Clip(29,65,30,75,31,85,32,180,33,280,34,115,35,90,26,80)
        };
        readonly Random random=new Random();
        long since,nextIdle,mergedUntil=-1;
        bool shown,quiet,paused;
        Mood state;
        Gesture next=Gesture.Listen;
        public Gesture Active{get;private set;}
        public int Key{get;private set;}
        public long Due{get;private set;}
        public Performance(){Due=long.MaxValue;}
        void Stop(){Active=Gesture.Still;Key=0;Due=long.MaxValue;}
        void Start(Gesture g,long now){Active=g;since=now;Tick(now);}
        void Sleep(long now,bool initial){
            Stop();if(!shown || quiet || state!=Mood.Rest)return;
            if(initial){next=Gesture.Listen;nextIdle=now+900;}
            else{
                if(next==Gesture.Listen)next=Gesture.Blink;
                else next=random.Next(3)==0?Gesture.Blink:Gesture.Listen;
                nextIdle=now+(next==Gesture.Blink?random.Next(4100,7400):random.Next(8500,14000));
            }
            Due=nextIdle;
        }
        public void Show(bool visible,long now){shown=visible;Sleep(now,true);}
        public void Tick(long now){
            if(!shown){Stop();return;}
            if(Active==Gesture.Still){if(now>=Due && state==Mood.Rest && !quiet)Start(next,now);return;}
            var c=Clips[(int)Active];
            for(int i=0;i<c.Keys.Length;i++)if(now<since+c.Ends[i]){
                Key=c.Keys[i];Due=since+c.Ends[i];return;
            }
            Sleep(now,false);
        }
        public void Stroke(long now){
            if(!shown || Active==Gesture.Wait || Active==Gesture.Look || Active==Gesture.Pet)return;
            Start(Gesture.Pet,now);
        }
        public void Observe(Mood pose,bool suspended,bool complete,bool lost,long now){
            Mood old=state;bool wasQuiet=quiet,wasPaused=paused;state=pose;quiet=lost && !suspended;paused=suspended;
            if(!shown)return;
            if(quiet){if(!wasQuiet)Stop();return;}
            if(suspended){if(!wasPaused){mergedUntil=-1;Sleep(now,false);}return;}
            if(pose==Mood.Attention){if(old!=Mood.Attention && !wasQuiet)Start(Gesture.Wait,now);return;}
#if R48
            if(complete && now>=mergedUntil){mergedUntil=now+5000;Start(Gesture.Look,now);return;}
#else
            if(complete && now>=mergedUntil){mergedUntil=now+Pending.MergeMs;Start(Gesture.Look,now);return;}
#endif
            if(old==Mood.Attention || wasQuiet){Sleep(now,false);return;}
            if(pose==Mood.Work && old!=Mood.Work){if(Active!=Gesture.Look && Active!=Gesture.Listen)Start(Gesture.Listen,now);return;}
            if(pose==Mood.Rest && old!=Mood.Rest && Active!=Gesture.Look)Sleep(now,false);
        }
        public static bool IsStroke(Posture mode,int logical,int width,int height,Point down,long held){
            if(logical<64)return held>=500;
            if(width<1 || height<1)return false;
            double x=(double)down.X/width,y=(double)down.Y/height;
            if(mode==Posture.Peek)return y<.73;
            return mode==Posture.Sit?x<.84 && y<.435:x<.55 && y<.61;
        }
    }

    // Only decode the active pose; the approved neutral image and the lower body stay unchanged.
    sealed class Frames : IDisposable {
        Bitmap atlas;
        Posture loaded;
        public Bitmap Paint(Posture mode,int key,Size size){
            if(atlas!=null && loaded!=mode)Dispose();
            if(key==0)return Character.Render(mode,size);
            if(atlas==null){atlas=Character.Load("Motion"+(int)mode);loaded=mode;}
            int w=atlas.Width/6,h=atlas.Height/6;
            using(var image=Character.CopyArt(mode)){
                using(var g=Graphics.FromImage(image)){
                    g.CompositingMode=CompositingMode.SourceCopy;
                    // Never send the stationary paws through an extra alpha conversion.
                    int movingHeight=mode==Posture.Peek?239:353;
                    g.DrawImage(atlas,new Rectangle(0,0,w,movingHeight),new Rectangle(key%6*w,key/6*h,w,movingHeight),GraphicsUnit.Pixel);
                }
                return Character.Scale(image,size);
            }
        }
        public void Dispose(){if(atlas!=null){atlas.Dispose();atlas=null;}}
    }
}
