using System;
using System.Collections.Generic;
using System.Security.Principal;
using System.Threading;
using System.Windows.Threading;

namespace CodexDesktopPet
{
    // Fixed local signals only. No command, path, repository or key data crosses the boundary.
    internal sealed class EventSignals : IDisposable
    {
        private readonly List<EventWaitHandle> handles=new List<EventWaitHandle>();
        private readonly List<RegisteredWaitHandle> waits=new List<RegisteredWaitHandle>();
        private volatile bool closed;

        private static string Name(Trigger kind)
        {
            using (var id=WindowsIdentity.GetCurrent())
                return @"Local\Yokohamarmot." + id.User.Value + "." + kind;
        }

        internal static int Send(Trigger kind)
        {
            if (kind==Trigger.None) return 2;
            try
            {
                using (var signal=EventWaitHandle.OpenExisting(Name(kind)))
                    return signal.Set() ? 0 : 3;
            }
            catch (WaitHandleCannotBeOpenedException) { return 3; }
            catch (UnauthorizedAccessException) { return 3; }
            catch (System.IO.IOException) { return 3; }
        }

        internal EventSignals(Trigger enabled, Dispatcher ui, Action<Trigger> receive)
        {
            try
            {
                foreach (Trigger kind in new[] {Trigger.BuildOk,Trigger.BuildError})
                {
                    if ((enabled & kind)==0) continue;
                    Trigger captured=kind;
                    var signal=new EventWaitHandle(false,EventResetMode.AutoReset,Name(kind));
                    handles.Add(signal);
                    waits.Add(ThreadPool.RegisterWaitForSingleObject(signal,delegate {
                        if (!closed && !ui.HasShutdownStarted)
                            ui.BeginInvoke(new Action(delegate { if (!closed) receive(captured); }));
                    },null,Timeout.Infinite,false));
                }
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            closed=true;
            foreach (var wait in waits) wait.Unregister(null);
            foreach (var handle in handles) handle.Dispose();
            waits.Clear();
            handles.Clear();
        }
    }
}
