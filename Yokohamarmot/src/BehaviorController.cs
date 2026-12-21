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
            double x = (dx / size + 6) / 44;
            double y = (dy / size + 19) / 52;
            return x*x + y*y <= 1;
        }

        // 基本動作と追加動作を各1回ずつ選ぶ。視線固定用の行は対象外。
        private readonly List<string> remainingActions = new List<string>();
        private string previousAction;

        private void StartRandomAction()
        {
            if (remainingActions.Count == 0)
            {
                remainingActions.AddRange(names);
                foreach (Motion motion in extras) remainingActions.Add(motion.id);
            }

            int index = random.Next(remainingActions.Count);
            // 周回の境界でも直前と同じ動作を避ける。
            if (remainingActions.Count > 1 && remainingActions[index] == previousAction)
                index = (index + random.Next(1, remainingActions.Count)) % remainingActions.Count;

            previousAction = remainingActions[index];
            remainingActions.RemoveAt(index);
            StartAction(previousAction, 1);
        }

        // 自動抽選の走りはその場で1周。散歩・手動の走りだけが座標を更新する。
        private bool IsMoving
        {
            get { return animationLoops == -1 && (currentAnimation == "right" || currentAnimation == "left"); }
        }

        private void CheckRandomActions()
        {
            var seen = new HashSet<string>();
            string last = null;
            for (int pass = 0; pass < 3; ++pass)
            {
                seen.Clear();
                for (int i = 0; i < animations.Count; ++i)
                {
                    StartRandomAction();
                    if (!seen.Add(currentAnimation) || currentAnimation == last ||
                        animationLoops != 1 || IsMoving || manual || preview)
                        throw new InvalidOperationException("Random action: " + currentAnimation);
                    last = currentAnimation;
                }
            }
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
            if (!walkingEnabled) { StartIdle(); return; }
            manual=false; typingNow=false;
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
                timer.Stop();
                Save();
                return;
            }
            lastTickAt=DateTime.UtcNow;
            ScheduleNext();
            timer.Start();
        }

        private void ScheduleNext()
        {
            bool moving=IsMoving ||
                (mode==Chase && walkingEnabled && animationLoops==-1 && !manual && !typingNow && !preview);
            int delay=(dragging || contextMenu.IsOpen) ? 100 : TickPolicy.Delay(moving,preview && demoRow<0,
                (nextFrameAt-DateTime.UtcNow).TotalMilliseconds);
            if (glasses != null && !dragging && !contextMenu.IsOpen)
                delay = TickPolicy.Delay(false, false, (glassesNext-DateTime.UtcNow).TotalMilliseconds);
            if(timer.Interval.TotalMilliseconds!=delay)
                timer.Interval=TimeSpan.FromMilliseconds(delay);
        }

        private void OnTick(object sender, EventArgs args)
        {
            Advance();
            if(window.IsVisible) ScheduleNext();
        }

        private void Advance()
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = Math.Min(0.1, (now - lastTickAt).TotalSeconds);
            lastTickAt = now;
            if (dragging || contextMenu.IsOpen || !window.IsVisible) return;
            SavePositionIfNeeded(now);
            if (glasses != null) { AdvanceGlasses(now); return; }
            if(preview)
            {
                AdvancePreview(now);
                return;
            }
            if(!manual && typingEnabled && now<typingUntil)
            {
                // 入力イベントごとに終了時刻だけ延長し、アニメーションは途中で巻き戻さない。
                if(!typingNow) { StartAction("thinking",-1); typingNow=true; }
            }
            else if(typingNow) StartIdle();

            // 追従モードではカーソルが離れた時点で移動を再開する。
            if(!typingNow && !manual && walkingEnabled && mode==Chase && animationLoops==-1 && currentAnimation=="idle")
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
                    else { StartIdle(); return; }
                }

                animation = animations[currentAnimation];
                int duration = animation.Durations[frameIndex];
                nextFrameAt = nextFrameAt.AddMilliseconds(duration);
                if(nextFrameAt<=now) nextFrameAt=now.AddMilliseconds(duration);
            }

            if (!typingNow && IsMoving && !dragging)
            {
                MovePet(elapsed);
                if(currentAnimation=="right" || currentAnimation=="left") Orient(elapsed);
                if(!manual && mode==Chase && currentAnimation!="idle") modeDeadline=DateTime.MaxValue;
            }

            if (!typingNow && now >= modeDeadline)
            {
                if (currentAnimation == "idle") {
                    if(autoActions && (!walkingEnabled || random.Next(2)==0)) StartRandomAction();
                    else if(walkingEnabled) StartWalk();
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
