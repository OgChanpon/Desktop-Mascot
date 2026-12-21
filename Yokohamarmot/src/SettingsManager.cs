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
        // ユーザー単位の設定。入力イベントや入力時刻は保存しない。
        private readonly string settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Yokohamarmot", "settings.json");
        private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "Yokohamarmot";
        private string StartupCommand { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\""; } }
        private string lastSaved;
        private bool saveWarning;
        private DateTime checkpoint;
        private double savedLeft = double.NaN, savedTop = double.NaN;

        private void SavePositionIfNeeded(DateTime now)
        {
            if (now < checkpoint) return;
            checkpoint = now.AddSeconds(5);
            if (savedLeft != window.Left || savedTop != window.Top) Save();
        }

        private void Restore()
        {
            ResetPosition();
            if (selfTest || !File.Exists(settingsPath)) return;
            try
            {
                string original = File.ReadAllText(settingsPath);
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(original);
                rotation=(int)Bound(ReadNumber(data,"rotation",1),0,1);
                int saved = (int)ReadNumber(data,"mode",SixteenWay);
                mode = saved==1 || saved==2 || saved==3 ? SixteenWay :
                    (Array.IndexOf(modeIds,saved)>=0 ? saved : Horizontal);
                SetScale(Bound(ReadNumber(data,"scale",scale),0.1,1));
                window.Left = ReadNumber(data,"left",window.Left);
                window.Top = ReadNumber(data,"top",window.Top);
                KeepVisible();
                rideWindows=ReadBool(data,"rideWindows",true);
                petting=ReadBool(data,"petting",true);
                walkingEnabled = ReadBool(data,"walk",walkingEnabled);
                trayTopmostItem.Checked = window.Topmost = ReadBool(data,"topmost",window.Topmost);
                trayClickThroughItem.Checked = ReadBool(data,"through",false);
                follow = ReadBool(data,"follow",true);
                gestureLevel=(int)Bound(ReadNumber(data,"gestureLevel",ReadBool(data,"gestures",true)?1:4),0,4);
                typingEnabled = ReadBool(data,"keyboard",false);
                lastSaved = original;
                savedLeft = window.Left;
                savedTop = window.Top;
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
                    walk=walkingEnabled, rideWindows=rideWindows, petting=petting, topmost=window.Topmost, through=trayClickThroughItem.Checked,
                    follow=follow, gestureLevel=gestureLevel, keyboard=typingEnabled
                });
                if(json == lastSaved) { savedLeft=window.Left; savedTop=window.Top; return; }
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                string tmp=settingsPath+".tmp";
                File.WriteAllText(tmp,json);
                if(File.Exists(settingsPath)) File.Replace(tmp,settingsPath,null);
                else File.Move(tmp,settingsPath);
                lastSaved=json;
                savedLeft=window.Left;
                savedTop=window.Top;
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
}
