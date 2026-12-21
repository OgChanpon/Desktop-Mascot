using System;

namespace CodexDesktopPet
{
    [Flags]
    internal enum Trigger
    {
        None=0, Cpu=1, Memory=2, Wsl=4, Startup=8, BuildOk=16, BuildError=32,
        Break=128, Battery=256,
        Resume=512, Disk=1024, Ac=2048, Full=4096, Offline=8192, Online=16384,
        Docker=32768, Media=131072,
        Poll=Cpu|Memory|Wsl|Break|Battery|Disk|Ac|Full|Offline|Online|Docker|Media,
        External=BuildOk|BuildError,
        All=Poll|Startup|Resume|External
    }

    internal sealed class Sample
    {
        public double Cpu = -1, Memory = -1;
        public bool? Wsl, Plugged, Full, Network, Docker, Media;
        public int[] WslClients;
        public bool LowDisk;
        public bool LowBattery;
        public long IdleMs = -1;
        public string[] Text;
    }

    // All times here are monotonic milliseconds. A missing sample cannot prove sustained load.
    internal sealed class EventRules
    {
        private long last=-1, hot, active;
        private bool? wsl, connected, plugged, full, docker, playing;
        private int[] clients;
        private long wslReady;
        private long diskReady, mediaReady;
        private static bool Rising(ref bool? old,bool? current)
        {
            bool fire=old==false && current==true;
            if(current.HasValue) old=current;
            return fire;
        }
        private long cpuReady, memoryReady, batteryReady;
        private const int Cooldown = 300000;

        public void Changed(Trigger t)
        {
            if ((t & Trigger.Cpu)!=0) { hot=0; cpuReady=0; }
            if ((t & Trigger.Memory)!=0) memoryReady=0;
            if ((t & Trigger.Wsl)!=0) { wsl=null; clients=null; wslReady=0; }
            if ((t & Trigger.Battery)!=0) batteryReady=0;
            if ((t & Trigger.Break)!=0) active=0;
        }

        public Trigger Check(Trigger enabled, Sample sample, long now)
        {
            long elapsed = last < 0 ? 0 : now-last;
            last=now;
            if (elapsed < 0 || elapsed > 5000)
            {
                active=hot=elapsed=0;
                clients=null;
                wsl=connected=plugged=full=docker=playing=null;
            }
            Trigger result=Trigger.None;
            if (Rising(ref plugged,sample.Plugged)) result|=Trigger.Ac;
            if (Rising(ref full,sample.Full) && sample.Plugged==true) result|=Trigger.Full;
            if (Rising(ref docker,sample.Docker)) result|=Trigger.Docker;
            if (sample.Network.HasValue)
            {
                if (connected.HasValue && connected!=sample.Network)
                    result|=sample.Network.Value ? Trigger.Online : Trigger.Offline;
                connected=sample.Network;
            }
            if (sample.LowDisk && now>=diskReady)
            {
                result|=Trigger.Disk;
                diskReady=now+Cooldown;
            }
            if (sample.Media.HasValue)
            {
                if (sample.Media.Value && (playing!=true || now>=mediaReady))
                {
                    result|=Trigger.Media;
                    mediaReady=now+180000;
                }
                playing=sample.Media;
            }
            result &= enabled;
            if ((enabled & Trigger.Cpu)!=0 && sample.Cpu>=90)
            {
                hot+=elapsed;
                if (hot>=10000 && now>=cpuReady)
                {
                    result|=Trigger.Cpu;
                    cpuReady=now+Cooldown;
                    hot=0;
                }
            }
            else hot=0;
            if ((enabled & Trigger.Memory)!=0 && sample.Memory>=90 && now>=memoryReady)
            {
                result|=Trigger.Memory;
                memoryReady=now+Cooldown;
            }
            if ((enabled & Trigger.Battery)!=0 && sample.LowBattery && now>=batteryReady)
            {
                result|=Trigger.Battery;
                batteryReady=now+Cooldown;
            }
            if ((enabled & Trigger.Wsl)!=0 && sample.Wsl.HasValue)
            {
                // WezTerm can spawn a new client against a VM already kept alive by Docker.
                bool started=wsl==false && sample.Wsl==true;
                if(clients!=null && sample.WslClients!=null)
                    foreach(int pid in sample.WslClients)
                        if(Array.IndexOf(clients,pid)<0) { started=true; break; }
                if(sample.WslClients!=null) clients=sample.WslClients;
                if(started && now>=wslReady)
                {
                    result|=Trigger.Wsl;
                    wslReady=now+10000;
                }
                wsl=sample.Wsl;
            }
            if ((enabled & Trigger.Break)==0 || sample.IdleMs<0 || sample.IdleMs>=300000)
                active=0;
            else
            {
                active+=elapsed;
                if (active>=7200000) { result|=Trigger.Break; active=0; }
            }
            return result;
        }

        internal static bool IsPlaying(string status)
        {
            return status=="Playing";
        }

        internal static bool DischargingLow(byte ac, byte flags, byte percent)
        {
            return ac==0 && (flags & (128|8))==0 && percent<=20;
        }

        internal static Trigger Parse(string[] args)
        {
            if (args.Length!=2) return Trigger.None;
            int code;
            if (args[0]=="--build-exit" && int.TryParse(args[1],out code))
                return code==0 ? Trigger.BuildOk : Trigger.BuildError;
            return Trigger.None;
        }
    }
}
