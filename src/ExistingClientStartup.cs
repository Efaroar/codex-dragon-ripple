using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DragonLauncher
{
    internal enum WarmHostState { Unchecked, Unavailable, Unverified, Managed, Disabled, Paused, Faulted, AnimationOnly, Unsupported }
    internal enum WarmStartupDecision { Cold, Replay, Cancelled, Unavailable }
    internal sealed class WarmStartupResult<T> where T : class
    {
        internal WarmStartupDecision Decision;
        internal T Target;
        internal string Reason;
        internal WarmHostState HostState;
        internal int ActivationCount;
    }

    // A timed-out read may finish later. Observations never publish native
    // identities; a timeout is terminal and cannot enter a subsequent launch.
    internal sealed class WarmObservation
    {
        private readonly object gate=new object();
        private bool open=true;
        internal void Publish(Action publish){lock(gate){if(open)publish();}}
        internal void Close(){lock(gate){open=false;}}
    }
    internal sealed class WarmStartupHooks<T> where T : class
    {
        internal Func<WarmObservation,T> Find;
        internal Func<T,bool> IsCurrent;
        internal Func<bool> IsRunning;
        internal Action<int> Activate;
        internal Func<T,WarmHostState> InspectHost;
        internal Func<bool,bool> AskRetry;
        // Optional pair. When both are set, an unhosted client is first offered
        // ONE ordinary exit carried out by this launcher after an explicit
        // "yes"; the manual Retry loop stays as the fallback.
        internal Func<bool> AskAssistedExit;
        internal Action<int> RequestExit;
        // Optional, with RequestExit. A client whose own host has retired the
        // wallpaper for this run (given up at startup, or faulted later) is
        // offered the same single exit instead of a replay that cannot bring
        // the wallpaper back. Declining keeps the client untouched.
        internal Func<bool> AskRetiredExit;
        internal Func<long> Elapsed;
        internal Action<int> Delay;
        internal Action ClearUncommitted;
        internal Func<Func<WarmObservation,object>,int,object> Read;
    }

    internal static class ExistingClientStartup
    {
        internal const int AutomaticTimeoutMilliseconds=8000;
        // Assisted exit: the request itself, then the wait for a verified absence.
        internal const int AssistedExitMilliseconds=30000,AssistedSettleMilliseconds=15000;
        // After-restart entry: how long the returning client may take to show its window.
        internal const int RestartWindowMilliseconds=45000;
        private static void Note(Action<string> log,string line){try{if(log!=null)log(line);}catch{}}
        internal static bool ShouldCoordinate(Settings settings,bool preview)
        {return !preview&&settings!=null&&String.IsNullOrWhiteSpace(settings.Exe)&&String.Equals(settings.AppId,BridgeClientIdentity.OfficialAppId,StringComparison.OrdinalIgnoreCase);}
        private static int Remaining(long deadline,long now)
        {return (int)Math.Max(0,Math.Min(AutomaticTimeoutMilliseconds,deadline-now));}
        private static string HostName(WarmHostState state)
        {
            switch(state){
                case WarmHostState.Unavailable:return "unavailable";
                case WarmHostState.Unverified:return "unverified";
                case WarmHostState.Managed:return "managed";
                case WarmHostState.Disabled:return "disabled";
                case WarmHostState.Paused:return "paused";
                case WarmHostState.Faulted:return "faulted";
                case WarmHostState.AnimationOnly:return "animation-only";
                case WarmHostState.Unsupported:return "unsupported";
                default:return "unchecked";
            }
        }
        private static bool Managed(WarmHostState state)
        {return state==WarmHostState.Managed||state==WarmHostState.Disabled||state==WarmHostState.Paused||state==WarmHostState.Faulted||state==WarmHostState.Unsupported;}
        // The wallpaper has ended for this client run and only a client restart
        // brings it back. Host inspection is reached only while the
        // configuration asks for a wallpaper: the control panel's "off" also
        // clears that setting, so a deliberate wallpaper-off never lands here.
        // A paused wallpaper resumes on request, and an unsupported layout would
        // meet the same layout again, so neither is retired in this sense.
        private static bool Retired(WarmHostState state)
        {return state==WarmHostState.Disabled||state==WarmHostState.Faulted;}
        private static void Record<T>(WarmStartupHooks<T> hooks,Action<string> log,long started,int activations,WarmHostState host,string decision,string reason) where T : class
        {
            try{if(log!=null)log("warm-start decision="+decision+" reason="+reason+" elapsedMs="+
                Math.Max(0,Math.Min(86400000,hooks.Elapsed()-started)).ToString(System.Globalization.CultureInfo.InvariantCulture)+
                " activationCount="+activations.ToString(System.Globalization.CultureInfo.InvariantCulture)+" hostState="+HostName(host));}catch{}
        }
        private static U Observe<T,U>(WarmStartupHooks<T> hooks,long deadline,Func<WarmObservation,U> read) where T : class
        {
            int remaining=Remaining(deadline,hooks.Elapsed());
            if(remaining<=0)throw new TimeoutException();
            U result=(U)hooks.Read(scope=>(object)read(scope),remaining);
            if(Remaining(deadline,hooks.Elapsed())<=0)throw new TimeoutException();
            return result;
        }
        private static WarmStartupResult<T> Result<T>(WarmStartupHooks<T> hooks,Action<string> log,long started,int activations,WarmHostState host,WarmStartupDecision decision,string reason,T target=null) where T : class
        {
            if(decision==WarmStartupDecision.Cold)hooks.ClearUncommitted();
            Record(hooks,log,started,activations,host,decision.ToString().ToLowerInvariant(),reason);
            return new WarmStartupResult<T>{Decision=decision,Reason=reason,Target=target,HostState=host,ActivationCount=activations};
        }

        // Every mutating activation is explicit and issued at most once. Reads
        // after activation are bounded by the ORIGINAL deadline. Only a later
        // user Retry can authorize a fresh absence check and the cold route.
        internal static WarmStartupResult<T> Decide<T>(bool wallpaper,WarmStartupHooks<T> hooks,Action<string> log=null) where T : class
        {
            long started=hooks.Elapsed(),deadline=started+AutomaticTimeoutMilliseconds;
            int activations=0;WarmHostState host=WarmHostState.Unchecked;T target;bool retired=false;
            try{
                target=Observe(hooks,deadline,scope=>hooks.Find(scope));
                if(target==null){
                    if(!Observe(hooks,deadline,scope=>hooks.IsRunning()))
                        return Result(hooks,log,started,activations,host,WarmStartupDecision.Cold,"no-running");
                    int budget=Math.Min(4000,Remaining(deadline,hooks.Elapsed()));
                    if(budget<=0)throw new TimeoutException();
                    activations=1;Record(hooks,log,started,activations,host,"activate","no-window");
                    try{hooks.Activate(budget);}
                    catch(Exception error){return Result(hooks,log,started,activations,host,WarmStartupDecision.Unavailable,
                        error.GetBaseException() is TimeoutException?"activation-timeout":"activation-failed");}
                    while(Remaining(deadline,hooks.Elapsed())>0){
                        target=Observe(hooks,deadline,scope=>hooks.Find(scope));
                        if(target!=null)break;
                        int delay=Math.Min(100,Remaining(deadline,hooks.Elapsed()));
                        if(delay>0)hooks.Delay(delay);
                    }
                    if(target==null)return Result(hooks,log,started,activations,host,WarmStartupDecision.Unavailable,"window-timeout");
                }
                if(!Observe(hooks,deadline,scope=>hooks.IsCurrent(target)))
                    return Result(hooks,log,started,activations,host,WarmStartupDecision.Unavailable,"target-ended");
                if(!wallpaper){
                    host=WarmHostState.AnimationOnly;
                    return Result(hooks,log,started,activations,host,WarmStartupDecision.Replay,"animation-only",target);
                }
                host=Observe(hooks,deadline,scope=>hooks.InspectHost(target));
                if(!Observe(hooks,deadline,scope=>hooks.IsCurrent(target)))
                    return Result(hooks,log,started,activations,host,WarmStartupDecision.Unavailable,"target-ended");
                if(Managed(host)){
                    retired=Retired(host)&&hooks.AskRetiredExit!=null&&hooks.RequestExit!=null;
                    if(!retired)return Result(hooks,log,started,activations,host,WarmStartupDecision.Replay,
                        activations==0?"existing-window":"window-recovered",target);
                }
            }catch(Exception error){return Result(hooks,log,started,activations,host,WarmStartupDecision.Unavailable,
                error.GetBaseException() is TimeoutException?"observation-timeout":"identity-unavailable");}
            return retired?NeedsExit(hooks,log,started,activations,host,"host-retired",hooks.AskRetiredExit):
                NeedsExit(hooks,log,started,activations,host);
        }

        // The official client restarts on its own after an update, without the
        // wallpaper host. The retired host starts this entry once. It only
        // observes and asks: no activation, no replay, and no cold start unless
        // the user agrees to the exit. null means there is nothing to offer and
        // nothing may be shown.
        internal static WarmStartupResult<T> DecideAfterRestart<T>(bool wallpaper,WarmStartupHooks<T> hooks,Action<string> log=null) where T : class
        {
            long started=hooks.Elapsed(),deadline=started+RestartWindowMilliseconds;
            WarmHostState host=WarmHostState.Unchecked;bool found=false;string outcome=wallpaper?null:"wallpaper-off";
            try{
                while(outcome==null){
                    if(!Observe(hooks,deadline,scope=>hooks.IsRunning())){outcome="not-running";break;}
                    T candidate=Observe(hooks,deadline,scope=>hooks.Find(scope));
                    found=candidate!=null;
                    if(found&&Observe(hooks,deadline,scope=>hooks.IsCurrent(candidate))){
                        host=Observe(hooks,deadline,scope=>hooks.InspectHost(candidate));
                        // A bootstrap window replaced meanwhile is looked up again.
                        if(Observe(hooks,deadline,scope=>hooks.IsCurrent(candidate))){if(Managed(host))outcome="already-hosted";break;}
                    }
                    found=false;
                    int delay=Math.Min(500,Remaining(deadline,hooks.Elapsed()));
                    if(delay<=0){outcome="no-window";break;}
                    hooks.Delay(delay);
                }
            }catch(Exception error){
                outcome=!(error.GetBaseException() is TimeoutException)?"identity-unavailable":(found?"observation-timeout":"no-window");
            }
            if(outcome!=null){Note(log,"after-restart outcome="+outcome);return null;}
            Note(log,"after-restart outcome=offer");
            return NeedsExit(hooks,log,started,0,host);
        }

        private static WarmStartupResult<T> NeedsExit<T>(WarmStartupHooks<T> hooks,Action<string> log,long started,int activations,WarmHostState host,
            string reason="host-unavailable",Func<bool> ask=null) where T : class
        {
            Record(hooks,log,started,activations,host,"needs-exit",reason);
            bool stillRunning=false;
            if(ask==null)ask=hooks.AskAssistedExit;
            if(ask!=null&&hooks.RequestExit!=null){
                if(!ask())
                    return Result(hooks,log,started,activations,host,WarmStartupDecision.Cancelled,"user-cancelled");
                // The user asked this launcher to exit the client: one ordinary,
                // unforced request. Whatever the request reports, only a fresh
                // verified absence permits cold; anything else falls back to the
                // manual loop below. A client that is still leaving can be
                // unverifiable for a moment, so a failed read is simply repeated.
                bool requested=false,present=false;string outcome=null;
                try{hooks.RequestExit(AssistedExitMilliseconds);requested=true;}catch{}
                long until=hooks.Elapsed()+AssistedSettleMilliseconds;
                for(;;){
                    try{
                        if(!Observe(hooks,hooks.Elapsed()+AutomaticTimeoutMilliseconds,scope=>hooks.IsRunning())){outcome="exited";break;}
                        present=true;
                    }catch{}
                    if(hooks.Elapsed()>=until)break;
                    hooks.Delay(250);
                }
                if(outcome==null)outcome=requested&&present?"still-running":"failed";
                Note(log,"assisted-exit outcome="+outcome);
                if(outcome=="exited")return Result(hooks,log,started,activations,host,WarmStartupDecision.Cold,"manual-retry-cold");
                stillRunning=true;Record(hooks,log,started,activations,host,"needs-exit","manual-retry-running");
            }
            for(;;){
                if(!hooks.AskRetry(stillRunning))
                    return Result(hooks,log,started,activations,host,WarmStartupDecision.Cancelled,"user-cancelled");
                // The user has now explicitly requested a new attempt after
                // fully exiting. Never activate again inside this decision loop.
                try{
                    bool running=Observe(hooks,hooks.Elapsed()+AutomaticTimeoutMilliseconds,scope=>hooks.IsRunning());
                    if(!running)return Result(hooks,log,started,activations,host,WarmStartupDecision.Cold,"manual-retry-cold");
                    stillRunning=true;Record(hooks,log,started,activations,host,"needs-exit","manual-retry-running");
                }catch(Exception error){return Result(hooks,log,started,activations,host,WarmStartupDecision.Unavailable,
                    error.GetBaseException() is TimeoutException?"observation-timeout":"identity-unavailable");}
            }
        }

        internal static object BoundedRead(Func<WarmObservation,object> read,int milliseconds)
        {
            var scope=new WarmObservation();Task<object> work=Task.Run(()=>read(scope));
            work.ContinueWith(task=>{var ignored=task.Exception;},TaskContinuationOptions.OnlyOnFaulted);
            try{
                if(!work.Wait(Math.Max(1,milliseconds)))throw new TimeoutException("warm-observation-timeout");
                return work.GetAwaiter().GetResult();
            }finally{scope.Close();}
        }
        private static ExistingReplayTarget FindVerified(ExistingReplayTarget.UncommittedSearch search)
        {
            var target=search.Find();
            if(target==null)return null;
            uint pid=BridgeActivation.WindowProcessId(target.Window);
            using(var process=BridgeNative.OpenReadProcess(pid)){
                long created;IntPtr handle=process.DangerousGetHandle();
                if(!BridgeNative.IsAlive(handle)||!BridgeNative.CreationTime(handle,out created))return null;
                using(var official=CodexDragon.Official.OfficialIdentityResolver.VerifyProcess((int)pid,created)){
                    if(!BridgeNative.SameSession(pid)||!target.IsCurrent||BridgeActivation.WindowProcessId(target.Window)!=pid||
                        !String.Equals(official.Executable,BridgeNative.ImagePath(handle),StringComparison.OrdinalIgnoreCase))return null;
                }
            }
            return target;
        }
        private static WarmHostState InspectHost(Settings settings,string root,ExistingReplayTarget target,Action<string> log)
        {
            uint pid=BridgeActivation.WindowProcessId(target.Window);
            using(var session=BridgeActivation.Discover(root,pid,log)){
                if(session==null)return WarmHostState.Unavailable;
                var identity=BridgeClientIdentity.Attest(settings,root,session,log);
                if(identity==null||!target.IsCurrent)return WarmHostState.Unverified;
                using(var process=BridgeNative.OpenReadProcess(pid)){
                    long created;IntPtr handle=process.DangerousGetHandle();
                    if(!BridgeNative.IsAlive(handle)||!BridgeNative.CreationTime(handle,out created)||
                        !identity.Matches(pid,created,BridgeNative.ImagePath(handle))||
                        BridgeActivation.WindowProcessId(target.Window)!=pid)return WarmHostState.Unverified;
                }
                BridgeStatus status=session.LastStatus;
                if(status==null||session.HostExited||!target.IsCurrent)return WarmHostState.Unverified;
                return ClassifyManagedHost(status);
            }
        }
        internal static WarmHostState ClassifyManagedHost(BridgeStatus status)
        {
            // User disable retires decoration with MediaCode=6. Preserve that
            // explicit intent instead of diagnosing it as a renderer failure.
            if(status.DesiredMode=="disabled")return WarmHostState.Disabled;
            // Code 7: the client's current layout cannot carry the wallpaper.
            // A restart meets the same layout, so it is kept apart from faults
            // that a restart clears.
            if(status.MediaCode==7)return WarmHostState.Unsupported;
            if(status.MediaCode>=6)return WarmHostState.Faulted;
            if(status.Disabled)return WarmHostState.Disabled;
            if(status.DesiredMode=="user-paused"||status.MediaCode==5)return WarmHostState.Paused;
            return WarmHostState.Managed;
        }
        private static bool AskRetry(bool stillRunning)
        {
            string text=(stillRunning?"仍检测到 Codex 后台进程，尚未重新启动。\n\n":"当前 Codex 不是由本包建立的可验证壁纸会话；仅重播动画不会启用动态壁纸。\n\n")+
                "请先保存工作，再从 Codex 完整退出。只关闭窗口可能仍保留后台进程。\n\n"+
                "完整退出后点击“重试”，将从本包重新启动并启用壁纸；点击“取消”保留当前客户端。\n\n"+
                "本提示不会关闭或终止 Codex。你可以切换到 Codex 操作。";
            // Unowned dialog: only this launcher's thread is modal. The Codex
            // window is neither disabled nor covered by an animation/input guard.
            return System.Windows.Forms.MessageBox.Show(text,"Codex 动态壁纸",System.Windows.Forms.MessageBoxButtons.RetryCancel,
                System.Windows.Forms.MessageBoxIcon.Information,System.Windows.Forms.MessageBoxDefaultButton.Button2)==System.Windows.Forms.DialogResult.Retry;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int MessageBoxW(IntPtr owner,string text,string caption,uint type);
        private static bool AskAssistedExit(bool afterRestart,bool retired=false)
        {
            string text=(afterRestart?"Codex 刚才重新启动过（通常是刚更新完），这次启动没有接上动态壁纸。\n\n":
                retired?"这次 Codex 运行期间，动态壁纸已经停用（启动时没有接上，或中途出了故障），要等 Codex 重新启动才能恢复；仅重播动画不会让壁纸回来。\n\n":
                "当前 Codex 不是由本包建立的可验证壁纸会话（例如从官方图标打开，或更新后自己重新启动过）；仅重播动画不会启用动态壁纸。\n\n")+
                "要现在退出 Codex，并带启动动画和壁纸重新启动吗？\n\n"+
                "退出会中断 Codex 里正在本机运行的任务，请先确认可以中断。\n\n"+
                "“是”：按正常方式请求 Codex 退出（不强制结束进程），退出后从本包重新启动。\n"+
                "“否”：保留当前的 Codex，不做任何改动。";
            // MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2 | MB_TOPMOST. The after-restart
            // entry has no foreground right, so the box must stay visible without
            // taking focus; the default answer keeps the client.
            return MessageBoxW(IntPtr.Zero,text,"Codex 动态壁纸",0x00000004u|0x00000020u|0x00000100u|0x00040000u)==6;
        }
        // afterRestart: started by a retired host once the client came back on
        // its own. A null result means there was nothing to offer.
        internal static WarmStartupResult<ExistingReplayTarget> Resolve(Settings settings,string root,Action<string> log,bool afterRestart=false)
        {
            var clock=Stopwatch.StartNew();
            var search=new ExistingReplayTarget.UncommittedSearch(settings,root,log);
            var hooks=new WarmStartupHooks<ExistingReplayTarget>{
                Find=scope=>FindVerified(search),IsCurrent=target=>target.IsCurrent,
                IsRunning=()=>CodexDragon.Official.OfficialIdentityResolver.IsOfficialRunning(),
                Activate=budget=>{AppActivation.OpenBounded(settings,budget);},
                InspectHost=target=>InspectHost(settings,root,target,log),AskRetry=AskRetry,
                AskAssistedExit=()=>AskAssistedExit(afterRestart),AskRetiredExit=()=>AskAssistedExit(false,true),RequestExit=AssistedExit.Request,
                Elapsed=()=>clock.ElapsedMilliseconds,Delay=Thread.Sleep,
                ClearUncommitted=NativeHandoff.ClearUncommittedBridgeTarget,Read=BoundedRead
            };
            if(afterRestart)return DecideAfterRestart(settings.WallpaperEnabled,hooks,log);
            var result=Decide(settings.WallpaperEnabled,hooks,log);
            if(result.Decision==WarmStartupDecision.Replay&&!result.Target.CommitSelection())
                return Result(hooks,log,0,result.ActivationCount,result.HostState,WarmStartupDecision.Unavailable,"target-ended");
            return result;
        }
    }

    // One ordinary application-exit request through the Windows Restart
    // Manager: the end-session path that a sign-out, an installer or a Store
    // update uses. RmForceShutdown is never set and no process is terminated,
    // so a client that declines or does not answer simply stays up.
    internal static class AssistedExit
    {
        // RM_UNIQUE_PROCESS: DWORD pid + FILETIME creation, 12 bytes.
        [StructLayout(LayoutKind.Sequential)] internal struct UniqueProcess{public int Pid;public uint CreatedLow,CreatedHigh;}
        [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)] static extern int RmStartSession(out uint session,int flags,StringBuilder key);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint session);
        [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)] static extern int RmRegisterResources(uint session,uint fileCount,string[] files,uint processCount,[In] UniqueProcess[] processes,uint serviceCount,string[] services);
        [DllImport("rstrtmgr.dll")] static extern int RmGetList(uint session,out uint needed,ref uint count,IntPtr list,ref uint reasons);
        [DllImport("rstrtmgr.dll")] static extern int RmShutdown(uint session,uint flags,IntPtr status);
        const int ProcessInfoBytes=668; // sizeof(RM_PROCESS_INFO)

        internal static UniqueProcess Identify(int pid,long created)
        {return new UniqueProcess{Pid=pid,CreatedLow=unchecked((uint)created),CreatedHigh=unchecked((uint)(created>>32))};}

        // Returns the Restart Manager code; 0 means every registered process left.
        internal static int Shutdown(UniqueProcess[] processes)
        {
            uint session;var key=new StringBuilder(64);
            int code=RmStartSession(out session,0,key);if(code!=0)return code;
            try{
                code=RmRegisterResources(session,0,null,(uint)processes.Length,processes,0,null);if(code!=0)return code;
                uint needed=0,count=0,reasons=0;
                code=RmGetList(session,out needed,ref count,IntPtr.Zero,ref reasons);
                if(code==234&&needed>0&&needed<=64){
                    IntPtr list=Marshal.AllocHGlobal(checked((int)needed*ProcessInfoBytes));
                    try{count=needed;code=RmGetList(session,out needed,ref count,list,ref reasons);}finally{Marshal.FreeHGlobal(list);}
                }
                if(code!=0)return code;
                return RmShutdown(session,0,IntPtr.Zero);
            }finally{RmEndSession(session);}
        }

        internal static void Request(int budget)
        {
            var targets=new List<UniqueProcess>();
            var running=CodexDragon.Official.OfficialIdentityResolver.FindRunning();
            // Identity leases keep package files open; release them before the client is asked to leave.
            try{foreach(var item in running)targets.Add(Identify(item.Pid,item.Created));}
            finally{foreach(var item in running)item.Dispose();}
            if(targets.Count==0)return;
            UniqueProcess[] processes=targets.ToArray();
            Task<int> work=Task.Run(()=>Shutdown(processes));
            work.ContinueWith(task=>{var ignored=task.Exception;},TaskContinuationOptions.OnlyOnFaulted);
            if(!work.Wait(Math.Max(1,budget)))throw new TimeoutException("assisted-exit-timeout");
            if(work.GetAwaiter().GetResult()!=0)throw new InvalidOperationException("assisted-exit-declined");
        }
    }
}
