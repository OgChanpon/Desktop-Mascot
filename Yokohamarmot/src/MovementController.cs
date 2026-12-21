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
        private readonly double walkSpeed;
        // 最大22.5度の傾き用。移動判定には透明な余白を含めない。
        private const double CanvasSide=266;
        // 描画領域と移動判定領域の差分
        private double MarginX
        {
            get { return (CanvasSide - CellWidth) * scale / 2.0; }
        }
        private double MarginY
        {
            get { return (CanvasSide - CellHeight) * scale / 2.0; }
        }
        // 透明余白を考慮した移動可能領域
        private Rect GetMovementArea()
        {
            Rect work = SystemParameters.WorkArea;
            work.Inflate(MarginX, MarginY);
            // Only reserve space above the pet while the monitor is open.
            if (clickOpen)
            {
                double reserve = Math.Min(BubbleWindow.ReservedHeight, Math.Max(0, work.Height-window.Height));
                work = new Rect(work.X, work.Y+reserve, work.Width, work.Height-reserve);
            }
            return work;
        }
        private readonly RotateTransform turn=new RotateTransform();
        private readonly string[] rotationLabels={"回転なし","軽く傾ける"};
        private int rotation=1;
        private bool firstWalk=true;
        private int walkDirection = -1;
        private bool walkingEnabled;
        private readonly string[] modes = { "水平", "16方向", "マウス追跡", "マウス逃走", "自律移動" };
        // 保存済みのモード番号を維持する。旧垂直(1)・4方向(2)・8方向(3)は16方向へ移行。
        private const int Horizontal=0, SixteenWay=4, Chase=5, Flee=6, Autonomous=7;
        private readonly int[] modeIds = { Horizontal, SixteenWay, Chase, Flee, Autonomous };
        private int mode=SixteenWay;
        private double vx = -1, vy;
        private static double Bound(double n,double low,double high)
        {
            return Double.IsNaN(n)?low:Math.Max(low,Math.Min(n,high));
        }
        private void KeepVisible()
        {
            Rect r = GetMovementArea();
            window.Left = Bound(
                window.Left, r.Left, r.Right - window.Width);
            window.Top = Bound(
                window.Top, r.Top, r.Bottom - window.Height);
        }
        private void PickHeading()
        {
            if(mode==Horizontal) { vx=walkDirection; vy=0; return; }
            
            if(mode==Chase) { vx=0; vy=0; return; } // MovePet でマウスへの方向を毎回計算
            double angle=Math.PI*(firstWalk ? 10 : random.Next(16))/8.0;
            firstWalk=false;
            vx=Math.Cos(angle); vy=Math.Sin(angle);
            if(Math.Abs(vx)<0.0001) vx=0;
            if(Math.Abs(vy)<0.0001) vy=0;
        }
        private void MovePet(double elapsed)
        {
            Rect work = GetMovementArea();
            double step=walkSpeed*elapsed;
            if(!manual && mode==Chase) {
                Drawing.Point p=Forms.Control.MousePosition;
                Point local=window.PointFromScreen(new Point(p.X,p.Y));
                double dx=local.X-window.Width/2,dy=local.Y-window.Height/2;
                double distance=Math.Sqrt(dx*dx+dy*dy);
                double stop=window.Height*0.58;
                if(distance<=stop+1) { StartIdle(); return; }
                vx=dx/distance; vy=dy/distance;
                step=Math.Min(step,distance-stop);
            }
            double oldX=window.Left,oldY=window.Top;
            window.Left+=vx*step;
            window.Top+=vy*step;
            if(mode!=Chase || manual) {
                if(window.Left<work.Left || window.Left+window.Width>work.Right) vx=-vx;
                if(window.Top<work.Top || window.Top+window.Height>work.Bottom) vy=-vy;
            }
            KeepVisible();
            if(!manual && mode==Chase && oldX==window.Left && oldY==window.Top) StartIdle();
        }

        private void Orient(double elapsed)
        {
            // 左右の走り絵を切り替え、傾きは最大22.5度に抑える。
            if(Math.Abs(vx)>0.0001) walkDirection=vx>0?1:-1;
            double target=TargetAngle(rotation,vx,vy,walkDirection);
            turn.Angle=NextAngle(turn.Angle,target,elapsed);
            string facing=walkDirection>0?"right":"left";
            if(currentAnimation!=facing) SetAnimation(facing,animationLoops);
        }

        internal static double TargetAngle(int kind,double x,double y,int direction)
        {
            if(kind==0) return 0;
            double tilt=Math.Atan2(y*direction,Math.Abs(x))*180/Math.PI;
            return Bound(tilt,-22.5,22.5);
        }

        internal static double NextAngle(double from,double to,double dt)
        {
            double diff=to-from;
            double limit=540*Math.Max(0,dt);
            double result=from+Bound(diff,-limit,limit);
            return result;
        }

        private void ResetPosition()
        {
            Rect work = GetMovementArea();
            
            window.Left = work.Right - window.Width - 20;
            window.Top = work.Bottom - window.Height - 8;
        }
    }
}
