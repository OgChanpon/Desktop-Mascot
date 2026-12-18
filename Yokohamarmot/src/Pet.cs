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
        public const string AppName = "ハッカーヨコハマーモット";
        public const string ErrorTitle = "起動エラー";
        public const string AutomaticWalking = "自動で歩く";
        public const string AlwaysOnTop = "常に最前面";
        public const string ClickThrough = "クリック透過";
        public const string Wave = "ピース";
        public const string Jump = "ジャンプ";
        public const string Think = "タイピング";
        public const string Wait = "お願い";
        public const string Oops = "絶叫・しょんぼり";
        public const string Review = "レビュー";
        public const string Size = "サイズ";
        public const string ResetPosition = "位置を戻す";
        public const string ShowHide = "表示切替";
        public const string Exit = "終了";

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
        // 192×208 の対角線は約283。全角度で四隅が欠けないよう余白を確保。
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
            return work;
        }
        private readonly RotateTransform turn=new RotateTransform();
        private readonly string[] rotationLabels={"回転なし","軽く傾ける"};
        private int rotation=1;
        private bool firstWalk=true;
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
            if(!selfTest && walkingEnabled && mode==SixteenWay) StartWalk();
            timer.Interval = TimeSpan.FromMilliseconds(20);
            timer.Tick += OnTick;
            timer.Start();

            window.Show();
            HwndSource.FromHwnd(windowHandle).AddHook(InputMessage);
            if(trayClickThroughItem.Checked) SetClickThrough(true);
            if(typingEnabled) SetKeyboard(true);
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
                Width = CanvasSide * scale,
                Height = CanvasSide * scale
            };
            petImage = new Image {
                Stretch=Stretch.Fill, Width=CellWidth*scale, Height=CellHeight*scale,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center,
                RenderTransformOrigin=new Point(0.5,0.5), RenderTransform=turn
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

        // ユーザー単位の設定。入力イベントや入力時刻は保存しない。
        private readonly string settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Yokohamarmot", "settings.json");
        private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "Yokohamarmot";
        private string StartupCommand { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\""; } }
        private readonly string[] modes = { "水平", "16方向", "マウス追跡" };
        // 保存済みのモード番号を維持する。旧垂直(1)・4方向(2)・8方向(3)は16方向へ移行。
        private const int Horizontal=0, SixteenWay=4, Chase=5;
        private readonly int[] modeIds = { Horizontal, SixteenWay, Chase };
        private int mode=SixteenWay;
        private double vx = -1, vy;
        private bool typingEnabled, typingNow, manual, saveWarning;
        private DateTime typingUntil, checkpoint;
        private string lastSaved;
        private MenuItem keyboardItem;
        private readonly List<MenuItem> choices = new List<MenuItem>();

        private void Restore()
        {
            ResetPosition();
            if (selfTest || !File.Exists(settingsPath)) return;
            try
            {
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(settingsPath));
                rotation=(int)Bound(ReadNumber(data,"rotation",1),0,1);
                int saved = (int)ReadNumber(data,"mode",SixteenWay);
                mode = saved==1 || saved==2 || saved==3 ? SixteenWay :
                    (Array.IndexOf(modeIds,saved)>=0 ? saved : Horizontal);
                SetScale(Bound(ReadNumber(data,"scale",scale),0.1,1));
                window.Left = ReadNumber(data,"left",window.Left);
                window.Top = ReadNumber(data,"top",window.Top);
                KeepVisible();
                trayWalkingItem.Checked = walkingEnabled = ReadBool(data,"walk",walkingEnabled);
                trayTopmostItem.Checked = window.Topmost = ReadBool(data,"topmost",window.Topmost);
                trayClickThroughItem.Checked = ReadBool(data,"through",false);
                follow = ReadBool(data,"follow",true);
                autoActions = ReadBool(data,"gestures",true);
                typingEnabled = ReadBool(data,"keyboard",false);
            }
            catch(Exception) { ResetPosition(); }
        }

        private void Save()
        {
            if (selfTest) return;
            try
            {
                string json = new JavaScriptSerializer().Serialize(new {
                    left=window.Left, top=window.Top, scale=scale, mode=mode, rotation=rotation,
                    walk=walkingEnabled, topmost=window.Topmost, through=trayClickThroughItem.Checked,
                    follow=follow, gestures=autoActions, keyboard=typingEnabled
                });
                if(json == lastSaved) return;
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                string tmp=settingsPath+".tmp";
                File.WriteAllText(tmp,json);
                if(File.Exists(settingsPath)) File.Replace(tmp,settingsPath,null);
                else File.Move(tmp,settingsPath);
                lastSaved=json;
            }
            catch(Exception error)
            {
                if(!saveWarning) notifyIcon.ShowBalloonTip(4000,"設定を保存できません",error.Message,Forms.ToolTipIcon.Warning);
                saveWarning=true;
            }
        }

        private bool StartupEnabled()
        {
            try { return String.Equals(StartupCommand,Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\"+RunPath,RunName,null) as string,StringComparison.OrdinalIgnoreCase); }
            catch(Exception) { return false; }
        }

        private void AddPreferences()
        {
            var movement=Item("移動モード");
            for(int i=0;i<modes.Length;i++) {
                int choice=modeIds[i];
                var option=CheckItem(modes[i],mode==choice);
                choices.Add(option);
                movement.Items.Add(option);
                option.Click += delegate {
                    mode=choice;
                    for(int j=0;j<choices.Count;j++) choices[j].IsChecked=modeIds[j]==mode;
                    trayWalkingItem.Checked=walkingEnabled=true;
                    StartIdle();
                    StartWalk();
                    Save();
                };
            }
            var walk=CheckItem("自動で歩く",walkingEnabled);
            walk.Click += delegate { trayWalkingItem.Checked=walkingEnabled=walk.IsChecked; StartIdle(); Save(); };
            keyboardItem=CheckItem("キー入力",typingEnabled);
            keyboardItem.Click += delegate { SetKeyboard(keyboardItem.IsChecked); StartIdle(); Save(); };
            contextMenu.Opened += delegate { walk.IsChecked=walkingEnabled; };
            contextMenu.Items.Add(walk);
            contextMenu.Items.Add(movement);
            var rotateMenu=Item("回転モード");
            for(int i=0;i<rotationLabels.Length;i++)
            {
                int selected=i;
                var entry=CheckItem(rotationLabels[i],rotation==i);
                entry.Click += delegate {
                    rotation=selected;
                    if(rotation==0) turn.Angle=0;
                    for(int j=0;j<rotateMenu.Items.Count;j++)
                        ((MenuItem)rotateMenu.Items[j]).IsChecked=j==rotation;
                    Save();
                };
                rotateMenu.Items.Add(entry);
            }
            contextMenu.Items.Add(rotateMenu);
            contextMenu.Items.Add(keyboardItem);
        }

        // Raw Input のヘッダーだけを取得。キーコードや文字列は取得しない。
        [StructLayout(LayoutKind.Sequential)]
        private struct Device { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header { public uint Type, Size; public IntPtr DeviceHandle, Param; }
        [DllImport("user32.dll",SetLastError=true)]
        private static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr handle,uint command,out Header header,ref uint bytes,uint size);
        private void SetKeyboard(bool enabled)
        {
            var device=new Device {Page=1,Usage=6,Flags=enabled?0x100u:1u,Target=enabled?windowHandle:IntPtr.Zero};
            if(RegisterRawInputDevices(new[]{device},1,(uint)Marshal.SizeOf(typeof(Device)))) typingEnabled=enabled;
            else {
                if(enabled) typingEnabled=false;
                MessageBox.Show("キーボードの設定を変更できませんでした。","ヨコハマーモット");
            }
            keyboardItem.IsChecked=typingEnabled;
            typingUntil=DateTime.MinValue;
        }
        private IntPtr InputMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
        {
            if(msg==0x00FF && typingEnabled && window.IsVisible && !preview && !manual) {
                Header header;
                uint size=(uint)Marshal.SizeOf(typeof(Header)), bytes=size;
                if(GetRawInputData(lp,0x10000005,out header,ref bytes,size)==size && header.Type==1)
                    typingUntil=DateTime.UtcNow.AddMilliseconds(850);
            }
            return IntPtr.Zero;
        }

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

        private void BuildMenus()
        {
            contextMenu = new ContextMenu();
            window.ContextMenu = contextMenu;
            MenuItem resume = Item("自動に戻す");
            resume.Click += delegate { StartIdle(); };
            contextMenu.Items.Add(resume);
            MenuItem demo = Item("順番に再生");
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
                    manual=true;
                    vx=walkDirection; vy=0;
                };
            }
            MenuItem looks = Item("視線を固定");
            contextMenu.Items.Add(looks);
            string[] compass = "上 上やや右 右上 右やや上 右 右やや下 右下 下やや右 下 下やや左 左下 左やや下 左 左やや上 左上 上やや左".Split(' ');
            for(int i=0;i<16;i++)
            {
                int index=i;
                MenuItem look=Item(compass[i]);
                looks.Items.Add(look);
                look.Click += delegate { Preview(0,false); SetFrame(9+index/8,index%8); };
            }
            contextMenu.Items.Add(new Separator());
            AddPreferences();
            MenuItem track=CheckItem("マウスを目で追う",follow);
            track.Click += delegate { follow=track.IsChecked; StartIdle(); Save(); };
            contextMenu.Items.Add(track);
            MenuItem gestures=CheckItem("ランダムな仕草",autoActions);
            gestures.Click += delegate { autoActions=gestures.IsChecked; StartIdle(); Save(); };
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
                sizeItem.Click += delegate { SetScale(selectedPercent / 100.0); KeepVisible(); Save(); };
                size.DropDownItems.Add(sizeItem);
                traySizeItems.Add(sizeItem);
            }
            Forms.ToolStripMenuItem reset = new Forms.ToolStripMenuItem(Labels.ResetPosition);
            Forms.ToolStripMenuItem exit = new Forms.ToolStripMenuItem(Labels.Exit);
            var startup=new Forms.ToolStripMenuItem("自動起動") { CheckOnClick=true };
            tray.Opening += delegate { startup.Checked=StartupEnabled(); };
            startup.Click += delegate {
                try {
                    using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunPath)) {
                        if(startup.Checked) key.SetValue(RunName,StartupCommand);
                        else key.DeleteValue(RunName,false);
                    }
                } catch(Exception e) { MessageBox.Show(e.Message,"自動起動を変更できません"); }
                startup.Checked=StartupEnabled();
            };
            tray.Items.Add(show);
            tray.Items.Add(new Forms.ToolStripSeparator());
            tray.Items.Add(trayWalkingItem);
            tray.Items.Add(trayTopmostItem);
            tray.Items.Add(trayClickThroughItem);
            tray.Items.Add(new Forms.ToolStripSeparator());
            tray.Items.Add(size);
            tray.Items.Add(reset);
            tray.Items.Add(new Forms.ToolStripSeparator());
            tray.Items.Add(startup);
            tray.Items.Add(exit);
            notifyIcon.ContextMenuStrip = tray;
            UpdateTraySizeChecks();
            show.Click += delegate { ToggleVisibility(); };
            notifyIcon.DoubleClick += delegate { ToggleVisibility(); };
            trayWalkingItem.Click += delegate { walkingEnabled = trayWalkingItem.Checked; StartIdle(); Save(); };
            trayTopmostItem.Click += delegate { window.Topmost = trayTopmostItem.Checked; Save(); };
            trayClickThroughItem.Click += delegate { SetClickThrough(trayClickThroughItem.Checked); Save(); };
            reset.Click += delegate { ResetPosition(); Save(); };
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
            if(name!="left" && name!="right") turn.Angle=0;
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

        private void OnTick(object sender, EventArgs args)
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = Math.Min(0.1, (now - lastTickAt).TotalSeconds);
            lastTickAt = now;
            if (dragging || contextMenu.IsOpen || !window.IsVisible) return;
            if(now>=checkpoint) { checkpoint=now.AddSeconds(5); Save(); }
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
            if(!manual && typingEnabled && now<typingUntil)
            {
                // 入力イベントごとに終了時刻だけ延長し、アニメーションは途中で巻き戻さない。
                if(!typingNow) { StartAction("thinking",-1); typingNow=true; }
            }
            else if(typingNow) StartIdle();

            // 追従モードではカーソルが離れた時点で移動を再開する。
            if(!typingNow && !manual && walkingEnabled && mode==Chase && currentAnimation=="idle")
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
                    else {  StartIdle(); animation = animations[currentAnimation]; }
                }

                animation = animations[currentAnimation];
                SetFrame(animation.Row, animation.Frames[frameIndex]);
                nextFrameAt = now.AddMilliseconds(animation.Durations[frameIndex]);
            }

            if (!typingNow && (currentAnimation == "right" || currentAnimation == "left") && !dragging)
            {
                MovePet(elapsed);
                if(currentAnimation=="right" || currentAnimation=="left") Orient(elapsed);
                if(!manual && mode==Chase && currentAnimation!="idle") modeDeadline=DateTime.MaxValue;
            }

            if (!typingNow && now >= modeDeadline)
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
            if (args.ClickCount >= 2) { StartAction("jump", 1); manual=true; return; }
            dragging = true;
            try { window.DragMove(); }
            finally { dragging = false; KeepVisible(); Save(); }
            if (!manual && !typingNow) modeDeadline = DateTime.UtcNow.AddSeconds(4);
        }

        private void OnClosed(object sender, EventArgs args)
        {
            Save();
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
            Rect work = GetMovementArea();
            
            window.Left = work.Right - window.Width - 20;
            window.Top = work.Bottom - window.Height - 8;
        }

        private void SetScale(double newScale)
        {
            double center = window.Left + window.Width / 2.0;
            double bottom = window.Top + window.Height;
            scale = newScale;
            window.Width = window.Height = CanvasSide * newScale;
            petImage.Width = CellWidth * newScale;
            petImage.Height = CellHeight * newScale;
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
