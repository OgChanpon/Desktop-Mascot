using System;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CodexDesktopPet
{
    internal sealed partial class PetApplication
    {
        private bool breathing;
        private long breathStart, breathNext;
        private readonly BitmapSource[] poses=new BitmapSource[3];

        private void Breathe(bool on)
        {
            if(breathing)
            {
                petImage.Source=poses[0];
                Array.Clear(poses,0,poses.Length);
            }
            breathing=on;
            if(!on) return;
            poses[0]=(BitmapSource)petImage.Source;
            var bitmap=new FormatConvertedBitmap(poses[0],PixelFormats.Pbgra32,null,0);
            byte[] data=new byte[CellWidth*CellHeight*4];
            bitmap.CopyPixels(data,CellWidth*4,0);
            for(int i=1;i<3;i++)
            {
                poses[i]=BitmapSource.Create(CellWidth,CellHeight,bitmap.DpiX,bitmap.DpiY,
                    PixelFormats.Pbgra32,null,IdlePose.Compose(data,i),CellWidth*4);
                poses[i].Freeze();
            }
            breathStart=clock.ElapsedMilliseconds;
            UpdateBreath(0);
        }

        private void UpdateBreath(long elapsed)
        {
            int remaining;
            int stage=IdlePose.Stage(elapsed,animations["idle"].Durations,out remaining);
            if(petImage.Source!=poses[stage]) petImage.Source=poses[stage];
            breathNext=breathStart+elapsed+remaining;
        }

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
            ResumeLife();
            Breathe(false);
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
            if(glassesIndex==glasses.Frames.Length-1) return;
            SetFrame(glasses.Row, glasses.Frames[++glassesIndex]);
            if(glassesIndex==glasses.Frames.Length-1) Breathe(true);
            glassesNext = now.AddMilliseconds(glasses.Durations[glassesIndex]);
        }

        private void FinishGlasses()
        {
            if (glasses == null) return;
            glasses = null;
            Breathe(false);
            TimeSpan pause = DateTime.UtcNow - glassesStarted;
            nextFrameAt += pause;
            if (modeDeadline != DateTime.MaxValue) modeDeadline += pause;
            turn.Angle = savedAngle;
            SetFrame(savedRow, savedColumn);
            if(window.IsVisible && preview && demoMotion==null) Breathe(true);
            if (timer.IsEnabled) ScheduleNext();
        }

        private void CheckMonitorGesture()
        {
            HoldPose(9,3);
            StartGlasses();
            for (int i=0; i<animations["sunglasses"].Frames.Length; i++)
                AdvanceGlasses(glassesNext);
            if(glasses==null || glassesIndex!=glasses.Frames.Length-1 || !breathing)
                throw new InvalidOperationException("Monitor: hold");
            UpdateBreath(300);
            if(petImage.Source!=poses[1] || poses[1]==poses[0])
                throw new InvalidOperationException("Monitor: raised pose");
            UpdateBreath(510);
            if(petImage.Source!=poses[0]) throw new InvalidOperationException("Monitor: return");
            FinishGlasses();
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
