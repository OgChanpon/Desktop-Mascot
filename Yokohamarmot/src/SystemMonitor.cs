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
        private static string ReadWsl()
        {
            Process[] vm = Process.GetProcessesByName("vmmemWSL");
            foreach (Process p in vm) p.Dispose();
            return vm.Length > 0 ? "Running" : "Not detected";
        }

        // One background reader per visible session. Kernel time includes idle time.
        internal string[] Read()
        {
            string[] values = { "--", "--", "--", "--", Uptime(GetTickCount64()), "--" };
            long idle, kernel, user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                if (sampled) values[0] = Cpu(idle-lastIdle, kernel+user-lastTotal);
                lastIdle = idle;
                lastTotal = kernel+user;
                sampled = true;
            }
            var memory = new Memory { Length = (uint)Marshal.SizeOf(typeof(Memory)) };
            if (GlobalMemoryStatusEx(ref memory) && memory.Total >= memory.Available)
                values[1] = GB(memory.Total-memory.Available) + " / " + GB(memory.Total) + " GB";
            try { values[2] = GB((ulong)new DriveInfo("C").AvailableFreeSpace) + " GB FREE"; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Power power;
            if (GetSystemPowerStatus(out power)) values[3] = Battery(power.Flags, power.Percent);
            try { values[5] = ReadWsl(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return values;
        }
    }
}
