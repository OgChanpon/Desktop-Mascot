using System;
using System.Windows;

namespace CodexDesktopPet
{
    internal sealed partial class PetApplication
    {
        private enum Life { Free, Held, Surprise, Air, Land, Ground, Hop, Travel, Visit, Escape, Cuddle }
        private Life life;
        private Flight flight;
        private Ledge support;
        private double offset, age, stay, hopBase;
        private bool bigFall, jumped;
        private int priorRow, priorCol;
        private double priorAngle;
        private DateTime pausedAt;
        private long dropAt, escapeReady;
        private Point target;
        private int goal=-1;
        private string clip;
        private int clipIndex;
        private double remainingMs;

        private void PlanDrop() { dropAt=clock.ElapsedMilliseconds+random.Next(45000,120001); }

        // Overlay motion preserves the manual loop and shuffle cursor underneath.
        private void Enter(Life next,string id)
        {
            if(life==Life.Free)
            {
                priorRow=shownRow; priorCol=shownColumn; priorAngle=turn.Angle;
                pausedAt=DateTime.UtcNow;
                jumped=false;
                Breathe(false);
            }
            life=next;
            age=0;
            turn.Angle=0;
            PlayClip(id);
            ScheduleNext();
        }

        private void PlayClip(string id)
        {
            clip=id;
            clipIndex=0;
            Animation a=animations[id];
            remainingMs=a.Durations[0];
            SetFrame(a.Row,a.Frames[0]);
        }

        private bool Cycle(double dt)
        {
            remainingMs-=dt*1000;
            if(remainingMs>0) return false;
            Animation a=animations[clip];
            clipIndex=(clipIndex+1)%a.Frames.Length;
            remainingMs+=a.Durations[clipIndex];
            SetFrame(a.Row,a.Frames[clipIndex]);
            return clipIndex==0;
        }

        private void ResumeLife()
        {
            if(life==Life.Free) return;
            life=Life.Free;
            if(!preview && !manual && !eventPlaying && !typingNow)
            {
                StartIdle();
                return;
            }
            nextFrameAt+=DateTime.UtcNow-pausedAt;
            turn.Angle=priorAngle;
            SetFrame(priorRow,priorCol);
            if(preview && demoMotion==null) Breathe(true);
        }

        private void Drop(double dx,double dy,IntPtr ignore)
        {
            PlanDrop();
            scanAt=0;
            flight=new Flight(CentreX,SoleY,dx,dy,ignore);
            Enter(Life.Air,dy<0?"jump":"fall");
        }

        private void Attach(Ledge ledge)
        {
            support=ledge;
            offset=CentreX-ledge.Origin;
        }

        private bool FollowSupport()
        {
            if(support.Id==IntPtr.Zero) support=Floor;
            else
            {
                ScanPlatforms();
                foreach(Ledge p in platforms)
                {
                    if(p.Id!=support.Id || !p.Contains(p.Origin+offset)) continue;
                    support=p;
                    Put(p.Origin+offset,p.Y);
                    return true;
                }
                Drop(0,0,support.Id);
                return false;
            }
            Put(CentreX,support.Y);
            return true;
        }

        private void WalkOnTop(double dt)
        {
            if(!FollowSupport()) return;
            if(age>=stay)
            {
                if(!jumped)
                {
                    ScanPlatforms();
                    foreach(Ledge p in platforms)
                    {
                        Flight f;
                        if(p.Id==support.Id || !Flight.Jump(CentreX,SoleY,Ceiling,p,out f)) continue;
                        f.Ignore=support.Id;
                        flight=f;
                        jumped=true;
                        Enter(Life.Air,"jump");
                        return;
                    }
                }
                hopBase=SoleY;
                Enter(Life.Hop,"jump");
                return;
            }
            double x=CentreX+walkDirection*walkSpeed*dt;
            if(!support.Contains(x))
            {
                if(support.Id!=IntPtr.Zero && random.Next(5)==0)
                {
                    Drop(walkDirection*walkSpeed,0,support.Id);
                    return;
                }
                walkDirection=-walkDirection;
                x=Bound(x,support.Left,support.Right);
                PlayClip(RunClip);
            }
            Put(x,support.Y);
            offset=x-support.Origin;
        }

        private string RunClip { get { return walkDirection>0?"right":"left"; } }

        private void Drive(Vector delta,double distance,double dt)
        {
            if(delta.Length<0.01) return;
            delta.Normalize();
            if(Math.Abs(delta.X)>0.01) walkDirection=Math.Sign(delta.X);
            if(clip!=RunClip) PlayClip(RunClip);
            turn.Angle=NextAngle(turn.Angle,TargetAngle(rotation,delta.X,delta.Y,walkDirection),dt);
            Put(CentreX+delta.X*distance,SoleY+delta.Y*distance);
        }

        private void PickTrip()
        {
            ScanPlatforms();
            int count=platforms.Count>0?4:3;
            int pick=random.Next(count);
            goal=pick==goal?(pick+1)%count:pick;
            Ledge floor=Floor;
            if(goal==3)
            {
                support=platforms[random.Next(platforms.Count)];
                target=new Point(support.Centre,support.Y);
            }
            else if(goal==2)
            {
                Point mouse=CursorDip();
                target=new Point(Bound(mouse.X+(mouse.X>floor.Centre?-120:120)*scale,floor.Left,floor.Right),
                    Bound(mouse.Y+96*scale,Ceiling,floor.Y));
            }
            else target=new Point(CentreX>floor.Centre?floor.Left:floor.Right,goal==0?floor.Y:Ceiling);
            Enter(Life.Travel,RunClip);
        }

        private void Travel(double dt)
        {
            Vector delta=target-new Point(CentreX,SoleY);
            double step=walkSpeed*dt;
            if(clock.ElapsedMilliseconds>=dropAt && SoleY<Floor.Y-35)
            {
                Enter(Life.Surprise,"panic");
                PlanDrop();
                return;
            }
            if(delta.Length>step) { Drive(delta,step,dt); return; }
            Put(target.X,target.Y);
            if(goal==3) Attach(support);
            Enter(Life.Visit,goal==0?"coffee":goal==1?"check-watch":goal==2?"wave":"review");
        }

        private void Visit(bool done)
        {
            if(goal==3 && !FollowSupport()) return;
            if(!done) return;
            if(clip=="coffee") PlayClip("stretch");
            else if(clip=="check-watch") PlayClip("ramen");
            else if(clip=="ramen") PlayClip("victory");
            else if(goal==3) { stay=4; Enter(Life.Ground,RunClip); }
            else ResumeLife();
        }

        private Vector Away(Point mouse)
        {
            return new Point(CentreX,SoleY-96*scale)-mouse;
        }

        private bool TryLife()
        {
            if(clock.ElapsedMilliseconds<placedUntil || !walkingEnabled || manual || typingNow || eventPlaying || animationLoops!=-1) return false;
            long now=clock.ElapsedMilliseconds;
            if(now>=dropAt && SoleY<Floor.Y-35)
            {
                Enter(Life.Surprise,"panic");
                PlanDrop();
                return true;
            }
            if(mode==Flee)
            {
                Point mouse=CursorDip();
                if(now>=escapeReady && Away(mouse).Length<150 && !onHead && !(petting && approach.Gentle))
                {
                    Enter(Life.Escape,RunClip);
                    return true;
                }
            }
            if(mode==Autonomous && DateTime.UtcNow>=modeDeadline)
            {
                PickTrip();
                return true;
            }
            return false;
        }

        private void CheckLife()
        {
            for(int i=0;i<3;i++)
                if(hands.Get(i)==System.Windows.Input.Cursors.Hand)
                    throw new InvalidOperationException("Hand cursor "+i);
            bool previousRide=rideWindows;
            double x=CentreX,y=SoleY;
            rideWindows=false;
            HoldPose(9,3);
            Put(Floor.Centre,Ceiling);
            Enter(Life.Held,"dangling");
            Drop(0,0,IntPtr.Zero);
            for(int i=0;i<300 && life!=Life.Free;i++) StepLife(0.02);
            if(life!=Life.Free || Math.Abs(SoleY-Floor.Y)>2 || !preview || shownRow!=9 || shownColumn!=3)
                throw new InvalidOperationException("Drag and restore");
            StartIdle();
            Put(Floor.Centre,(Ceiling+Floor.Y)/2);
            double placed=SoleY;
            Enter(Life.Held,"dangling");
            PlacePet();
            if(life!=Life.Free || Math.Abs(SoleY-placed)>2 || placedUntil<=clock.ElapsedMilliseconds)
                throw new InvalidOperationException("Gentle placement");
            placedUntil=0;
            PickTrip();
            for(int i=0;i<10000 && life!=Life.Free;i++) StepLife(0.1);
            if(life!=Life.Free) throw new InvalidOperationException("Trip did not finish");
            Put(x,y);
            rideWindows=previousRide;
            StartIdle();
        }

        private void StepLife(double dt)
        {
            age+=dt;
            bool done=Cycle(dt);
            switch(life)
            {
                case Life.Cuddle:
                    if(clock.ElapsedMilliseconds>=petUntil)
                    {
                        escapeReady=clock.ElapsedMilliseconds+2000;
                        ResumeLife();
                        LeaveHead();
                    }
                    return;
                case Life.Held: return;
                case Life.Surprise:
                    if(done) Drop(0,0,IntPtr.Zero);
                    return;
                case Life.Air:
                    ScanPlatforms();
                    Ledge landed;
                    bool hit=flight.Step(dt,Floor,Ceiling,platforms,out landed);
                    Put(flight.X,flight.Y);
                    if(hit)
                    {
                        Attach(landed);
                        bigFall=flight.Y-flight.Peak>450;
                        if(flight.Y-flight.Peak<12) { ResumeLife(); return; }
                        Enter(Life.Land,"land");
                    }
                    else if(flight.Vy>=0 && clip=="jump") PlayClip("fall");
                    else if(flight.Y-flight.Peak>400 && clip=="fall") PlayClip("panic");
                    return;
                case Life.Land:
                    if(!FollowSupport() || !done) return;
                    if(bigFall && clip=="land" && walkingEnabled && !manual && !preview)
                    { PlayClip("sad"); return; }
                    if(!walkingEnabled || manual || preview || eventPlaying || typingNow)
                    { ResumeLife(); return; }
                    stay=RandomDuration(3,6);
                    Enter(Life.Ground,RunClip);
                    return;
                case Life.Ground: WalkOnTop(dt); return;
                case Life.Hop:
                    Put(CentreX,hopBase-95*(1-Math.Pow(1-Math.Min(age/0.48,1),2)));
                    if(age>=0.48) ResumeLife();
                    return;
                case Life.Travel: Travel(dt); return;
                case Life.Visit: Visit(done); return;
                case Life.Escape:
                    Vector away=Away(CursorDip());
                    if(clip=="panic" && age<0.55) return;
                    if(away.Length>195 || age>2.6)
                    {
                        escapeReady=clock.ElapsedMilliseconds+2300;
                        ResumeLife();
                        return;
                    }
                    double speed=walkSpeed*(away.Length<50?1.6:1.3);
                    if(away.Length<1) away=new Vector(1,0);
                    if((CentreX<=Floor.Left+1 && away.X<0) || (CentreX>=Floor.Right-1 && away.X>0)) away.X=0;
                    if((SoleY<=Ceiling+1 && away.Y<0) || (SoleY>=Floor.Y-1 && away.Y>0)) away.Y=0;
                    if(away.Length<0.01) away=new Vector(CentreX<Floor.Centre?1:-1,0);
                    Drive(away,speed*dt,dt);
                    return;
            }
        }
    }
}
