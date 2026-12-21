using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace CodexDesktopPet
{
    internal sealed partial class PetApplication
    {
        private bool dragging;
        private bool typingEnabled, typingNow;
        private DateTime typingUntil;
        // Raw Input のヘッダーだけを取得。キーコードや文字列は取得しない。
        [StructLayout(LayoutKind.Sequential)]
        private struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header { public uint Type, Size; public IntPtr DeviceHandle, Param; }
        [DllImport("user32.dll",SetLastError=true)]
        private static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr handle,uint command,out Header header,ref uint bytes,uint size);
        private InputRate inputRate=new InputRate();

        private void SetKeyboard(bool enabled)
        {
            bool register=enabled;
            var device=new Device {Page=1,Usage=6,Flags=register?0x100u:1u,Target=register?windowHandle:IntPtr.Zero};
            if(RegisterRawInputDevices(new[]{device},1,(uint)Marshal.SizeOf(typeof(Device)))) typingEnabled=enabled;
            else {
                if(register) typingEnabled=false;
                MessageBox.Show("キーボードの設定を変更できませんでした。","ヨコハマーモット");
            }
            inputRate=new InputRate();
            keyboardItem.IsChecked=typingEnabled;
            typingUntil=DateTime.MinValue;
        }
        private IntPtr InputMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
        {
            if(msg==0x00FF && typingEnabled && window.IsVisible && !preview && !manual) {
                Header header;
                uint size=(uint)Marshal.SizeOf(typeof(Header)), bytes=size;
                if(GetRawInputData(lp,0x10000005,out header,ref bytes,size)==size && header.Type==1)
                {
                    inputRate.Hit(clock.ElapsedMilliseconds);
                    typingUntil=DateTime.UtcNow.AddMilliseconds(850);
                }
            }
            return IntPtr.Zero;
        }

        private bool pressing;
        private Point pressedAt, original, lastPointer;
        private long movedAt, placedUntil, petUntil, hoverUntil;
        private double lastStrokeX, placedOffset;
        private IntPtr placedOn;
        private bool onHead;
        private readonly HandCursors hands=new HandCursors();
        private readonly Approach approach=new Approach();
        private readonly Queue<KeyValuePair<long,Point>> history=new Queue<KeyValuePair<long,Point>>();
        private readonly StrokeCounter strokes=new StrokeCounter();

        private Point CursorDip()
        {
            var p=Forms.Cursor.Position;
            var source=PresentationSource.FromVisual(window);
            if(source==null || source.CompositionTarget==null) return lastPointer;
            return source.CompositionTarget.TransformFromDevice.Transform(new Point(p.X,p.Y));
        }

        private bool CanPet
        {
            get { return petting && !preview && !manual && !eventPlaying && !typingNow && !clickOpen &&
                !contextMenu.IsOpen && !trayClickThroughItem.Checked && !pressing &&
                (life==Life.Free || life==Life.Travel || life==Life.Cuddle); }
        }

        private void LeaveHead()
        {
            strokes.Reset();
            hoverUntil=0;
            onHead=false;
            window.Cursor=null;
        }

        private void TouchHead(Point mouse,long now)
        {
            double x=(mouse.X-CentreX)/scale, y=(mouse.Y-SoleY)/scale+96;
            if(!CanPet || !PointerRules.Head(x,y))
            {
                if(onHead) LeaveHead();
                return;
            }
            if(!onHead)
            {
                lastStrokeX=x;
                onHead=true;
                hoverUntil=now+650;
            }
            if(Math.Abs(x-lastStrokeX)>=5)
            {
                hoverUntil=now+650;
                lastStrokeX=x;
                if(life==Life.Cuddle) petUntil=now+1000;
            }
            if(life!=Life.Cuddle && strokes.Add(x,now))
            {
                petUntil=now+1100;
                Enter(Life.Cuddle,"petted");
            }
            window.Cursor=hands.Get(life==Life.Cuddle?1:0);
        }

        private bool Interact()
        {
            long now=clock.ElapsedMilliseconds;
            if(onHead && (!CanPet || !window.IsMouseOver)) LeaveHead();
            if(preview || manual || typingNow || eventPlaying || trayClickThroughItem.Checked ||
               (typingEnabled && DateTime.UtcNow<typingUntil) ||
               (life!=Life.Free && life!=Life.Travel && life!=Life.Ground && life!=Life.Visit))
            {
                approach.Reset();
                return false;
            }
            Point mouse=CursorDip();
            bool fast=approach.Sample(mouse.X,mouse.Y,CentreX,SoleY-96*scale,now);
            if(fast && currentAnimation!="panic")
            {
                LeaveHead();
                if(mode==Flee && walkingEnabled && now>=placedUntil) Enter(Life.Escape,"panic");
                else StartAction("panic",1);
                return true;
            }
            if(onHead && now<hoverUntil && pending.Count==0 && (life==Life.Travel || animationLoops==-1))
            {
                if(life==Life.Travel || IsMoving) StartIdle();
                SetFrame(0,6);
                return true;
            }
            return false;
        }

        private void Remember(Point mouse,long now)
        {
            if(history.Count>0 && now-movedAt>100)
            {
                history.Clear();
                history.Enqueue(new KeyValuePair<long,Point>(now-100,lastPointer));
            }
            while(history.Count>0 && now-history.Peek().Key>100) history.Dequeue();
            history.Enqueue(new KeyValuePair<long,Point>(now,mouse));
            if(mouse!=lastPointer) { movedAt=now; lastPointer=mouse; }
        }

        private void PlacePet()
        {
            ResumeLife();
            placedUntil=clock.ElapsedMilliseconds+10000;
            escapeReady=placedUntil;
            PlanDrop();
            scanAt=0;
            ScanPlatforms();
            double best=14*scale;
            Ledge nearest=Floor;
            foreach(Ledge p in platforms)
            {
                double d=Math.Abs(SoleY-p.Y);
                if(!p.Contains(CentreX) || d>best) continue;
                nearest=p; best=d;
            }
            placedOn=nearest.Id;
            if(placedOn!=IntPtr.Zero)
            {
                placedOffset=CentreX-nearest.Origin;
                Put(CentreX,nearest.Y);
            }
            Save();
        }

        private void TrackPlacement()
        {
            if(placedOn==IntPtr.Zero || life==Life.Cuddle) return;
            if(!rideWindows || (walkingEnabled && clock.ElapsedMilliseconds>=placedUntil))
            { placedOn=IntPtr.Zero; return; }
            ScanPlatforms();
            foreach(Ledge p in platforms)
                if(p.Id==placedOn && p.Contains(p.Origin+placedOffset))
                {
                    Put(p.Origin+placedOffset,p.Y);
                    return;
                }
            IntPtr old=placedOn;
            placedOn=IntPtr.Zero;
            if(walkingEnabled && !manual && !preview && !eventPlaying && !typingNow)
                Drop(0,0,old);
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs args)
        {
            clickDelay.Stop();
            LeaveHead();
            approach.Reset();
            if(args.ClickCount>=2) { StartAction("jump",1); manual=true; return; }
            original=new Point(window.Left,window.Top);
            lastPointer=pressedAt=CursorDip();
            movedAt=clock.ElapsedMilliseconds;
            history.Clear();
            Remember(pressedAt,movedAt);
            pressing=window.CaptureMouse();
        }

        private void PointerMove(object sender, MouseEventArgs args)
        {
            long now=clock.ElapsedMilliseconds;
            if(!pressing)
            {
                TouchHead(CursorDip(),now);
                return;
            }
            Point mouse=CursorDip();
            Remember(mouse,now);
            Vector move=mouse-pressedAt;
            if(!dragging)
            {
                if(Math.Abs(move.X)<SystemParameters.MinimumHorizontalDragDistance &&
                   Math.Abs(move.Y)<SystemParameters.MinimumVerticalDragDistance) return;
                dragging=true;
                placedOn=IntPtr.Zero;
                placedUntil=0;
                window.Cursor=hands.Get(2);
                if(clickOpen) { CancelMonitorClick(); UpdateMonitor(); }
                Enter(Life.Held,"dangling");
            }
            window.Left=original.X+move.X;
            window.Top=original.Y+move.Y;
            KeepVisible();
        }

        private void ReleasePointer(bool normal)
        {
            if(!pressing) return;
            pressing=false;
            if(window.IsMouseCaptured) window.ReleaseMouseCapture();
            if(dragging)
            {
                dragging=false;
                window.Cursor=null;
                long now=clock.ElapsedMilliseconds;
                var first=history.Peek();
                Vector delta=lastPointer-first.Value;
                long ms=now-first.Key;
                if(normal && PointerRules.Throw(delta.X,delta.Y,ms,now-movedAt))
                {
                    Vector velocity=delta*(1000.0/Math.Max(30,ms));
                    Drop(Flight.Limit(velocity.X*0.5,850),Flight.Limit(velocity.Y*0.45,680),IntPtr.Zero);
                }
                else PlacePet();
            }
            else if(normal && window.IsVisible && !trayClickThroughItem.Checked) clickDelay.Start();
        }

        private void SetClickThrough(bool enabled)
        {
            if (windowHandle == IntPtr.Zero) return;
            long style = NativeMethods.GetWindowLongPtr(windowHandle, NativeMethods.GWL_EXSTYLE).ToInt64();
            if (enabled) style |= NativeMethods.WS_EX_TRANSPARENT;
            else style &= ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLongPtr(windowHandle, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
        }
    }
}
