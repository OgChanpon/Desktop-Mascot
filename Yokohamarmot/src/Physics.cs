using System;
using System.Collections.Generic;

namespace CodexDesktopPet
{
    // Coordinates in WPF logical pixels. X is the pet's centre, Y is its sole.
    internal struct Ledge
    {
        internal IntPtr Id;
        internal double Left,Right,Y,Origin;
        internal Ledge(IntPtr id,double left,double right,double top,double origin)
        {
            Id=id; Left=left; Right=right; Y=top; Origin=origin;
        }
        internal bool Contains(double x) { return x>=Left && x<=Right; }
        internal double Centre { get { return (Left+Right)/2; } }
    }

    internal sealed class Flight
    {
        internal const double Gravity=1800;
        internal double X,Y,Vx,Vy,Peak;
        internal IntPtr Ignore;
        internal bool Wall;
        internal Flight(double x,double y,double vx,double vy,IntPtr ignore)
        {
            X=x; Y=Peak=y; Vx=vx; Vy=vy; Ignore=ignore;
        }

        internal static double Limit(double x,double max)
        {
            return Math.Max(-max,Math.Min(max,x));
        }

        internal static bool Jump(double x,double y,double ceiling,Ledge target,out Flight flight)
        {
            flight=null;
            double height=Math.Min(110,Math.Min(y,target.Y)-ceiling-2);
            if(height<22 || Math.Abs(target.Y-y)>220) return false;
            double apex=Math.Min(y,target.Y)-height;
            double up=Math.Sqrt(2*(y-apex)/Gravity);
            double down=Math.Sqrt(2*(target.Y-apex)/Gravity);
            double speed=(target.Centre-x)/(up+down);
            if(Math.Abs(speed)>850) return false;
            flight=new Flight(x,y,speed,-Gravity*up,IntPtr.Zero);
            return true;
        }

        internal bool Step(double dt,Ledge floor,double ceiling,List<Ledge> ledges,out Ledge landed)
        {
            landed=floor;
            // Short substeps keep a fast throw from skipping a narrow top edge.
            while(dt>0)
            {
                double h=Math.Min(dt,0.008);
                dt-=h;
                double oldY=Y,oldX=X;
                X+=Vx*h;
                if(X<floor.Left || X>floor.Right)
                {
                    X=Math.Max(floor.Left,Math.Min(floor.Right,X));
                    Vx*=-0.55;
                    if(!Wall && Math.Abs(Vx)>160 && Y>ceiling+50)
                    {
                        Vy=Math.Min(Vy,-340);
                        Wall=true;
                    }
                }
                double next=Math.Min(1200,Vy+Gravity*h);
                Y+=(Vy+next)*h/2;
                Vy=next;
                if(Y<ceiling) { Y=ceiling; Vy=Math.Max(0,Vy); }
                Peak=Math.Min(Peak,Y);
                if(Vy<0 || Y<=oldY) continue;
                foreach(Ledge p in ledges)
                {
                    if(p.Id==Ignore || p.Y<oldY || p.Y>Y || p.Y>=landed.Y) continue;
                    double at=oldX+(X-oldX)*(p.Y-oldY)/(Y-oldY);
                    if(p.Contains(at)) landed=p;
                }
                if(Y>=landed.Y)
                {
                    Y=landed.Y;
                    X=Math.Max(landed.Left,Math.Min(X,landed.Right));
                    return true;
                }
            }
            return false;
        }
    }

    internal static class PointerRules
    {
        internal static bool Head(double x,double y)
        {
            return y>=-99 && y<=-12 && Math.Abs(x)<=Math.Min(70,42+(y+99)*0.85);
        }

        internal static bool Throw(double dx,double dy,long ms,long idle)
        {
            double threshold=Math.Max(36,Math.Max(30,ms)*0.95);
            return idle>=0 && idle<=65 && ms>0 && ms<=125 && dx*dx+dy*dy>=threshold*threshold;
        }
    }

    // Compare both samples to the CURRENT pet centre so that pet motion cannot trigger surprise.
    internal sealed class Approach
    {
        private long stamp=-1, ready;
        private double x,y;
        internal bool Gentle;
        internal void Reset() { stamp=-1; Gentle=false; }
        internal bool Sample(double mx,double my,double cx,double cy,long now)
        {
            double r=Math.Sqrt((mx-cx)*(mx-cx)+(my-cy)*(my-cy));
            long dt=now-stamp;

            bool valid=stamp>=0 && dt<=200;
            double old=Math.Sqrt((x-cx)*(x-cx)+(y-cy)*(y-cy));
            if(stamp>=0 && dt<65 && !(old>=150 && r<150)) return false;
            bool fast=valid && old>=150 && r<150 && old-r>=Math.Max(48,dt*0.85);
            if(!valid || r>=165) Gentle=false;
            else if(old>=150 && r<150) Gentle=!fast && old-r<dt*0.42;
            x=mx; y=my; stamp=now;
            if(!fast || now<ready) return false;
            ready=now+10000;
            return true;
        }
    }

    internal sealed class StrokeCounter
    {
        private long start=-1;
        private double anchor;
        private int direction,strokes;
        internal void Reset() { start=-1; }
        internal bool Add(double x,long now)
        {
            if(start<0 || now-start>2500)
            {
                anchor=x; start=now; direction=strokes=0;
                return false;
            }
            double dx=x-anchor;
            if(direction!=0 && dx*direction>0) { anchor=x; return false; }
            if(Math.Abs(dx)<22) return false;
            direction=Math.Sign(dx); anchor=x;
            if(++strokes<3) return false;
            Reset();
            return true;
        }
    }
}
