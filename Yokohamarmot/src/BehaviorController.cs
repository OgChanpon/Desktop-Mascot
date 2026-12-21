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
        private readonly Random random = new Random();
        private readonly double idleMin;
        private readonly double idleMax;
        private readonly double walkMin;
        private readonly double walkMax;
        private readonly double lookRadius;
        private DateTime modeDeadline;
        private DateTime lastTickAt;
        // カーソルが顔や胸の中央に重なるときは、方向を計算せず正面を向く。
        internal static bool FacesCursor(double dx, double dy, double size)
        {
            if(PointerRules.Head(dx/size,dy/size)) return true;
            double x = (dx / size + 6) / 44;
            double y = (dy / size + 19) / 52;
            return x*x + y*y <= 1;
        }

        private int gestureLevel=1;
        private long nextGesture;
        private readonly List<string> gesturesPool=new List<string>();

        private void ScheduleGesture()
        {
            nextGesture=GesturePolicy.Next(random,gestureLevel,clock.ElapsedMilliseconds);
        }
        private void StartRandomAction()
        {
            StartAction(GesturePolicy.Pick(random,gesturesPool),1);
            ScheduleGesture();
        }

        // 自動抽選の走りはその場で1周。散歩・手動の走りだけが座標を更新する。
        private bool IsMoving
        {
            get { return animationLoops == -1 && (currentAnimation == "right" || currentAnimation == "left"); }
        }

        private void CheckRandomActions()
        {
            var seen=new HashSet<string>();
            foreach (string id in gesturesPool)
            {
                if (!seen.Add(id) || !animations.ContainsKey(id)) throw new InvalidOperationException(id);
                StartAction(id,1);
                if (IsMoving || manual || preview) throw new InvalidOperationException(id);
            }
            if (seen.Count!=32) throw new InvalidOperationException("Motion count");
            StartIdle();
        }

        private void StartIdle()
        {
            manual=false; typingNow=false;
            SetAnimation("idle", -1);
            modeDeadline = DateTime.UtcNow.AddSeconds(RandomDuration(idleMin, idleMax));
        }

        private void StartWalk()
        {
            if (!walkingEnabled || clock.ElapsedMilliseconds<placedUntil) { StartIdle(); return; }
            manual=false; typingNow=false;
            if(mode==Flee) { StartIdle(); return; }
            if(mode==Autonomous) { PickTrip(); return; }
            PickHeading();
            if(vx!=0) walkDirection=vx>0?1:-1;
            SetAnimation(walkDirection > 0 ? "right" : "left", -1);
            modeDeadline = DateTime.UtcNow.AddSeconds(RandomDuration(walkMin, walkMax));
        }

        private void StartAction(string name, int loops)
        {
            manual=false; typingNow=false;
            SetAnimation(name, loops);
            modeDeadline = DateTime.MaxValue;
        }

        private double RandomDuration(double minimum, double maximum)
        {
            return minimum + random.NextDouble() * Math.Max(0.1, maximum - minimum);
        }

        private bool manual;
        private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            if (!window.IsVisible)
            {
                LeaveHead();
                approach.Reset();
                Breathe(false);
                timer.Stop();
                Save();
                return;
            }
            if(preview && demoMotion==null && life==Life.Free) Breathe(true);
            PlanDrop();
            ScheduleGesture();
            lastTickAt=DateTime.UtcNow;
            ScheduleNext();
            timer.Start();
        }

        private void ScheduleNext()
        {
            bool moving=IsMoving ||
                (mode==Chase && walkingEnabled && animationLoops==-1 && !manual && !typingNow && !preview);
            int delay=(dragging || contextMenu.IsOpen) ? 100 : TickPolicy.Delay(moving,preview && demoMotion==null,
                (nextFrameAt-DateTime.UtcNow).TotalMilliseconds);
            if (glasses != null && !dragging && !contextMenu.IsOpen)
                delay = TickPolicy.Delay(false, false, (glassesNext-DateTime.UtcNow).TotalMilliseconds);
            if(life!=Life.Free && !contextMenu.IsOpen) delay=20;
            if(breathing) delay=(int)Math.Max(10,Math.Min(320,breathNext-clock.ElapsedMilliseconds));
            if(timer.Interval.TotalMilliseconds!=delay)
                timer.Interval=TimeSpan.FromMilliseconds(delay);
        }

        private void OnTick(object sender, EventArgs args)
        {
            if(breathing && clock.ElapsedMilliseconds>=breathNext) UpdateBreath(clock.ElapsedMilliseconds-breathStart);
            Advance();
            if(window.IsVisible) ScheduleNext();
        }

        private void Advance()
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = Math.Min(0.1, (now - lastTickAt).TotalSeconds);
            lastTickAt = now;
            if (contextMenu.IsOpen || !window.IsVisible || (pressing && !dragging) || clickDelay.IsEnabled) return;
            elapsed=Math.Max(0,elapsed);
            if(dragging) { if(life==Life.Held) Cycle(elapsed); return; }
            SavePositionIfNeeded(now);
            if (glasses != null) { AdvanceGlasses(now); return; }
            TrackPlacement();
            if(Interact()) return;
            if(life!=Life.Free)
            {
                if(life==Life.Travel || life==Life.Visit || life==Life.Escape || life==Life.Ground)
                {
                    PlayPending();
                    if(life!=Life.Free && typingEnabled && now<typingUntil) ResumeLife();
                }
                if(life!=Life.Free) { StepLife(elapsed); return; }
            }
            if(preview)
            {
                AdvancePreview(now);
                return;
            }
            PlayPending();
            if(!manual && typingEnabled && now<typingUntil && !eventPlaying)
            {
                string target=inputRate.Fast(clock.ElapsedMilliseconds) ? "fast-typing" : "thinking";
                if(!typingNow || currentAnimation!=target) { StartAction(target,-1); typingNow=true; }
            }
            else if(typingNow) StartIdle();

            if(TryLife()) return;
            if(!manual && !typingNow && !eventPlaying && animationLoops==-1 &&
               clock.ElapsedMilliseconds>=nextGesture)
                StartRandomAction();

            // 追従モードではカーソルが離れた時点で移動を再開する。
            if(clock.ElapsedMilliseconds>=placedUntil && !typingNow && !manual && walkingEnabled && mode==Chase && animationLoops==-1 && currentAnimation=="idle")
            {
                Drawing.Point cursor=Forms.Control.MousePosition;
                Point relative=window.PointFromScreen(new Point(cursor.X,cursor.Y));
                if((relative-new Point(window.Width/2,window.Height/2)).Length>window.Height*0.75)
                    StartWalk();
            }
            if (now >= nextFrameAt)
            {
                Animation animation = animations[currentAnimation];
                frameIndex++;
                if (frameIndex >= animation.Frames.Length)
                {
                    if (animationLoops == -1) frameIndex = 0;
                    else if (animationLoops > 1) { animationLoops--; frameIndex = 0; }
                    else
                    {
                        if(currentAnimation=="hello" && walkingEnabled && mode==SixteenWay) StartWalk();
                        else StartIdle();
                        return;
                    }
                }

                animation = animations[currentAnimation];
                int duration = animation.Durations[frameIndex];
                nextFrameAt = nextFrameAt.AddMilliseconds(duration);
                if(nextFrameAt<=now) nextFrameAt=now.AddMilliseconds(duration);
            }

            if (!typingNow && IsMoving && !dragging && clock.ElapsedMilliseconds>=placedUntil)
            {
                MovePet(elapsed);
                if(currentAnimation=="right" || currentAnimation=="left") Orient(elapsed);
                if(!manual && mode==Chase && currentAnimation!="idle") modeDeadline=DateTime.MaxValue;
            }

            if (!typingNow && clock.ElapsedMilliseconds>=placedUntil && now >= modeDeadline)
            {
                if (currentAnimation == "idle") {
                    if(walkingEnabled) StartWalk();
                    else StartIdle();
                }
                else if (currentAnimation == "left" || currentAnimation == "right") StartIdle();
            }

            if (!manual && follow && animationLoops == -1 && hasLookDirections && currentAnimation == "idle" && !contextMenu.IsOpen)
            {
                System.Drawing.Point mouse = Forms.Control.MousePosition;
                Point local = window.PointFromScreen(new Point(mouse.X, mouse.Y));
                double dx = local.X - window.Width / 2.0;
                double dy = local.Y - window.Height / 2.0;
                if (Math.Sqrt(dx * dx + dy * dy) <= lookRadius)
                {
                    if (FacesCursor(dx, dy, scale))
                    {
                        SetFrame(0, 6);
                        return;
                    }
                    double angle = Math.Atan2(dx, -dy) * 180.0 / Math.PI;
                    if (angle < 0) angle += 360.0;
                    int index = ((int)Math.Round(angle / 22.5)) % 16;
                    SetFrame(index < 8 ? 9 : 10, index % 8);
                    return;
                }
            }
            if(!preview)
            {
                var active=animations[currentAnimation];
                SetFrame(active.Row,active.Frames[frameIndex]);
            }
        }
    }
}
