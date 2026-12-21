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
[assembly: AssemblyVersion("1.4.2.0")]

namespace CodexDesktopPet
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length>0 && args[0].StartsWith("--",StringComparison.Ordinal) && args[0]!="--self-test")
                return EventSignals.Send(EventRules.Parse(args));
            bool selfTest = Array.Exists(args, delegate(string value) { return value == "--self-test"; });
            bool created;
            string mutexName = selfTest ? "Local\\YokohamarmotSelfTest" + ProcessId() : "Local\\Yokohamarmot";
            using (Mutex mutex = new Mutex(true, mutexName, out created))
            {
                if (!created) return 0;
                try
                {
                    PetApplication pet = new PetApplication(selfTest);
                    pet.Run();
                    return 0;
                }
                catch (Exception error)
                {
                    if (selfTest)
                    {
                        Console.Error.WriteLine(error.ToString());
                        return 1;
                    }
                    MessageBox.Show(error.Message, Labels.ErrorTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                    return 1;
                }
            }
        }

        private static string ProcessId()
        {
            return System.Diagnostics.Process.GetCurrentProcess().Id.ToString();
        }
    }

    internal sealed partial class PetApplication
    {
        private readonly bool selfTest;
        private readonly string baseDirectory;
        private readonly string appName;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private Application application;
        private Window window;
        private Image petImage;
        private Forms.NotifyIcon notifyIcon;
        private DispatcherTimer selfTestTimer;
        private IntPtr windowHandle;
        private double scale;
        public PetApplication(bool selfTest)
        {
            this.selfTest = selfTest;
            baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            Dictionary<string, object> config = ReadConfig();
            appName = ReadString(config, "name", Labels.AppName);
            scale = ReadNumber(config, "scale", 0.78);
            walkSpeed = ReadNumber(config, "walkSpeed", 72.0);
            idleMin = ReadNumber(config, "idleMinSeconds", 3.0);
            idleMax = ReadNumber(config, "idleMaxSeconds", 7.0);
            walkMin = ReadNumber(config, "walkMinSeconds", 4.0);
            walkMax = ReadNumber(config, "walkMaxSeconds", 9.0);
            lookRadius = ReadNumber(config, "cursorLookRadius", 460.0);
            walkingEnabled = ReadBool(config, "startWalking", true);
            BuildAnimations();
            gesturesPool.AddRange(names);
            foreach (Motion motion in extras) gesturesPool.Add(motion.id);
            RegisterReactions();
            BuildWindow(LoadAtlas(), ReadBool(config, "alwaysOnTop", true));
            BuildTrayIcon();
            Restore();
            BuildMenus();
        }

        public void Run()
        {
            application = new Application();
            application.ShutdownMode = ShutdownMode.OnMainWindowClose;
            application.MainWindow = window;
            application.SessionEnding += delegate { Save(); };
            StartIdle();
            window.IsVisibleChanged += VisibilityChanged;
            timer.Tick += OnTick;


            window.Show();
            SetupMonitor();
            HwndSource.FromHwnd(windowHandle).AddHook(InputMessage);
            if(trayClickThroughItem.Checked) SetClickThrough(true);
            if(typingEnabled) SetKeyboard(true);
            SetupEvents();
            if (selfTest)
            {
                window.Opacity = 0.0;
                CheckRandomActions();
                CheckShuffle();
                CheckMonitorGesture();
                CheckLife();
                CheckEventActions();
                for(int r=0;r<TrackCount;r++)
                    for(int c=0;c<Count(r);c++) SetFrame(r,TrackFrame(r,c));
                SetFrame(0,0);
                selfTestTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                selfTestTimer.Tick += delegate
                {
                    selfTestTimer.Stop();
                    window.Close();
                };
                selfTestTimer.Start();
            }
            application.Run();
        }

        private void BuildWindow(BitmapSource atlas, bool topmost)
        {
            hasLookDirections = HasVisiblePixels(atlas, new Int32Rect(0, 9 * CellHeight, 8 * CellWidth, 2 * CellHeight));
            mainAtlas = atlas;
            window = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                SnapsToDevicePixels = true,
                Focusable = false,
                Topmost = topmost,
                Title = appName,
                Width = CanvasSide * scale,
                Height = CanvasSide * scale
            };
            var transforms=new TransformGroup();
            transforms.Children.Add(poseSize);
            transforms.Children.Add(turn);
            transforms.Children.Add(poseLift);
            petImage = new Image {
                Stretch=Stretch.Fill, Width=CellWidth*scale, Height=CellHeight*scale,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center,
                RenderTransformOrigin=new Point(0.5,0.5), RenderTransform=transforms
            };
            RenderOptions.SetBitmapScalingMode(petImage, BitmapScalingMode.HighQuality);
            var surface = new Grid();
            surface.Children.Add(petImage);
            window.Content = surface;

            window.SourceInitialized += delegate
            {
                windowHandle = new WindowInteropHelper(window).Handle;
            };
            window.MouseLeftButtonDown += OnMouseLeftButtonDown;
            window.MouseMove += PointerMove;
            window.MouseLeave += delegate { if(!pressing) LeaveHead(); };
            window.MouseLeftButtonUp += delegate { ReleasePointer(true); };
            window.LostMouseCapture += delegate { ReleasePointer(false); };
            window.Closed += OnClosed;
        }

        private void OnClosed(object sender, EventArgs args)
        {
            Save();
            window.Cursor=null;
            hands.Dispose();
            StopEvents();
            CancelMonitorClick();
            window.IsVisibleChanged -= VisibilityChanged;
            timer.Stop();
            if (selfTestTimer != null) selfTestTimer.Stop();
            if (notifyIcon != null) { notifyIcon.Visible = false; notifyIcon.Dispose(); }
        }

        private void ToggleVisibility()
        {
            if (window.IsVisible) window.Hide(); else window.Show();
        }

        private void SetScale(double newScale)
        {
            double center = window.Left + window.Width / 2.0;
            double bottom = window.Top + window.Height;
            scale = newScale;
            scanAt=0;
            ApplyPose(shownRow,shownColumn);
            window.Width = window.Height = CanvasSide * newScale;
            petImage.Width = CellWidth * newScale;
            petImage.Height = CellHeight * newScale;
            window.Left = center - window.Width / 2.0;
            window.Top = bottom - window.Height;
            UpdateTraySizeChecks();
        }
    }
}
