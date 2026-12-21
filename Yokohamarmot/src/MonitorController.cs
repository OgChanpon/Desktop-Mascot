using System;
using System.Windows.Threading;

namespace CodexDesktopPet
{
    internal sealed partial class PetApplication
    {
        private BubbleWindow monitor;
        private bool clickOpen;
        private readonly DispatcherTimer clickDelay = new DispatcherTimer();

        private void SetupMonitor()
        {
            clickDelay.Interval = TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime);
            clickDelay.Tick += delegate {
                clickDelay.Stop();
                clickOpen = !clickOpen;
                UpdateMonitor();
                if (clickOpen) StartGlasses();
                else FinishGlasses();
            };
            window.IsVisibleChanged += delegate {
                if (!window.IsVisible) CancelMonitorClick();
                UpdateMonitor();
            };
            window.LocationChanged += delegate { MoveMonitor(); };
            window.SizeChanged += delegate { MoveMonitor(); };
            UpdateMonitor();
        }

        private void CancelMonitorClick()
        {
            clickDelay.Stop();
            clickOpen = false;
            FinishGlasses();
        }
        // Pause the current pose without changing the manual loop or the demo cursor.
        private Animation glasses;
        private int glassesIndex, savedRow, savedColumn;
        private double savedAngle;
        private DateTime glassesStarted, glassesNext;

        private void StartGlasses()
        {
            savedRow = shownRow;
            savedColumn = shownColumn;
            savedAngle = turn.Angle;
            turn.Angle = 0;
            glasses = animations["sunglasses"];
            glassesIndex = 0;
            SetFrame(glasses.Row, glasses.Frames[0]);
            glassesStarted = DateTime.UtcNow;
            glassesNext = glassesStarted.AddMilliseconds(glasses.Durations[0]);
            ScheduleNext();
        }

        private void AdvanceGlasses(DateTime now)
        {
            if (now < glassesNext) return;
            if (++glassesIndex >= glasses.Frames.Length) { FinishGlasses(); return; }
            SetFrame(glasses.Row, glasses.Frames[glassesIndex]);
            glassesNext = now.AddMilliseconds(glasses.Durations[glassesIndex]);
        }

        private void FinishGlasses()
        {
            if (glasses == null) return;
            glasses = null;
            TimeSpan pause = DateTime.UtcNow - glassesStarted;
            nextFrameAt += pause;
            if (modeDeadline != DateTime.MaxValue) modeDeadline += pause;
            turn.Angle = savedAngle;
            SetFrame(savedRow, savedColumn);
            if (timer.IsEnabled) ScheduleNext();
        }

        private void CheckMonitorGesture()
        {
            HoldPose(9,3);
            StartGlasses();
            for (int i=0; i<animations["sunglasses"].Frames.Length; i++)
                AdvanceGlasses(glassesNext);
            if (glasses != null || !preview || shownRow != 9 || shownColumn != 3)
                throw new InvalidOperationException("Monitor: fixed gaze");
            StartAction("guitar", -1);
            manual = true;
            int row = shownRow, column = shownColumn;
            StartGlasses();
            FinishGlasses();
            if (!manual || currentAnimation != "guitar" || animationLoops != -1 ||
                shownRow != row || shownColumn != column)
                throw new InvalidOperationException("Monitor: manual loop");
            StartIdle();
        }

        private void MoveMonitor()
        {
            if (monitor != null && monitor.IsVisible) monitor.Place();
        }
        private void UpdateMonitor()
        {
            bool show = window.IsVisible && clickOpen && !trayClickThroughItem.Checked;
            if (!show)
            {
                if (monitor != null) monitor.Suspend();
                RefreshPolling(false);
                return;
            }
            if (monitor == null) monitor = new BubbleWindow(window, petImage);
            KeepVisible();
            monitor.Present();
            RefreshPolling(false);
        }
    }
}
