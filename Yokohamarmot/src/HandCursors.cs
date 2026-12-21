using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CodexDesktopPet
{
    // Construct private 32-bit .cur streams. No file writes or global cursor changes.
    internal sealed class HandCursors : IDisposable
    {
        private readonly Cursor[] cache=new Cursor[3];
        private readonly bool[] failed=new bool[3];
        private readonly MemoryStream[] streams=new MemoryStream[3];
        private static readonly string[] shapes={
            "M10,26 C8,23 4,20 2,16 C1,13 4,12 6,14 L10,17 L6,8 C5,5 9,4 10,7 L13,13 L12,4 C12,1 16,1 16,4 L17,12 L19,5 C20,2 24,3 23,7 L22,14 L25,10 C27,7 30,9 29,12 L26,21 Q25,24 23,26 Z",
            "M5,16 Q2,16 2,13 Q2,11 5,10 L14,7 Q20,5 24,10 L29,15 L24,25 L19,23 Q16,22 13,19 L9,21 C6,22 5,19 7,17 L11,14 Z",
            "M8,25 L4,21 Q2,19 3,14 L4,9 Q5,6 9,7 Q11,3 15,6 Q18,3 21,7 Q26,5 27,11 L27,18 Q27,22 23,25 Z"
        };
        private static readonly string[] lines={
            "M11,17 Q16,16 17,21 M11,25 L22,25",
            "M4,15 L13,11 M7,17 L14,14 M10,20 L16,17 M21,21 L26,14",
            "M9,8 L9,13 M15,7 L15,12 M21,8 L21,13 M4,17 Q6,12 15,13 C19,14 17,18 14,18 L11,18 Q14,20 13,22"
        };
        internal Cursor Get(int index)
        {
            if(failed[index]) return Cursors.Hand;
            if(cache[index]!=null) return cache[index];
            var visual=new DrawingVisual();
            var edge=new SolidColorBrush(Color.FromRgb(62,42,40));
            using(var dc=visual.RenderOpen())
            {
                dc.DrawGeometry(new LinearGradientBrush(Colors.White,Color.FromRgb(226,233,241),90),
                    new Pen(edge,1.7){LineJoin=PenLineJoin.Round},Geometry.Parse(shapes[index]));
                dc.DrawGeometry(null,new Pen(edge,1.2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},
                    Geometry.Parse(lines[index]));
                if(index!=1) dc.DrawRoundedRectangle(Brushes.White,new Pen(edge,1.6),new Rect(8,24,16,6),3,3);
            }
            var bitmap=new RenderTargetBitmap(32,32,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            byte[] pixels=new byte[4096];
            new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0).CopyPixels(pixels,128,0);
            var stream=streams[index]=new MemoryStream();
            var w=new BinaryWriter(stream);
            w.Write(new byte[]{0,0,2,0,1,0,32,32,0,0});
            w.Write((short)(index==1?4:15)); w.Write((short)(index==0?3:13));
            w.Write(40+4096+128); w.Write(22);
            w.Write(40); w.Write(32); w.Write(64); w.Write((short)1); w.Write((short)32);
            w.Write(new byte[24]);
            for(int y=31;y>=0;y--) w.Write(pixels,128*y,128);
            for(int y=31;y>=0;y--)
                for(int x=0;x<32;x+=8)
                {
                    int mask=0;
                    for(int i=0;i<8;i++) if(pixels[y*128+4*(x+i)+3]==0) mask|=128>>i;
                    w.Write((byte)mask);
                }
            w.Flush();
            stream.Position=0;
            try { cache[index]=new Cursor(stream); }
            catch(ArgumentException) { failed[index]=true; return Cursors.Hand; }
            catch(IOException) { failed[index]=true; return Cursors.Hand; }
            return cache[index];
        }

        public void Dispose()
        {
            for(int i=0;i<3;i++)
            {
                if(cache[i]!=null) cache[i].Dispose();
                if(streams[i]!=null) streams[i].Dispose();
            }
        }
    }
}
