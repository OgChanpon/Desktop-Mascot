using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CodexDesktopPet
{
    internal sealed partial class PetApplication
    {
        private Trigger enabledEvents=Trigger.All;
        private bool eventPlaying;
        private EventSignals signals;
        private readonly DispatcherTimer poll=new DispatcherTimer { Interval=TimeSpan.FromSeconds(2) };
        private SystemMonitor reader;
        private bool busy, displaying, stopping;
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private EventRules rules=new EventRules();
        private readonly Dictionary<Trigger,long> pending=new Dictionary<Trigger,long>();
        private static readonly Trigger[] order = { Trigger.Startup,Trigger.Resume,Trigger.BuildError,
            Trigger.BuildOk,Trigger.Wsl,Trigger.Docker,Trigger.Battery,
            Trigger.Memory,Trigger.Cpu,Trigger.Disk,Trigger.Offline,Trigger.Online,Trigger.Ac,
            Trigger.Full,Trigger.Break,Trigger.Media };
        private static readonly string[] songs = { "sway","clap","bounce","parapara","guitar" };

        private void Hold(string name,string original,int index,int milliseconds)
        {
            Animation source=animations[original];
            var durations=(int[])source.Durations.Clone();
            durations[index]=milliseconds;
            animations.Add(name,new Animation { Row=source.Row,Frames=source.Frames,Durations=durations });
        }

        private void RegisterReactions()
        {
            Hold("wsl-mie","mie",7,3000);
            Hold("break-watch","check-watch",3,3000);
            Hold("long-wave","wave",2,2000);
            Hold("alarm","scream",3,2000);
            Hold("cheer","victory",3,1400);
            Hold("hello","salute",4,1200);
        }

        private void PowerChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if(e.Mode!=Microsoft.Win32.PowerModes.Resume || window.Dispatcher.HasShutdownStarted) return;
            window.Dispatcher.BeginInvoke(new Action(delegate {
                if(stopping || !window.IsVisible) return;
                pending.Clear();
                rules=new EventRules();
                RefreshPolling(true);
                ScheduleGesture();
                QueueEvent(Trigger.Resume);
            }));
        }

        private void ConnectSignals()
        {
            if (signals!=null) { signals.Dispose(); signals=null; }
            if ((enabledEvents & Trigger.External)==0) return;
            try { signals=new EventSignals(enabledEvents,window.Dispatcher,QueueEvent); }
            catch (Exception e)
            {
                enabledEvents &= ~Trigger.External;
                MessageBox.Show(e.Message,"ビルド通知を開始できません");
            }
        }

        private void SetupEvents()
        {
            if (selfTest) return;
            poll.Tick+=delegate { Collect(); };
            Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChanged;
            ConnectSignals();
            ScheduleGesture();
            QueueEvent(Trigger.Startup);
            PlayPending();
            RefreshPolling(false);
        }

        private void StopEvents()
        {
            stopping=true;
            if(!selfTest) Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerChanged;
            poll.Stop();
            reader=null;
            if (signals!=null) signals.Dispose();
            pending.Clear();
        }

        // One sampler for both the desktop reactions and the optional bubble.
        private void RefreshPolling(bool reset)
        {
            if (selfTest || stopping) return;
            bool visible=window.IsVisible;
            bool show=visible && monitor!=null && monitor.IsVisible;
            if (!visible) pending.Clear();
            if (!visible)
            {
                poll.Stop();
                displaying=false;
                reader=null;
                rules=new EventRules();
                return;
            }
            bool open=show && !displaying;
            displaying=show;
            if (reader==null || reset) reader=new SystemMonitor();
            if (!poll.IsEnabled || open || reset)
            {
                poll.Stop();
                Collect();
                poll.Start();
            }
        }

        private void Collect()
        {
            if (busy || reader==null || stopping) return;
            var source=reader;
            Trigger mask=enabledEvents & Trigger.Poll;
            bool display=displaying;
            busy=true;
            var dispatcher=window.Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate {
                Sample sample=null;
                try { sample=source.Read(mask,display); }
                catch (Exception error) { Trace.WriteLine(error); }
                long stamp=clock.ElapsedMilliseconds;
                if (dispatcher.HasShutdownStarted) return;
                dispatcher.BeginInvoke(new Action(delegate {
                    busy=false;
                    if (stopping || reader==null) return;
                    if (source!=reader) { Collect(); return; }
                    if (display && displaying) monitor.RenderValues(sample==null ? null : sample.Text);
                    if (sample!=null && mask!=Trigger.None)
                    {
                        Trigger fired=rules.Check(mask,sample,stamp);
                        foreach (Trigger t in order) if ((fired & t)!=0) QueueEvent(t);
                    }
                    if (!display && displaying) Collect();
                }));
            });
        }

        private void QueueEvent(Trigger kind)
        {
            if (stopping || !window.IsVisible || manual || preview || (enabledEvents & kind)==0) return;
            pending[kind]=clock.ElapsedMilliseconds+15000;
        }

        // Real events can interrupt a random gesture. Never interrupt a manual selection.

        private void PlayPending()
        {
            if (pending.Count==0) return;
            if (manual || preview) { pending.Clear(); return; }
            if (eventPlaying || glasses!=null) return;
            foreach (Trigger kind in order)
            {
                long expiry;
                if (!pending.TryGetValue(kind,out expiry)) continue;
                pending.Remove(kind);
                if (clock.ElapsedMilliseconds>=expiry || (enabledEvents & kind)==0) continue;
                switch(kind)
                {
                    case Trigger.Startup: StartAction("hello",1); break;
                    case Trigger.Resume: StartAction("wake",1); break;
                    case Trigger.BuildOk: StartAction("jump",2); break;
                    case Trigger.Full: StartAction("long-wave",1); break;
                    case Trigger.Wsl: StartAction("wsl-mie",1); break;
                    case Trigger.Docker: StartAction("sunglasses",1); break;
                    case Trigger.Battery:
                    case Trigger.Memory: StartAction("sad",1); break;
                    case Trigger.Break: StartAction("break-watch",1); break;
                    case Trigger.Disk:
                    case Trigger.Offline: StartAction("panic",1); break;
                    case Trigger.Ac:
                    case Trigger.Online: StartAction("cheer",1); break;
                    case Trigger.Media:
                        StartAction(songs[random.Next(songs.Length)],1);
                        break;
                    default: StartAction("alarm",1); break;
                }
                eventPlaying=true;
                return;
            }
        }

        private void CheckEventActions()
        {
            Trigger saved=enabledEvents;
            enabledEvents=Trigger.All;
            string[] expected={ "hello","wake","alarm","jump","wsl-mie",
                "sunglasses","sad","sad","alarm","panic","panic","cheer","cheer","long-wave",
                "break-watch",null };
            for (int i=0; i<order.Length; ++i)
            {
                StartRandomAction();
                QueueEvent(order[i]);
                PlayPending();
                if (!eventPlaying || (expected[i]==null ? Array.IndexOf(songs,currentAnimation)<0 :
                    currentAnimation!=expected[i]) || animationLoops!=(order[i]==Trigger.BuildOk ? 2 : 1))
                    throw new InvalidOperationException("Event: "+order[i]);
            }
            StartAction("guitar",-1);
            manual=true;
            QueueEvent(Trigger.Cpu);
            PlayPending();
            if (currentAnimation!="guitar" || pending.Count!=0)
                throw new InvalidOperationException("Manual override");
            enabledEvents=saved;
            StartIdle();
        }
    }
}
