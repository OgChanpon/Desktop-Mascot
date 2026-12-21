using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading;

namespace CodexDesktopPet
{
    internal sealed class BubbleWindow : Window
    {
        private readonly TextBlock[] readings = new TextBlock[6];
        private readonly System.Windows.Shapes.Polyline tail = new System.Windows.Shapes.Polyline();
        private readonly DispatcherTimer refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        private SystemMonitor session;
        private bool busy;

        private static TextBlock Label(string text, Brush color, double size)
        {
            return new TextBlock { Text=text, Foreground=color, FontFamily=new FontFamily("Consolas"),
                FontSize=size, VerticalAlignment=VerticalAlignment.Center };
        }

        private readonly Image pet;
        internal BubbleWindow(Window owner, Image image)
        {
            pet = image;
            Owner = owner;
            Width = 292;
            Height = ReservedHeight - 3;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false;
            UseLayoutRounding = true;
            SourceInitialized += delegate {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                long style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt64();
                const long noActivate = 0x08000000;
                NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE,
                    new IntPtr(style | noActivate | NativeMethods.WS_EX_TRANSPARENT));
            };
            var green = new SolidColorBrush(Color.FromRgb(84,255,163));
            var dim = new SolidColorBrush(Color.FromRgb(131,196,165));
            var ink = new SolidColorBrush(Color.FromRgb(5,18,15));
            var grid = new Grid();
            Content = grid;
            var rows = new StackPanel();
            grid.Children.Add(new Border { Background=ink, BorderBrush=green, BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(12), Margin=new Thickness(0,11,0,11),
                Padding=new Thickness(16,10,16,8), Child=rows });
            tail.VerticalAlignment = VerticalAlignment.Bottom;
            tail.Height = 13;
            tail.Points = new PointCollection { new Point(0,1), new Point(10,13), new Point(20,1) };
            tail.Fill = ink;
            tail.Stroke = green;
            tail.HorizontalAlignment = HorizontalAlignment.Left;
            grid.Children.Add(tail);
            var title = Label(">_ YOKOHAMA SYSTEM MONITOR",green,16);
            title.FontWeight = FontWeights.Bold;
            rows.Children.Add(new Border { Child=title, BorderBrush=dim, BorderThickness=new Thickness(0,0,0,1),
                Padding=new Thickness(0,0,0,7), Margin=new Thickness(0,0,0,5) });
            string[] names = { "CPU", "MEMORY", "DISK C:", "BATTERY", "UPTIME", "WSL2" };
            for (int i=0; i<names.Length; ++i)
            {
                var row = new Grid { Height=23 };
                row.Children.Add(Label(names[i],dim,14));
                readings[i] = Label("--",green,16);
                readings[i].HorizontalAlignment = HorizontalAlignment.Right;
                row.Children.Add(readings[i]);
                rows.Children.Add(row);
            }
            refresh.Tick += delegate { Sample(); };
            Closed += delegate { StopSampling(); };
        }

        private void Sample()
        {
            if (busy || session == null) return;
            busy = true;
            SystemMonitor reader = session;
            ThreadPool.QueueUserWorkItem(delegate {
                string[] data = null;
                try { data = reader.Read(); }
                catch (Exception error) { System.Diagnostics.Trace.WriteLine(error); }
                Dispatcher.BeginInvoke(new Action(delegate {
                    busy = false;
                    if (reader != session)
                    {
                        if (session != null) Sample();
                        return;
                    }
                    for (int i=0; i<readings.Length; ++i)
                        readings[i].Text = data == null ? "--" : data[i];
                }));
            });
        }
        private void StopSampling()
        {
            refresh.Stop();
            session = null;
        }
        internal void Suspend()
        {
            StopSampling();
            if (IsVisible) Hide();
        }
        internal void Present()
        {
            Topmost = Owner.Topmost;
            Place();
            if (!IsVisible) Show();
            if (session != null) return;
            foreach (TextBlock field in readings) field.Text = "--";
            session = new SystemMonitor();
            Sample();
            refresh.Start();
        }

        internal const double ReservedHeight = 223;
        internal void Place()
        {
            Rect area = SystemParameters.WorkArea;
            double cx = Owner.Left + Owner.Width/2;
            double upper = Owner.Top + (Owner.Height - pet.Height)/2 - ReservedHeight;
            Left = Math.Max(area.Left, Math.Min(cx-Width/2, area.Right-Width));
            Top = Math.Max(area.Top, Math.Min(upper, area.Bottom-Height));
            double x = Math.Min(Width-26, Math.Max(26,cx-Left));
            tail.Margin = new Thickness(x-10,0,0,0);
        }
    }
}
