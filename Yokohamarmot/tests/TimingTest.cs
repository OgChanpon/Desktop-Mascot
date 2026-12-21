using System;
using CodexDesktopPet;

class TimingTest
{
    static int Main()
    {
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
