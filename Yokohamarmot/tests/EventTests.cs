using System;
using CodexDesktopPet;

internal static class EventTests
{
    private static void Expect(bool ok,string name)
    {
        if (!ok) throw new Exception("Failed: "+name);
    }
    internal static void Run()
    {
        var r=new EventRules();
        var s=new Sample { Cpu=90, Memory=90, LowBattery=true, Wsl=true, IdleMs=0 };
        Expect(r.Check(Trigger.None,s,0)==0,"opt-in");
        Expect(r.Check(Trigger.All,s,0)==(Trigger.Memory|Trigger.Battery),"first WSL sample and inclusive thresholds");
        for (int i=2;i<10;i+=2) Expect(r.Check(Trigger.All,s,i*1000)==0,"under 10 seconds");
        Expect(r.Check(Trigger.All,s,10000)==Trigger.Cpu,"10 seconds");
        for(int i=12;i<300;i+=2) Expect(r.Check(Trigger.All,s,i*1000)==0,"cooldown");
        Expect(r.Check(Trigger.All,s,300000)==(Trigger.Memory|Trigger.Battery),"cooldown expires");
        s.Wsl=false;
        Expect(r.Check(Trigger.All,s,302000)==0,"WSL stopped");
        s.Wsl=true;
        Expect(r.Check(Trigger.All,s,304000)==Trigger.Wsl,"WSL starts");
        Expect(r.Check(Trigger.All,s,306000)==0,"WSL still up");
        r=new EventRules();
        for(int i=0;i<=20000;i+=2000)
        {
            s.Cpu=i==10000 ? 89.99 : 99;
            Expect(r.Check(Trigger.Cpu,s,i)==(i==20000?Trigger.Cpu:Trigger.None),"CPU dip");
        }
        r=new EventRules();
        for(int i=0;i<=7200000;i+=2000)
            Expect(r.Check(Trigger.Break,s,i)==(i==7200000?Trigger.Break:Trigger.None),"break after 2 hours");
        for(int i=7202000;i<=14400000;i+=2000)
        {
            s.IdleMs=i==9000000?300000:0;
            Expect(r.Check(Trigger.Break,s,i)==0,"idle resets clock");
        }
        Expect(EventRules.DischargingLow(0,2,20) && !EventRules.DischargingLow(0,2,21) &&
            !EventRules.DischargingLow(1,2,10) && !EventRules.DischargingLow(0,8,10) &&
            !EventRules.DischargingLow(0,128,0) && !EventRules.DischargingLow(255,255,255),"power");
        Expect(EventRules.Parse(new[]{"--build-exit","0"})==Trigger.BuildOk &&
            EventRules.Parse(new[]{"--build-exit","-9"})==Trigger.BuildError &&
            EventRules.Parse(new[]{"--unknown","other"})==0 &&
            EventRules.Parse(new[]{"--build-exit","bad"})==0,"notification parser");
        r=new EventRules();
        s.Cpu=95;
        for (int i=0;i<=8000;i+=2000) r.Check(Trigger.Cpu,s,i);
        Expect(r.Check(Trigger.Cpu,s,20000)==0,"suspend interrupts high load");
        r.Changed(Trigger.Wsl);
        Expect(r.Check(Trigger.Wsl,s,22000)==0,"WSL re-enable");
        var rng=new Random(12345);
        int[] lows={5,20,60,180}, highs={15,40,120,300};
        for(int i=0;i<4;i++)
            for(int n=0;n<1000;n++)
            {
                long delay=GesturePolicy.Next(rng,i,123)-123;
                Expect(delay>=lows[i]*1000 && delay<=highs[i]*1000,"gesture delay");
            }
        Expect(GesturePolicy.Next(rng,4,123)==long.MaxValue,"off");
        var choices=new System.Collections.Generic.List<string>(
            "idle right left wave jump failed waiting thinking review yawn sleep wake stretch petted dangling fall land ramen coffee sunglasses fast-typing victory panic doze check-watch sway clap guitar bounce parapara mie salute".Split(' '));
        string last=null; int repeats=0;
        var seen=new System.Collections.Generic.HashSet<string>();
        int weight=0;
        foreach(string id in choices) weight+=GesturePolicy.Weight(id);
        Expect(weight==104,"motion weights");
        for(int i=0;i<50000;i++)
        {
            string id=GesturePolicy.Pick(rng,choices);
            if (id==last) repeats++;
            last=id;
            seen.Add(id);
        }
        Expect(repeats>0,"allow consecutive selections");
        Console.WriteLine("Consecutive picks: "+repeats);
        Expect(seen.Count==32,"full pool");
        var deck=new ShuffleDeck();
        string prior=null;
        for(int round=0;round<1000;round++)
        {
            seen.Clear();
            for(int j=0;j<choices.Count;j++)
            {
                string pick=deck.Draw(rng,choices);
                Expect(seen.Add(pick) && prior!=pick,"duplicate in shuffle or across boundary");
                prior=pick;
            }
            Expect(seen.SetEquals(choices),"shuffle coverage");
        }
        Console.WriteLine("Shuffle: 1000 complete rounds OK");
        var rate=new InputRate();
        for(int i=0;i<7;i++) { rate.Hit(i*100); rate.Hit(i*100+1); }
        Expect(!rate.Fast(600),"ignore close pairs");
        rate.Hit(700);
        Expect(rate.Fast(701) && !rate.Fast(1550),"fast typing");
        s=new Sample { Network=true, Docker=true, Plugged=true, Full=true, Media=false };
        r=new EventRules();
        Expect(r.Check(Trigger.All,s,0)==0,"baseline");
        s.Network=s.Docker=s.Plugged=s.Full=false;
        s.LowDisk=true;
        Expect(r.Check(Trigger.All,s,2000)==(Trigger.Disk|Trigger.Offline),"disk and disconnect");
        s.Media=s.Network=s.Docker=s.Plugged=s.Full=true;
        Expect(r.Check(Trigger.All,s,4000)==(Trigger.Media|Trigger.Online|Trigger.Docker|Trigger.Ac|Trigger.Full),"rising edges");
        for(int i=6000;i<184000;i+=2000) Expect(r.Check(Trigger.All,s,i)==0,"no duplicate");
        Expect(r.Check(Trigger.All,s,184000)==Trigger.Media,"media repeat");
        Expect(EventRules.IsPlaying("Playing") && !EventRules.IsPlaying("Paused") &&
            !EventRules.IsPlaying("Stopped") && !EventRules.IsPlaying(null),"media state");
        s.Media=false;
        Expect(r.Check(Trigger.Media,s,186000)==0,"pause");
        s.Media=true;
        Expect(r.Check(Trigger.Media,s,188000)==Trigger.Media,"resume");
        Console.WriteLine("PC events and 50000 random draws: OK");
    }
}
