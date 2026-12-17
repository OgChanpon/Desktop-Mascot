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
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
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

    internal static class Labels
    {
        public const string AppName = "\u30cf\u30c3\u30ab\u30fc\u30e8\u30b3\u30cf\u30de\u30fc\u30e2\u30c3\u30c8";
        public const string ErrorTitle = "\u8d77\u52d5\u30a8\u30e9\u30fc";
        public const string AutomaticWalking = "\u81ea\u52d5\u3067\u6b69\u304f";
        public const string AlwaysOnTop = "\u5e38\u306b\u6700\u524d\u9762";
        public const string ClickThrough = "\u30af\u30ea\u30c3\u30af\u900f\u904e";
        public const string Wave = "\u30d4\u30fc\u30b9";
        public const string Jump = "\u30b8\u30e3\u30f3\u30d7";
        public const string Think = "\u30bf\u30a4\u30d4\u30f3\u30b0";
        public const string Wait = "\u304a\u9858\u3044";
        public const string Oops = "\u7d76\u53eb\u30fb\u3057\u3087\u3093\u307c\u308a";
        public const string Review = "\u30ec\u30d3\u30e5\u30fc";
        public const string Size = "\u30b5\u30a4\u30ba";
        public const string ResetPosition = "\u4f4d\u7f6e\u3092\u623b\u3059";
        public const string ShowHide = "\u8868\u793a\u5207\u66ff";
        public const string Exit = "\u7d42\u4e86";

        public static string SizePercent(int percent)
        {
            return percent.ToString() + "%";
        }
    }

    internal sealed class Animation
    {
        public int Row;
        public int[] Frames;
        public int[] Durations;
    }

    internal sealed class PetApplication
    {
        private const int CellWidth = 192;
        private const int CellHeight = 208;

        private readonly bool selfTest;
        private readonly string baseDirectory;
        private readonly string appName;
        private readonly Dictionary<string, Animation> animations = new Dictionary<string, Animation>();
        private readonly Random random = new Random();
        private readonly BitmapSource[,] frames = new BitmapSource[11, 8];
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly double walkSpeed;
        private readonly double idleMin;
        private readonly double idleMax;
        private readonly double walkMin;
        private readonly double walkMax;
        private readonly double lookRadius;

        private Application application;
        private Window window;
        private Image petImage;
        private Forms.NotifyIcon notifyIcon;
        private ContextMenu contextMenu;
        private Forms.ToolStripMenuItem trayWalkingItem;
        private Forms.ToolStripMenuItem trayTopmostItem;
        private Forms.ToolStripMenuItem trayClickThroughItem;
        private readonly List<Forms.ToolStripMenuItem> traySizeItems = new List<Forms.ToolStripMenuItem>();
        private DispatcherTimer selfTestTimer;
        private IntPtr windowHandle;
        private string currentAnimation = "idle";
        private int frameIndex;
        private int animationLoops = -1;
        private int walkDirection = -1;
        private bool walkingEnabled;
        private bool hasLookDirections;
        private bool dragging;
        private double scale;
        private DateTime nextFrameAt;
        private DateTime modeDeadline;
        private DateTime lastTickAt;
        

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
            BuildWindow(LoadAtlas());
            BuildMenus();
            BuildTrayIcon();
        }

        public void Run()
        {
            application = new Application();
            application.ShutdownMode = ShutdownMode.OnMainWindowClose;
            application.MainWindow = window;
            ResetPosition();
            StartIdle();
            timer.Interval = TimeSpan.FromMilliseconds(20);
            timer.Tick += OnTick;
            timer.Start();

            window.Show();
            if (selfTest)
            {
                window.Opacity = 0.0;
                for(int r=0;r<11;r++)
                    for(int c=0;c<Count(r);c++) SetFrame(r,c);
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

        private void BuildAnimations()
        {
            animations["idle"] = new Animation { Row = 0, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 280, 110, 110, 140, 140, 320 } };
            animations["right"] = new Animation { Row = 1, Frames = new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, Durations = new[] { 120, 120, 120, 120, 120, 120, 120, 220 } };
            animations["left"] = new Animation { Row = 2, Frames = new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, Durations = new[] { 120, 120, 120, 120, 120, 120, 120, 220 } };
            animations["wave"] = new Animation { Row = 3, Frames = new[] { 0, 1, 2, 3 }, Durations = new[] { 140, 140, 140, 280 } };
            animations["jump"] = new Animation { Row = 4, Frames = new[] { 0, 1, 2, 3, 4 }, Durations = new[] { 140, 140, 140, 140, 280 } };
            animations["failed"] = new Animation { Row = 5, Frames = new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, Durations = new[] { 140, 140, 140, 140, 140, 140, 140, 240 } };
            animations["waiting"] = new Animation { Row = 6, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 150, 150, 150, 150, 150, 260 } };
            animations["thinking"] = new Animation { Row = 7, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 120, 120, 120, 120, 120, 220 } };
            animations["review"] = new Animation { Row = 8, Frames = new[] { 0, 1, 2, 3, 4, 5 }, Durations = new[] { 150, 150, 150, 150, 150, 280 } };
        }

        private void BuildWindow(BitmapSource atlas)
        {
            hasLookDirections = HasVisiblePixels(atlas, new Int32Rect(0, 9 * CellHeight, 8 * CellWidth, 2 * CellHeight));
            for (int row = 0; row < 11; row++)
            {
                for (int column = 0; column < 8; column++)
                {
                    CroppedBitmap crop = new CroppedBitmap(atlas, new Int32Rect(column * CellWidth, row * CellHeight, CellWidth, CellHeight));
                    crop.Freeze();
                    frames[row, column] = crop;
                }
            }

            window = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                SnapsToDevicePixels = true,
                Focusable = false,
                Topmost = ReadBool(ReadConfig(), "alwaysOnTop", true),
                Title = appName,
                Width = CellWidth * scale,
                Height = CellHeight * scale
            };
            petImage = new Image { Stretch = Stretch.Fill, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(petImage, BitmapScalingMode.HighQuality);
            window.Content = petImage;

            window.SourceInitialized += delegate
            {
                windowHandle = new WindowInteropHelper(window).Handle;
            };
            window.MouseLeftButtonDown += OnMouseLeftButtonDown;
            window.Closed += OnClosed;
        }

        private static bool HasVisiblePixels(BitmapSource source, Int32Rect area)
        {
            FormatConvertedBitmap converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0.0);
            int stride = area.Width * 4;
            byte[] pixels = new byte[stride * area.Height];
            converted.CopyPixels(area, pixels, stride, 0);
            for (int index = 3; index < pixels.Length; index += 4)
            {
                if (pixels[index] != 0) return true;
            }
            return false;
        }

        private bool preview, follow = true, autoActions = true;
        private int demoRow, demoCol;
        private static readonly string[] names = { "idle","right","left","wave","jump","failed","waiting","thinking","review" };

        private int Count(int row)
        {
            if (row == 0) return 7;
            return row < 9 ? animations[names[row]].Frames.Length : 8;
        }

        private void Preview(int row, bool play)
        {
            StartIdle();
            preview = true;
            demoRow = play ? row : -1;
            demoCol = 0;
            SetFrame(row, 0);
            nextFrameAt = DateTime.UtcNow.AddMilliseconds(240);
        }

        private void BuildMenus()
        {
            contextMenu = new ContextMenu();
            window.ContextMenu = contextMenu;
            MenuItem resume = Item("自動に戻す");
            resume.Click += delegate { StartIdle(); };
            contextMenu.Items.Add(resume);
            MenuItem demo = Item("全74コマを順番に再生");
            demo.Click += delegate { Preview(0, true); };
            contextMenu.Items.Add(demo);
            MenuItem neutral = Item("正面で静止");
            neutral.Click += delegate { Preview(0, false); SetFrame(0,6); };
            contextMenu.Items.Add(neutral);
            MenuItem motions = Item("動作を選ぶ");
            contextMenu.Items.Add(motions);
            string[] titles = { "まばたき", "右に走る", "左に走る", Labels.Wave, Labels.Jump, Labels.Oops, Labels.Wait, Labels.Think, Labels.Review };
            for(int i=0; i<9; i++)
            {
                int row=i;
                MenuItem item=Item(titles[i]);
                motions.Items.Add(item);
                item.Click += delegate {
                    if(row==1 || row==2) walkDirection = row==1 ? 1 : -1;
                    StartAction(names[row], row==4 || row==5 ? 1 : 3);
                };
            }
            MenuItem looks = Item("視線を固定");
            contextMenu.Items.Add(looks);
            string[] compass = "上 上やや右 右上 右やや上 右 右やや下 右下 下やや右 下 下やや左 左下 左やや下 左 左やや上 左上 上やや左".Split(' ');
            for(int i=0;i<16;i++)
            {
                int index=i;
                MenuItem look=Item(compass[i]+"   "+(i*22.5)+"°");
                looks.Items.Add(look);
                look.Click += delegate { Preview(0,false); SetFrame(9+index/8,index%8); };
            }
            contextMenu.Items.Add(new Separator());
            MenuItem track=CheckItem("マウスを目で追う",follow);
            track.Click += delegate { follow=track.IsChecked; StartIdle(); };
            contextMenu.Items.Add(track);
            MenuItem gestures=CheckItem("ランダムな仕草",autoActions);
            gestures.Click += delegate { autoActions=gestures.IsChecked; StartIdle(); };
            contextMenu.Items.Add(gestures);
            MenuItem quit=Item(Labels.Exit);
            quit.Click += delegate { window.Close(); };
            contextMenu.Items.Add(quit);
        }

        private void BuildTrayIcon()
        {
            notifyIcon = new Forms.NotifyIcon
            {
                Text = appName.Length > 63 ? appName.Substring(0, 63) : appName,
                Icon = CreateTrayIcon(frames[0, 0]),
                Visible = true
            };
            Forms.ContextMenuStrip tray = new Forms.ContextMenuStrip();
            Forms.ToolStripMenuItem show = new Forms.ToolStripMenuItem(Labels.ShowHide);
            trayWalkingItem = new Forms.ToolStripMenuItem(Labels.AutomaticWalking) { CheckOnClick = true, Checked = walkingEnabled };
            trayTopmostItem = new Forms.ToolStripMenuItem(Labels.AlwaysOnTop) { CheckOnClick = true, Checked = window.Topmost };
            trayClickThroughItem = new Forms.ToolStripMenuItem(Labels.ClickThrough) { CheckOnClick = true };
            Forms.ToolStripMenuItem size = new Forms.ToolStripMenuItem(Labels.Size);
            for (int percent = 10; percent <= 100; percent += 10)
            {
                int selectedPercent = percent;
                Forms.ToolStripMenuItem sizeItem = new Forms.ToolStripMenuItem(Labels.SizePercent(selectedPercent)) { CheckOnClick = true };
                sizeItem.Click += delegate { SetScale(selectedPercent / 100.0); };
                size.DropDownItems.Add(sizeItem);
                traySizeItems.Add(sizeItem);
            }
            Forms.ToolStripMenuItem reset = new Forms.ToolStripMenuItem(Labels.ResetPosition);
            Forms.ToolStripMenuItem exit = new Forms.ToolStripMenuItem(Labels.Exit);
            tray.Items.Add(show);
            tray.Items.Add(new Forms.ToolStripSeparator());
            tray.Items.Add(trayWalkingItem);
            tray.Items.Add(trayTopmostItem);
            tray.Items.Add(trayClickThroughItem);
            tray.Items.Add(new Forms.ToolStripSeparator());
            tray.Items.Add(size);
            tray.Items.Add(reset);
            tray.Items.Add(new Forms.ToolStripSeparator());
            tray.Items.Add(exit);
            notifyIcon.ContextMenuStrip = tray;
            UpdateTraySizeChecks();
            show.Click += delegate { ToggleVisibility(); };
            notifyIcon.DoubleClick += delegate { ToggleVisibility(); };
            trayWalkingItem.Click += delegate { walkingEnabled = trayWalkingItem.Checked; StartIdle(); };
            trayTopmostItem.Click += delegate { window.Topmost = trayTopmostItem.Checked; };
            trayClickThroughItem.Click += delegate { SetClickThrough(trayClickThroughItem.Checked); };
            reset.Click += delegate { ResetPosition(); };
            exit.Click += delegate { window.Close(); };
        }

        private static MenuItem Item(string text)
        {
            return new MenuItem { Header = text };
        }

        private static MenuItem CheckItem(string text, bool value)
        {
            return new MenuItem { Header = text, IsCheckable = true, IsChecked = value };
        }

        private void UpdateTraySizeChecks()
        {
            foreach (Forms.ToolStripMenuItem item in traySizeItems)
            {
                string text = item.Text.TrimEnd('%');
                int percent;
                item.Checked = int.TryParse(text, out percent) && Math.Abs(scale - (percent / 100.0)) < 0.001;
            }
        }

        private BitmapSource LoadAtlas()
        {
            string[] candidates =
            {
                Path.Combine(baseDirectory, "spritesheet.png"),
                Path.Combine(baseDirectory, "assets", "spritesheet.png")
            };
            foreach (string path in candidates)
            {
                if (File.Exists(path))
                {
                    try { return LoadBitmap(File.OpenRead(path)); }
                    catch { }
                }
            }
            Stream embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("CodexDesktopPet.Atlas.png");
            if (embedded == null) throw new FileNotFoundException("The embedded sprite atlas is missing.");
            return LoadBitmap(embedded);
        }

        private static BitmapSource LoadBitmap(Stream stream)
        {
            using (stream)
            {
                BitmapImage bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                if (bitmap.PixelWidth != 1536 || bitmap.PixelHeight != 2288) throw new InvalidDataException("Sprite atlas must be 1536x2288.");
                return bitmap;
            }
        }

        private Drawing.Icon CreateTrayIcon(BitmapSource source)
        {
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using (MemoryStream stream = new MemoryStream())
            {
                encoder.Save(stream);
                stream.Position = 0;
                using (Drawing.Bitmap original = new Drawing.Bitmap(stream))
                using (Drawing.Bitmap small = new Drawing.Bitmap(64, 64))
                using (Drawing.Graphics graphics = Drawing.Graphics.FromImage(small))
                {
                    graphics.Clear(Drawing.Color.Transparent);
                    graphics.DrawImage(original, new Drawing.Rectangle(0, 0, 64, 64), 0, 0, original.Width, original.Height, Drawing.GraphicsUnit.Pixel);
                    IntPtr handle = small.GetHicon();
                    Drawing.Icon icon = (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone();
                    NativeMethods.DestroyIcon(handle);
                    return icon;
                }
            }
        }

        private void SetAnimation(string name, int loops)
        {
            preview=false;
            currentAnimation = name;
            frameIndex = 0;
            animationLoops = loops;
            Animation animation = animations[name];
            SetFrame(animation.Row, animation.Frames[0]);
            nextFrameAt = DateTime.UtcNow.AddMilliseconds(animation.Durations[0]);
            
        }

        private void SetFrame(int row, int column)
        {
            petImage.Source = frames[row, column];
        }

        private void StartIdle()
        {
            SetAnimation("idle", -1);
            modeDeadline = DateTime.UtcNow.AddSeconds(RandomDuration(idleMin, idleMax));
        }

        private void StartWalk()
        {
            if (!walkingEnabled) { StartIdle(); return; }
            SetAnimation(walkDirection > 0 ? "right" : "left", -1);
            modeDeadline = DateTime.UtcNow.AddSeconds(RandomDuration(walkMin, walkMax));
        }

        private void StartAction(string name, int loops)
        {
            SetAnimation(name, loops);
            modeDeadline = DateTime.MaxValue;
        }

        private double RandomDuration(double minimum, double maximum)
        {
            return minimum + random.NextDouble() * Math.Max(0.1, maximum - minimum);
        }

        private void OnTick(object sender, EventArgs args)
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = Math.Min(0.1, (now - lastTickAt).TotalSeconds);
            lastTickAt = now;
            if (dragging || contextMenu.IsOpen || !window.IsVisible) return;
            if(preview)
            {
                if(demoRow>=0 && now>=nextFrameAt)
                {
                    if(++demoCol>=Count(demoRow)) { demoCol=0; demoRow++; }
                    if(demoRow>=11) { StartIdle(); return; }
                    SetFrame(demoRow,demoCol);
                    nextFrameAt=now.AddMilliseconds(200);
                }
                return;
            }
            if (now >= nextFrameAt)
            {
                Animation animation = animations[currentAnimation];
                frameIndex++;
                if (frameIndex >= animation.Frames.Length)
                {
                    if (animationLoops == -1) frameIndex = 0;
                    else if (animationLoops > 1) { animationLoops--; frameIndex = 0; }
                    else {  StartIdle(); animation = animations[currentAnimation]; }
                }

                animation = animations[currentAnimation];
                SetFrame(animation.Row, animation.Frames[frameIndex]);
                nextFrameAt = now.AddMilliseconds(animation.Durations[frameIndex]);
            }

            if ((currentAnimation == "right" || currentAnimation == "left") && !dragging)
            {
                Rect work = SystemParameters.WorkArea;
                window.Left += walkDirection * walkSpeed * elapsed;
                if (window.Left <= work.Left) { window.Left = work.Left; walkDirection = 1; SetAnimation("right", animationLoops); }
                else if (window.Left + window.Width >= work.Right) { window.Left = work.Right - window.Width; walkDirection = -1; SetAnimation("left", animationLoops); }
            }

            if (now >= modeDeadline)
            {
                if (currentAnimation == "idle") {
                    if(autoActions && (!walkingEnabled || random.Next(2)==0)) StartAction(names[random.Next(3,9)], 2);
                    else if(walkingEnabled) StartWalk();
                    else StartIdle();
                }
                else if (currentAnimation == "left" || currentAnimation == "right") StartIdle();
            }

            if (follow && animationLoops == -1 && hasLookDirections && currentAnimation == "idle" && !contextMenu.IsOpen)
            {
                System.Drawing.Point mouse = Forms.Control.MousePosition;
                Point local = window.PointFromScreen(new Point(mouse.X, mouse.Y));
                double dx = local.X - window.Width / 2.0;
                double dy = local.Y - window.Height / 2.0;
                if (Math.Sqrt(dx * dx + dy * dy) <= lookRadius)
                {
                    double angle = Math.Atan2(dx, -dy) * 180.0 / Math.PI;
                    if (angle < 0) angle += 360.0;
                    int index = ((int)Math.Round(angle / 22.5)) % 16;
                    SetFrame(index < 8 ? 9 : 10, index % 8);
                }
            }
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs args)
        {
            if (args.ClickCount >= 2) { StartAction("jump", 1); return; }
            dragging = true;
            window.DragMove();
            dragging = false;
            modeDeadline = DateTime.UtcNow.AddSeconds(4);
        }

        private void OnClosed(object sender, EventArgs args)
        {
            timer.Stop();
            if (selfTestTimer != null) selfTestTimer.Stop();
            if (notifyIcon != null) { notifyIcon.Visible = false; notifyIcon.Dispose(); }
        }

        private void ToggleVisibility()
        {
            if (window.IsVisible) window.Hide(); else window.Show();
        }

        private void ResetPosition()
        {
            Rect work = SystemParameters.WorkArea;
            window.Left = work.Right - window.Width - 20;
            window.Top = work.Bottom - window.Height - 8;
        }

        private void SetScale(double newScale)
        {
            double center = window.Left + window.Width / 2.0;
            double bottom = window.Top + window.Height;
            scale = newScale;
            window.Width = CellWidth * newScale;
            window.Height = CellHeight * newScale;
            window.Left = center - window.Width / 2.0;
            window.Top = bottom - window.Height;
            UpdateTraySizeChecks();
        }

        private void SetClickThrough(bool enabled)
        {
            if (windowHandle == IntPtr.Zero) return;
            long style = NativeMethods.GetWindowLongPtr(windowHandle, NativeMethods.GWL_EXSTYLE).ToInt64();
            if (enabled) style |= NativeMethods.WS_EX_TRANSPARENT;
            else style &= ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLongPtr(windowHandle, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
        }

        private static Dictionary<string, object> ReadConfig()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDirectory, "pet.config.json"),
                Path.Combine(baseDirectory, "dist", "pet.config.json")
            };
            foreach (string path in candidates)
            {
                if (File.Exists(path))
                {
                    return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                }
            }

            Stream embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("CodexDesktopPet.Config.json");
            if (embedded != null)
            {
                using (embedded)
                using (StreamReader reader = new StreamReader(embedded))
                {
                    return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                }
            }
            return new Dictionary<string, object>();
        }

        private static double ReadNumber(Dictionary<string, object> config, string key, double fallback)
        {
            object value;
            if (config.TryGetValue(key, out value)) { try { return Convert.ToDouble(value); } catch { } }
            return fallback;
        }

        private static bool ReadBool(Dictionary<string, object> config, string key, bool fallback)
        {
            object value;
            if (config.TryGetValue(key, out value)) { try { return Convert.ToBoolean(value); } catch { } }
            return fallback;
        }

        private static string ReadString(Dictionary<string, object> config, string key, string fallback)
        {
            object value;
            if (config.TryGetValue(key, out value) && value != null)
            {
                string text = Convert.ToString(value).Trim();
                if (text.Length > 0) return text;
            }
            return fallback;
        }
    }

    internal static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TRANSPARENT = 0x00000020;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        public static extern IntPtr GetWindowLongPtr(IntPtr handle, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        public static extern IntPtr SetWindowLongPtr(IntPtr handle, int index, IntPtr value);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);
    }
}
