using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace CodexDesktopPet
{
    internal sealed class SystemMonitor
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Memory
        {
            public uint Length, Load;
            public ulong Total, Available, Page, FreePage, Virtual, FreeVirtual, Extended;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Power
        {
            public byte AC, Flags, Percent, Saver;
            public uint Remaining, Full;
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power power);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        private static int[] WslClients()
        {
            int session;
            using(Process self=Process.GetCurrentProcess()) session=self.SessionId;
            var ids=new System.Collections.Generic.List<int>();
            foreach(Process p in Process.GetProcessesByName("wsl"))
            {
                using(p)
                {
                    try { if(p.SessionId==session) ids.Add(p.Id); }
                    catch(InvalidOperationException) { }
                    catch(System.ComponentModel.Win32Exception) { }
                }
            }
            return ids.ToArray();
        }

        private readonly DesktopStatus desktop=new DesktopStatus();
        private long lastIdle, lastTotal;
        private bool sampled;
        internal static string Cpu(long idle, long total)
        {
            if (total <= 0 || idle < 0 || idle > total) return "--";
            return (100.0 * (total - idle) / total).ToString("F1", CultureInfo.InvariantCulture) + "%";
        }
        internal static string Uptime(ulong ms)
        {
            ulong s = ms / 1000;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", s/3600, s/60%60, s%60);
        }
        internal static string Battery(byte flags, byte percent)
        {
            if (flags == 255 || (flags & 128) != 0 || percent > 100) return "N/A";
            return percent + "%" + ((flags & 8) != 0 ? "  CHARGING" : "");
        }
        private static string GB(ulong bytes)
        {
            return (bytes / 1073741824.0).ToString("F1", CultureInfo.InvariantCulture);
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct LastInput { public uint Size, Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);

        internal Sample Read(Trigger needed, bool display)
        {
            var result=new Sample();
            if (display || (needed & Trigger.Disk)!=0)
            {
                if(display)
                {
                    needed |= Trigger.Poll & ~Trigger.Break;
                    result.Text=new[] { "--", "--", "--", "--", Uptime(GetTickCount64()), "--" };
                }
                try
                {
                    var drive=new DriveInfo("C");
                    long freeSpace=drive.AvailableFreeSpace;
                    if(display) result.Text[2]=GB((ulong)freeSpace)+" GB FREE";
                    result.LowDisk=freeSpace<10L*1024*1024*1024;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            long idle,kernel,user;
            if ((needed & Trigger.Cpu)!=0 && GetSystemTimes(out idle,out kernel,out user))
            {
                long busyTotal=kernel+user-lastTotal, free=idle-lastIdle;
                if (sampled && busyTotal>0 && free>=0 && free<=busyTotal)
                {
                    result.Cpu=100.0*(busyTotal-free)/busyTotal;
                    if (display) result.Text[0]=Cpu(free,busyTotal);
                }
                lastIdle=idle;
                lastTotal=kernel+user;
                sampled=true;
            }
            else sampled=false;
            var memory=new Memory { Length=(uint)Marshal.SizeOf(typeof(Memory)) };
            if ((needed & Trigger.Memory)!=0 && GlobalMemoryStatusEx(ref memory) &&
                memory.Total>0 && memory.Total>=memory.Available)
            {
                ulong used=memory.Total-memory.Available;
                result.Memory=100.0*used/memory.Total;
                if (display) result.Text[1]=GB(used)+" / "+GB(memory.Total)+" GB";
            }
            Power power;
            if ((needed & Trigger.Battery)!=0 && GetSystemPowerStatus(out power))
            {
                if ((power.Flags & 128)==0 && power.AC<=1)
                {
                    result.Plugged=power.AC==1;
                    if(power.Percent<=100) result.Full=power.Percent==100;
                }
                result.LowBattery=EventRules.DischargingLow(power.AC,power.Flags,power.Percent);
                if (display) result.Text[3]=Battery(power.Flags,power.Percent);
            }
            if ((needed & Trigger.Wsl)!=0)
            {
                try
                {
                    Process[] vm=Process.GetProcessesByName("vmmemWSL");
                    foreach (Process p in vm) p.Dispose();
                    result.Wsl=vm.Length>0;
                    result.WslClients=WslClients();
                    if (display) result.Text[5]=vm.Length>0 ? "Running" : "Not detected";
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
            var input=new LastInput { Size=(uint)Marshal.SizeOf(typeof(LastInput)) };
            if ((needed & Trigger.Break)!=0 && GetLastInputInfo(ref input))
                result.IdleMs=unchecked((uint)Environment.TickCount-input.Time);
            desktop.Fill(result);
            return result;
        }
    }
}
