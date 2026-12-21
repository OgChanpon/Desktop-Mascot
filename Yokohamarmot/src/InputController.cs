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

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs args)
        {
            clickDelay.Stop();
            if (args.ClickCount >= 2) { StartAction("jump", 1); manual=true; return; }
            double x = window.Left, y = window.Top;
            var cursor = Forms.Cursor.Position;
            dragging = true;
            try { window.DragMove(); }
            finally { dragging = false; KeepVisible(); Save(); }
            var released = Forms.Cursor.Position;
            var tolerance = Forms.SystemInformation.DragSize;
            if (window.IsVisible && !trayClickThroughItem.Checked &&
                Math.Abs(x-window.Left) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(y-window.Top) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(cursor.X-released.X)*2 <= tolerance.Width &&
                Math.Abs(cursor.Y-released.Y)*2 <= tolerance.Height)
                clickDelay.Start();
            if (!manual && !typingNow && animationLoops == -1) modeDeadline = DateTime.UtcNow.AddSeconds(4);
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
