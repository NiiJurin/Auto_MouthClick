using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MouseMacro {
    public sealed class ImagePending : InvalidOperationException {
        public ImagePending(string reason):base(reason) {}
    }
    public static class IconFinder {
        const PixelFormat Format=PixelFormat.Format32bppArgb;
        public static Bitmap Capture(LiveWindow window, CancellationToken token) {
            window.Check(true);
            var h=window.H;
            var box=OS.Client(h);
            if ((long)box.Width*box.Height>16777216) throw new InvalidOperationException("対象の表示サイズが大きすぎます。");
            // PrintWindow can block in the target. This task never dispatches clicks.
            var work=Task.Run(delegate {
                // GDI does not define the alpha byte. A stored transparent PNG can
                // look black when loaded by an image decoder even if RGB is correct.
                var bmp=new Bitmap(box.Width,box.Height,PixelFormat.Format32bppRgb);
                try {
                    using(var g=Graphics.FromImage(bmp)) {
                        IntPtr dc=g.GetHdc();
                        try {
                            if(!OS.PrintWindow(h,dc,1)) throw new InvalidOperationException("この画面では画像を取得できません。");
                            OS.FinishPaint(h);
                            Thread.Sleep(22);
                        }
                        finally {g.ReleaseHdc(dc);}
                    }
                    return bmp;
                } catch { bmp.Dispose();throw; }
            });
            try {
                if(!work.Wait(1600,token)) throw new TimeoutException("画面の取得が時間切れです。位置指定を試してください。");
                return work.GetAwaiter().GetResult();
            } catch {
                work.ContinueWith(f=>{if(f.Status==TaskStatus.RanToCompletion)f.Result.Dispose();else GC.KeepAlive(f.Exception);});
                throw;
            }
        }
        static int[] Pixels(Bitmap b) {
            var d=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,Format);
            try {
                var a=new int[b.Width*b.Height];
                for(int i=0;i<b.Height;i++) Marshal.Copy(IntPtr.Add(d.Scan0,d.Stride*i),a,b.Width*i,b.Width);
                return a;
            } finally {b.UnlockBits(d);}
        }
        public static string Crop(Bitmap b,Pt center,int edge) {
            if (edge<16 || edge>96) throw new InvalidDataException("見本の大きさを確認してください。");
            int left=center.X-edge/2, top=center.Y-edge/2;
            if(left<0 || top<0 || left+edge>b.Width || top+edge>b.Height)
                throw new InvalidOperationException("端に近すぎます。小さい見本か位置指定を選んでください。");
            using(var crop=new Bitmap(edge,edge,Format))
            using(var output=new MemoryStream()) {
                for(int y=0;y<edge;y++) for(int x=0;x<edge;x++)
                    crop.SetPixel(x,y,Color.FromArgb(255,b.GetPixel(left+x,top+y)));
                Samples(Pixels(crop),edge);
                crop.Save(output,ImageFormat.Png);
                return Convert.ToBase64String(output.ToArray());
            }
        }
        public static Bitmap Decode(string str) {
            if(String.IsNullOrWhiteSpace(str) || str.Length>90000) throw new InvalidDataException("画像がありません。");
            byte[] b=Convert.FromBase64String(str);
            if(b.Length<32 || b[0]!=137 || b[1]!=80 || b[2]!=78 || b[3]!=71 ||
               b[16]+b[17]+b[18]+b[20]+b[21]+b[22]!=0 || b[19]<16 || b[19]>96 || b[19]!=b[23])
                throw new InvalidDataException("見本の形式が不正です。");
            using (var input=new MemoryStream(b))
            using (var img=new Bitmap(input)) {
                if(img.Width!=b[19] || img.Height!=b[23]) throw new InvalidDataException("画像サイズを確認してください。");
                return img.Clone(new Rectangle(0,0,img.Width,img.Height),Format);
            }
        }
        static int Delta(int a,int b) {
            return Math.Abs((a&255)-(b&255)) + Math.Abs(((a>>8)&255)-((b>>8)&255)) + Math.Abs(((a>>16)&255)-((b>>16)&255));
        }
        static int[] Samples(int[] pixels,int n) {
            int count=n*n;
            long red=0,green=0,blue=0;
            foreach(int v in pixels) { red+=(v>>16)&255; green+=(v>>8)&255; blue+=v&255; }
            int mean=(int)((red/count)<<16|(green/count)<<8|(blue/count));
            var seeds=new List<int>();
            for(int r=0;r<5;r++) for(int c=0;c<5;c++) {
                int best=-1,value=-1;
                for(int y=r*n/5;y<(r+1)*n/5;y++) for(int x=c*n/5;x<(c+1)*n/5;x++) {
                    int at=y*n+x, d=Delta(pixels[at],mean);
                    if(d>value) {value=d;best=at;}
                }
                seeds.Add(best);
            }
            if(pixels.Average(v=>Delta(v,mean))<16 || seeds.Count(i=>Delta(pixels[i],mean)>52)<3)
                throw new InvalidOperationException("見本に特徴が足りません。黒い画面や単色の場所は使用できません。");
            return seeds.OrderByDescending(i=>Delta(pixels[i],mean)).ToArray();
        }
        public static Pt Match(Bitmap b, string encoded, int percent, CancellationToken token) {
            int n; int[] template;
            using(var icon=Decode(encoded)) { n=icon.Width;template=Pixels(icon); }
            int width=b.Width, height=b.Height;
            if(width<n || height<n) throw new InvalidOperationException("見本より小さい画面です。");
            int[] pixels=Pixels(b), samples=Samples(template,n);
            int first=pixels[0];
            if(!pixels.Any(value=>Delta(value,first)>16))
                throw new InvalidOperationException("画面が単色です。画像の取得に対応するアプリでお試しください。");
            int[] offsets=samples.Select(i=>i/n*width+i%n).ToArray();
            int allowed=(100-percent)*765/100;
            int limit=allowed*n*n;
            int best=limit+1; Pt hit=new Pt(-1,-1);
            for(int y=0;y<=height-n;y++) {
                if((y&7)==0) token.ThrowIfCancellationRequested();
                for(int x=0,origin=y*width;x<=width-n;x++,origin++) {
                    int check=0;
                    for(int k=0;k<samples.Length;k++) {
                        check+=Delta(pixels[origin+offsets[k]],template[samples[k]]);
                        if(check>Math.Max(36,allowed*2)*(k+1)) break;
                        if(k!=samples.Length-1) continue;
                        int sample0=pixels[origin+offsets[0]];
                        bool varied=false;
                        for(int j=1;j<offsets.Length;j++) if(Delta(sample0,pixels[origin+offsets[j]])>24) {varied=true;break;}
                        if(!varied)break;
                        int err=0;
                        for(int ty=0;ty<n && err<=limit;ty++) {
                            int line=origin+ty*width;
                            for(int tx=0;tx<n;tx++) err+=Delta(pixels[line+tx],template[ty*n+tx]);
                        }
                        if(err>limit) break;
                        if(hit.X>=0 && (Math.Abs(hit.X-x)>n/2 || Math.Abs(hit.Y-y)>n/2))
                            throw new InvalidOperationException("似た画像が複数あります。別の目印を選んでください。");
                        if(err<best) {best=err;hit=new Pt(x,y);}
                    }
                }
            }
            if(hit.X<0) throw new ImagePending("一致する画像がありません。表示・倍率・見本を確認してください。");
            return new Pt(hit.X+n/2,hit.Y+n/2);
        }
    }
}
