using System;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading.Tasks;

namespace CodexDesktopPet
{
    internal sealed class DesktopStatus
    {
        // Access WinRT through the framework projection so build.cmd needs no Windows SDK.
        private object manager;
        private Type managerType, sessionType;
        private Task request;
        private long retry;
        private readonly Stopwatch time=Stopwatch.StartNew();

        private static Type WinType(string name)
        {
            return Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSession"+
                name+", Windows.Media.Control, ContentType=WindowsRuntime",true);
        }

        private bool? Media()
        {
            if (time.ElapsedMilliseconds<retry) return null;
            try
            {
                if (manager==null)
                {
                    if (request==null)
                    {
                        managerType=WinType("Manager");
                        sessionType=WinType("");
                        var operation=managerType.GetMethod("RequestAsync").Invoke(null,null);
                        Type helpers=Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",true);
                        foreach (var method in helpers.GetMethods(BindingFlags.Public|BindingFlags.Static))
                        {
                            if (method.Name!="AsTask" || method.GetGenericArguments().Length!=1 ||
                                method.GetParameters().Length!=1 ||
                                method.GetParameters()[0].ParameterType.Name!="IAsyncOperation`1") continue;
                            request=(Task)method.MakeGenericMethod(managerType).Invoke(null,new[]{operation});
                            break;
                        }
                        if(request==null) throw new NotSupportedException();
                    }
                    if (!request.IsCompleted) return null;
                    manager=request.GetType().GetProperty("Result").GetValue(request,null);
                    request=null;
                }
                var current=managerType.GetMethod("GetCurrentSession").Invoke(manager,null);
                if (current==null) return false;
                var methodInfo=sessionType.GetMethod("GetPlaybackInfo");
                var info=methodInfo.Invoke(current,null);
                if(info==null) return null;
                var type=methodInfo.ReturnType;
                // Use the playback state even when a browser omits the media type.
                string status=Convert.ToString(type.GetProperty("PlaybackStatus").GetValue(info,null));
                return EventRules.IsPlaying(status);
            }
            catch(Exception ex)
            {
                Trace.WriteLine(ex.Message);
                manager=null;
                request=null;
                retry=time.ElapsedMilliseconds+60000;
                return null;
            }
        }

        private static bool? Network()
        {
            try
            {
                foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces())
                    if(adapter.OperationalStatus==OperationalStatus.Up &&
                       adapter.NetworkInterfaceType!=NetworkInterfaceType.Loopback &&
                       adapter.GetIPProperties().GatewayAddresses.Count>0) return true;
                return false;
            }
            catch (NetworkInformationException) { return null; }
        }

        internal void Fill(Sample sample)
        {
            try { sample.Network=Network(); }
            catch (Exception ex) { Trace.WriteLine(ex.Message); }
            sample.Media=Media();
            try
            {
                Process[] apps=Process.GetProcessesByName("Docker Desktop");
                foreach(var app in apps) app.Dispose();
                sample.Docker=apps.Length>0;
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
