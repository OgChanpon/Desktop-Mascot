using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace CodexDesktopPet
{
    internal sealed partial class PetApplication
    {
        private bool rideWindows=true, petting=true;
        private readonly List<Ledge> platforms=new List<Ledge>();
        private long scanAt;
        private delegate bool WindowVisitor(IntPtr handle,IntPtr data);
        [StructLayout(LayoutKind.Sequential)]
        private struct Box { internal int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visit,IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h,out Box rect);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr h,StringBuilder name,int max);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
        private static extern int FrameBounds(IntPtr h,int key,out Box value,int size);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
        private static extern int Cloaked(IntPtr h,int key,out int value,int size);

        private Ledge Floor
        {
            get
            {
                Rect r=SystemParameters.WorkArea;
                return new Ledge(IntPtr.Zero,r.Left+96*scale,r.Right-96*scale,r.Bottom-8*scale,0);
            }
        }
        private double Ceiling { get { return SystemParameters.WorkArea.Top+200*scale; } }
        private double CentreX { get { return window.Left+window.Width/2; } }
        private double SoleY { get { return window.Top+window.Height/2+96*scale; } }
        private void Put(double x,double y)
        {
            Ledge floor=Floor;
            window.Left=Bound(x,floor.Left,floor.Right)-window.Width/2;
            window.Top=Bound(y,Ceiling,floor.Y)-window.Height/2-96*scale;
        }

        // EnumWindows walks top-to-bottom. Remove sections hidden behind a higher window.
        private void ScanPlatforms()
        {
            if(!rideWindows) { platforms.Clear(); return; }
            long now=clock.ElapsedMilliseconds;
            if(now<scanAt) return;
            scanAt=now+160;
            platforms.Clear();
            var source=PresentationSource.FromVisual(window);
            if(source==null || source.CompositionTarget==null) return;
            Matrix units=source.CompositionTarget.TransformFromDevice;
            var above=new List<Rect>();
            var name=new StringBuilder(128);
            Ledge floor=Floor;
            double ceiling=Ceiling;
            EnumWindows(delegate(IntPtr h,IntPtr data) {
                if(h==windowHandle || !IsWindowVisible(h) || IsIconic(h)) return true;
                long flags=NativeMethods.GetWindowLongPtr(h,NativeMethods.GWL_EXSTYLE).ToInt64();
                if((flags & (0x80|0x20|0x08000000))!=0) return true;
                int hidden;
                if(Cloaked(h,14,out hidden,4)==0 && hidden!=0) return true;
                name.Clear();
                GetClassName(h,name,name.Capacity);
                string cls=name.ToString();
                if(cls=="Progman" || cls=="WorkerW" || cls=="Shell_TrayWnd" || cls=="#32768") return true;
                Box b;
                if(FrameBounds(h,9,out b,16)!=0 && !GetWindowRect(h,out b)) return true;
                if(b.Right<=b.Left || b.Bottom<=b.Top) return true;
                var rect=new Rect(units.Transform(new Point(b.Left,b.Top)),units.Transform(new Point(b.Right,b.Bottom)));
                if(rect.Width<50 || rect.Height<35) return true;
                if(!IsZoomed(h) && rect.Top>=ceiling && rect.Top<floor.Y-10)
                {
                    double inset=28*scale;
                    double l=Math.Max(floor.Left,rect.Left+inset), r=Math.Min(floor.Right,rect.Right-inset);
                    int first=platforms.Count;
                    if(r-l>=40*scale) platforms.Add(new Ledge(h,l,r,rect.Top,rect.Left));
                    foreach(Rect blocker in above)
                    {
                        if(blocker.Top>rect.Top || blocker.Bottom<=rect.Top) continue;
                        for(int i=platforms.Count-1;i>=first;i--)
                        {
                            Ledge part=platforms[i];
                            if(blocker.Left-inset>=part.Right || blocker.Right+inset<=part.Left) continue;
                            platforms.RemoveAt(i);
                            if(blocker.Left-inset-part.Left>=40*scale)
                                platforms.Add(new Ledge(h,part.Left,blocker.Left-inset,rect.Top,rect.Left));
                            if(part.Right-blocker.Right-inset>=40*scale)
                                platforms.Add(new Ledge(h,blocker.Right+inset,part.Right,rect.Top,rect.Left));
                        }
                    }
                }
                above.Add(rect);
                return true;
            },IntPtr.Zero);
        }
    }
}
