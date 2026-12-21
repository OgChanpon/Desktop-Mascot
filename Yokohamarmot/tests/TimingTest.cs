using System;
using CodexDesktopPet;

class TimingTest
{
    static int Main()
    {
        if (SystemMonitor.Cpu(766,1000) != "23.4%" || SystemMonitor.Cpu(0,0) != "--" ||
            SystemMonitor.Cpu(11,10) != "--" || SystemMonitor.Cpu(0,1) != "100.0%") return 4;
        if (SystemMonitor.Uptime(19938000UL) != "05:32:18" ||
            SystemMonitor.Uptime(360000000UL) != "100:00:00") return 5;
        if (SystemMonitor.Battery(128,0) != "N/A" || SystemMonitor.Battery(0,255) != "N/A" ||
            SystemMonitor.Battery(8,87) != "87%  CHARGING" || SystemMonitor.Battery(1,87) != "87%") return 6;
        EventTests.Run();
        int[] durations = { 280,110,110,140,140,320 };
        int now=0, frames=0, next=durations[0], ticks=0;
        if(TickPolicy.Delay(true,false,300)!=20 || TickPolicy.Delay(false,true,0)!=500) return 1;
        // 100 idle cycles with an ideal clock, without WPF dispatcher jitter.
        while(now<110000)
        {
            int delay=TickPolicy.Delay(false,false,next-now);
            if(delay<1 || delay>100 || now+delay>next) return 2;
            now+=delay;
            ticks++;
            if(now==next) next+=durations[++frames%6];
        }
        Console.WriteLine("110s idle: old={0}, new={1}, frame changes={2}",now/20,ticks,frames);
        return frames==600 && ticks<now/20 ? 0 : 3;
    }
}
