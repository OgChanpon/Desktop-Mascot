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
    internal static class Labels
    {
        public const string AppName = "ハッカーヨコハマーモット";
        public const string ErrorTitle = "起動エラー";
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

    internal sealed partial class PetApplication
    {
        private ContextMenu contextMenu;
        private Forms.ToolStripMenuItem trayTopmostItem;
        private Forms.ToolStripMenuItem trayClickThroughItem;
        private readonly List<Forms.ToolStripMenuItem> traySizeItems = new List<Forms.ToolStripMenuItem>();
        private MenuItem keyboardItem;
        private readonly List<MenuItem> choices = new List<MenuItem>();
        private void AddPreferences()
        {
            var movement=Item("移動モード");
            for(int i=0;i<modes.Length;i++) {
                int choice=modeIds[i];
                var option=CheckItem(modes[i],mode==choice);
                choices.Add(option);
                movement.Items.Add(option);
                option.Click += delegate {
                    placedOn=IntPtr.Zero; placedUntil=0;
                    mode=choice;
                    for(int j=0;j<choices.Count;j++) choices[j].IsChecked=modeIds[j]==mode;
                    walkingEnabled=true;
                    StartIdle();
                    StartWalk();
                    Save();
                };
            }
            var walk=CheckItem("自動で歩く",walkingEnabled);
            walk.Click += delegate { walkingEnabled=walk.IsChecked; StartIdle(); Save(); };
            keyboardItem=CheckItem("キー入力",typingEnabled);
            keyboardItem.Click += delegate { SetKeyboard(keyboardItem.IsChecked); StartIdle(); Save(); };
            contextMenu.Opened += delegate { walk.IsChecked=walkingEnabled; };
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
            contextMenu.Items.Add(new Separator());
            contextMenu.Items.Add(walk);
            var ride=CheckItem("ウィンドウに乗る",rideWindows);
            ride.Click+=delegate { rideWindows=ride.IsChecked; scanAt=0; Save(); };
            var stroke=CheckItem("なでる",petting);
            stroke.Click+=delegate { petting=stroke.IsChecked; LeaveHead(); Save(); };
            contextMenu.Items.Add(ride);
            contextMenu.Items.Add(stroke);
        }

        private void BuildMenus()
        {
            contextMenu = new ContextMenu();
            window.ContextMenu = contextMenu;
            MenuItem resume = Item("自動に戻す");
            resume.Click += delegate { StartIdle(); ScheduleGesture(); };
            contextMenu.Items.Add(resume);
            MenuItem demo = Item("シャッフル再生");
            demo.Click += delegate { StartShuffle(); };
            contextMenu.Items.Add(demo);
            MenuItem neutral = Item("正面で静止");
            neutral.Click += delegate { HoldPose(0,6); };
            contextMenu.Items.Add(neutral);
            MenuItem motions = Item("動作を選ぶ");
            contextMenu.Items.Add(motions);
            var panel = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.UniformGrid));
            panel.SetValue(System.Windows.Controls.Primitives.UniformGrid.ColumnsProperty, 2);
            motions.ItemsPanel = new ItemsPanelTemplate(panel);
            var actions = new Dictionary<string,MenuItem>();
            string[] titles = { "まばたき", "右に走る", "左に走る", Labels.Wave, Labels.Jump, Labels.Oops, Labels.Wait, Labels.Think, Labels.Review };
            for(int i=0; i<9; i++)
            {
                int row=i;
                MenuItem item=Item(titles[i]);
                actions.Add(names[row],item);
                item.Click += delegate {
                    if(row==1 || row==2) walkDirection = row==1 ? 1 : -1;
                    StartAction(names[row], -1);
                    manual=true;
                    vx=walkDirection; vy=0;
                };
            }
            foreach (var entry in extras)
            {
                string id = entry.id;
                var action = Item(entry.name);
                action.Click += delegate { StartAction(id, -1); manual = true; };
                actions.Add(id,action);
            }
            // UniformGrid fills rows from left to right.
            MenuItem[] ordered = {
                actions["right"], actions["wave"],
                actions["left"], actions["salute"],
                actions["jump"], actions["victory"],
                actions["dangling"], actions["waiting"],
                actions["fall"], actions["panic"],
                actions["land"], actions["failed"],
                actions["yawn"], actions["thinking"],
                actions["doze"], actions["fast-typing"],
                actions["sleep"], actions["review"],
                actions["wake"], actions["sunglasses"],
                actions["stretch"], actions["sway"],
                actions["idle"], actions["clap"],
                actions["petted"], actions["bounce"],
                actions["check-watch"], actions["parapara"],
                actions["ramen"], actions["guitar"],
                actions["coffee"], actions["mie"],
            };
            foreach (MenuItem action in ordered) motions.Items.Add(action);
            MenuItem looks = Item("視線を固定");
            contextMenu.Items.Add(looks);
            string[] compass = "上 上やや右 右上 右やや上 右 右やや下 右下 下やや右 下 下やや左 左下 左やや下 左 左やや上 左上 上やや左".Split(' ');
            for(int i=0;i<16;i++)
            {
                int index=i;
                MenuItem look=Item(compass[i]);
                looks.Items.Add(look);
                look.Click += delegate { HoldPose(9+index/8,index%8); };
            }
            contextMenu.Items.Add(new Separator());
            MenuItem track=CheckItem("マウスを目で追う",follow);
            track.Click += delegate { follow=track.IsChecked; StartIdle(); Save(); };
            MenuItem gestures=Item("ランダムな仕草");
            string[] levels={"多い","普通","少ない","かなり少ない","オフ"};
            for(int i=0;i<levels.Length;i++)
            {
                int level=i;
                var item=CheckItem(levels[i],gestureLevel==level);
                item.Click+=delegate {
                    gestureLevel=level;
                    foreach(MenuItem other in gestures.Items) other.IsChecked=other==item;
                    ScheduleGesture();
                    Save();
                };
                gestures.Items.Add(item);
            }
            contextMenu.Items.Add(gestures);
            AddPreferences();
            contextMenu.Items.Add(track);
            contextMenu.Items.Add(keyboardItem);
            contextMenu.Items.Add(new Separator());
            MenuItem quit=Item(Labels.Exit);
            quit.Click += delegate { window.Close(); };
            contextMenu.Items.Add(quit);
        }

        private void BuildTrayIcon()
        {
            notifyIcon = new Forms.NotifyIcon
            {
                Text = appName.Length > 63 ? appName.Substring(0, 63) : appName,
                Icon = CreateTrayIcon(GetFrame(0, 0)),
                Visible = true
            };
            Forms.ContextMenuStrip tray = new Forms.ContextMenuStrip();
            Forms.ToolStripMenuItem show = new Forms.ToolStripMenuItem(Labels.ShowHide);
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
            trayTopmostItem.Click += delegate { window.Topmost = trayTopmostItem.Checked; UpdateMonitor(); Save(); };
            trayClickThroughItem.Click += delegate { SetClickThrough(trayClickThroughItem.Checked); CancelMonitorClick(); UpdateMonitor(); Save(); };
            reset.Click += delegate { placedOn=IntPtr.Zero; ResumeLife(); ResetPosition(); Save(); };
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
    }
}
