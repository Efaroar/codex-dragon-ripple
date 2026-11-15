using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DragonLauncher {
internal static class ExistingClientStartupTests {
    static int checks;
    static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
    sealed class Target {internal bool Current=true;}
    sealed class Fixture {
        internal long Now;
        internal int Finds,Activations,Inspections,Prompts,RunningChecks,Clears;
        internal Target Window=new Target();
        internal WarmHostState Host=WarmHostState.Managed;
        internal Func<int,Target> FindBehavior;
        internal Func<int,bool> RunningBehavior;
        internal Func<int,bool> RetryBehavior;
        internal Action<int> ActivationBehavior;
        internal Action InspectionBehavior;
        internal readonly List<string> Logs=new List<string>();
        internal readonly List<bool> PromptStillRunning=new List<bool>();
        internal readonly List<int> ActivationBudgets=new List<int>();
        internal WarmStartupHooks<Target> Hooks;
        internal Fixture(){
            Hooks=new WarmStartupHooks<Target>{
                Find=scope=>{Finds++;Now+=10;return FindBehavior==null?Window:FindBehavior(Finds);},
                IsCurrent=target=>target.Current,
                IsRunning=()=>{RunningChecks++;Now+=10;return RunningBehavior==null||RunningBehavior(RunningChecks);},
                Activate=budget=>{Activations++;ActivationBudgets.Add(budget);Now+=10;if(ActivationBehavior!=null)ActivationBehavior(budget);},
                InspectHost=target=>{Inspections++;Now+=10;if(InspectionBehavior!=null)InspectionBehavior();return Host;},
                AskRetry=still=>{Prompts++;PromptStillRunning.Add(still);Now+=12000;return RetryBehavior!=null&&RetryBehavior(Prompts);},
                Elapsed=()=>Now,Delay=ms=>Now+=ms,ClearUncommitted=()=>Clears++,
                Read=(read,budget)=>{var scope=new WarmObservation();try{return read(scope);}finally{scope.Close();}}
            };
        }
        internal WarmStartupResult<Target> Run(bool wallpaper=true){return ExistingClientStartup.Decide(wallpaper,Hooks,Logs.Add);}
        internal int AssistedPrompts,ExitRequests;
        internal Func<int,bool> AssistedBehavior;
        internal Action<int> ExitBehavior;
        internal readonly List<int> ExitBudgets=new List<int>();
        internal Fixture Assisted(){
            Hooks.AskAssistedExit=()=>{AssistedPrompts++;Now+=5000;return AssistedBehavior!=null&&AssistedBehavior(AssistedPrompts);};
            Hooks.RequestExit=budget=>{ExitRequests++;ExitBudgets.Add(budget);Now+=1000;if(ExitBehavior!=null)ExitBehavior(budget);};
            return this;
        }
        internal int RetiredPrompts;
        internal Func<int,bool> RetiredBehavior;
        internal Fixture Retired(){
            Assisted();
            Hooks.AskRetiredExit=()=>{RetiredPrompts++;Now+=5000;return RetiredBehavior!=null&&RetiredBehavior(RetiredPrompts);};
            return this;
        }
        internal WarmStartupResult<Target> RunAfterRestart(bool wallpaper=true){return ExistingClientStartup.DecideAfterRestart(wallpaper,Hooks,Logs.Add);}
        internal bool Logged(string text){foreach(string line in Logs)if(line.Contains(text))return true;return false;}
    }
    // The launcher may exit an unhosted client only after an explicit "yes",
    // with one ordinary request, and may go cold only on a verified absence.
    static void AssistedExitCases(){
        var f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();var r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cancelled&&r.Reason=="user-cancelled","declined offer keeps the client");
        Check(f.AssistedPrompts==1&&f.ExitRequests==0&&f.Prompts==0&&f.Clears==0&&f.Activations==0,"declined offer sends no exit request and no second prompt");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.AssistedBehavior=n=>true;f.RunningBehavior=n=>false;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cold&&r.Reason=="manual-retry-cold","accepted offer with verified absence permits cold");
        Check(f.ExitRequests==1&&f.ExitBudgets[0]==ExistingClientStartup.AssistedExitMilliseconds&&f.Clears==1&&f.Prompts==0&&f.Activations==0,"exactly one bounded exit request, no manual prompt");
        Check(f.Logged("assisted-exit outcome=exited")&&f.Logged("decision=needs-exit reason=host-unavailable"),"assisted exit is recorded beside the route");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.AssistedBehavior=n=>true;f.RunningBehavior=n=>n<3;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cold&&f.RunningChecks==3&&f.ExitRequests==1,"a client that needs a moment to leave is awaited, not asked twice");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.AssistedBehavior=n=>true;long before=0;f.ExitBehavior=budget=>before=f.Now;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cancelled&&f.ExitRequests==1&&f.Clears==0,"a client that stays is never forced and never becomes cold");
        Check(f.Prompts==1&&f.PromptStillRunning[0]&&f.Logged("assisted-exit outcome=still-running")&&f.Logged("reason=manual-retry-running"),"a remaining client falls back to the explanatory manual prompt");
        Check(f.Now-before<=ExistingClientStartup.AssistedSettleMilliseconds+12000+ExistingClientStartup.AutomaticTimeoutMilliseconds,"the wait for absence is bounded");
        bool gone=false;
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.AssistedBehavior=n=>true;f.ExitBehavior=budget=>{throw new TimeoutException();};f.RetryBehavior=n=>{gone=true;return true;};f.RunningBehavior=n=>!gone;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cold&&r.Reason=="manual-retry-cold"&&f.ExitRequests==1&&f.Prompts==1&&f.PromptStillRunning[0],"a failed exit request leaves the manual retry available");
        Check(f.Logged("assisted-exit outcome=failed"),"failed request is recorded");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.AssistedBehavior=n=>true;f.ExitBehavior=budget=>{throw new TimeoutException();};f.RunningBehavior=n=>false;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cold&&f.ExitRequests==1&&f.Prompts==0&&f.Logged("assisted-exit outcome=exited"),"a request that reports failure still counts once absence is verified");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.AssistedBehavior=n=>true;f.RunningBehavior=n=>{if(n<3)throw new InvalidOperationException();return false;};r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cold&&f.RunningChecks==3&&f.ExitRequests==1&&f.Prompts==0,"a client that is unverifiable while leaving is looked at again");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.AssistedBehavior=n=>true;f.RetryBehavior=n=>true;f.RunningBehavior=n=>{throw new InvalidOperationException();};r=f.Run();
        Check(r.Decision==WarmStartupDecision.Unavailable&&r.Reason=="identity-unavailable"&&f.Clears==0&&f.Logged("assisted-exit outcome=failed"),"unverifiable absence after the request never permits cold");
        f=new Fixture().Assisted();r=f.Run();
        Check(r.Decision==WarmStartupDecision.Replay&&f.AssistedPrompts==0&&f.ExitRequests==0,"a managed client is never offered an exit");
        f=new Fixture{Host=WarmHostState.Unavailable};f.Hooks.AskAssistedExit=()=>{f.AssistedPrompts++;return true;};r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cancelled&&f.AssistedPrompts==0&&f.Prompts==1,"an incomplete hook pair keeps the manual route");
    }
    // The entry a retired host starts after the client came back on its own.
    static void AfterRestartCases(){
        var f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();var r=f.RunAfterRestart(false);
        Check(r==null&&f.Finds==0&&f.RunningChecks==0&&f.AssistedPrompts==0&&f.Logged("after-restart outcome=wallpaper-off"),"wallpaper-off configuration is left alone");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.RunningBehavior=n=>false;r=f.RunAfterRestart();
        Check(r==null&&f.Logged("after-restart outcome=not-running"),"an absent client is never started by this entry");
        Check(f.Activations==0&&f.Clears==0&&f.AssistedPrompts==0&&f.Prompts==0&&!f.Logged("warm-start decision="),"absent client: no activation, prompt or route record");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.FindBehavior=n=>null;r=f.RunAfterRestart();
        Check(r==null&&f.Logged("after-restart outcome=no-window"),"a client that shows no window is left alone");
        Check(f.Activations==0&&f.AssistedPrompts==0&&f.Prompts==0&&f.Now<=ExistingClientStartup.RestartWindowMilliseconds+1000&&!f.Logged("warm-start decision="),"window wait is bounded and never activates");
        f=new Fixture().Assisted();r=f.RunAfterRestart();
        Check(r==null&&f.Logged("after-restart outcome=already-hosted")&&f.AssistedPrompts==0&&f.Activations==0,"a client that is already hosted is left alone");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.RunningBehavior=n=>{throw new InvalidOperationException();};r=f.RunAfterRestart();
        Check(r==null&&f.Logged("after-restart outcome=identity-unavailable")&&f.AssistedPrompts==0,"unverifiable state shows nothing");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();r=f.RunAfterRestart();
        Check(r!=null&&r.Decision==WarmStartupDecision.Cancelled&&r.Reason=="user-cancelled"&&f.AssistedPrompts==1&&f.ExitRequests==0,"declined offer keeps the restarted client");
        Check(f.Logged("after-restart outcome=offer")&&f.Activations==0,"offer is recorded and never activates");
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.FindBehavior=n=>n<3?null:f.Window;f.AssistedBehavior=n=>true;f.RunningBehavior=n=>n<=3;r=f.RunAfterRestart();
        Check(r!=null&&r.Decision==WarmStartupDecision.Cold&&r.Reason=="manual-retry-cold","accepted offer after the window appears permits cold");
        Check(f.Finds==3&&f.Activations==0&&f.ExitRequests==1&&f.Clears==1&&f.Prompts==0,"late window is awaited passively, then one exit request");
        var first=new Target();var second=new Target();
        f=new Fixture{Host=WarmHostState.Unavailable}.Assisted();f.FindBehavior=n=>n==1?first:second;f.InspectionBehavior=()=>{if(f.Inspections==1)first.Current=false;};r=f.RunAfterRestart();
        Check(r!=null&&r.Decision==WarmStartupDecision.Cancelled&&f.Inspections==2&&f.AssistedPrompts==1,"a replaced bootstrap window is looked up again before the offer");
    }
    static void DecisionCases(){
        var f=new Fixture();f.FindBehavior=n=>null;f.RunningBehavior=n=>false;
        var r=f.Run();Check(r.Decision==WarmStartupDecision.Cold&&r.Reason=="no-running","fresh absence permits cold despite stale replay hint");
        Check(f.Activations==0&&f.Clears==1&&f.Prompts==0,"cold only clears uncommitted cache without app activation");
        f=new Fixture();r=f.Run();Check(r.Decision==WarmStartupDecision.Replay&&r.Reason=="existing-window","existing managed window replays");
        Check(f.Activations==0&&f.Inspections==1&&f.Prompts==0,"managed replay does not restart or prompt");
        foreach(var state in new[]{WarmHostState.Disabled,WarmHostState.Paused,WarmHostState.Faulted}){
            f=new Fixture{Host=state};r=f.Run();Check(r.Decision==WarmStartupDecision.Replay&&r.HostState==state,"authenticated managed state retained "+state);
            Check(f.Activations==0&&f.Prompts==0,"managed user intent never forces restart "+state);
        }
        f=new Fixture();f.FindBehavior=n=>n<4?null:f.Window;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Replay&&r.Reason=="window-recovered","background/orphan hint can recover a verified window");
        Check(f.Activations==1&&f.RunningChecks==1&&f.Finds==4,"recovery sends one activation and only observes thereafter");
        Check(f.ActivationBudgets[0]<=4000&&f.Now<=8000,"activation and observations fit original deadline");
        f=new Fixture();f.FindBehavior=n=>null;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Unavailable&&r.Reason=="window-timeout","persistent background cannot become cold fallback");
        Check(f.Activations==1&&f.Clears==0&&f.Prompts==0&&f.Now<=8000,"no-window deadline neither restarts nor prompts a hidden cover");
        f=new Fixture();f.FindBehavior=n=>null;f.ActivationBehavior=budget=>{throw new TimeoutException();};r=f.Run();
        Check(r.Reason=="activation-timeout"&&r.Decision==WarmStartupDecision.Unavailable,"activation uncertainty is terminal");
        Check(f.Activations==1&&f.Finds==1&&f.Clears==0&&f.Prompts==0,"timed-out activation gets no second request or cold fallback");
        f=new Fixture();f.FindBehavior=n=>null;f.ActivationBehavior=budget=>{throw new InvalidOperationException("private error must not log");};r=f.Run();
        Check(r.Reason=="activation-failed"&&f.Finds==1&&f.Prompts==0,"activation error remains terminal even if process may have opened");
        f=new Fixture();f.Hooks.Read=(read,budget)=>{throw new TimeoutException();};r=f.Run();
        Check(r.Reason=="observation-timeout"&&f.Activations==0&&f.Clears==0,"read timeout cannot authorize any activation");
        f=new Fixture();f.FindBehavior=n=>{f.Now=8000;return f.Window;};r=f.Run();
        Check(r.Reason=="observation-timeout"&&f.Inspections==0,"late returned candidate does not bypass original deadline");
        f=new Fixture();f.FindBehavior=n=>null;f.RunningBehavior=n=>{throw new InvalidOperationException();};r=f.Run();
        Check(r.Reason=="identity-unavailable"&&f.Activations==0,"unverifiable official state fails closed");
        f=new Fixture();f.Window.Current=false;r=f.Run();
        Check(r.Reason=="target-ended"&&f.Inspections==0&&f.Finds==1,"ended pin is not replaced before host observation");
        f=new Fixture();f.InspectionBehavior=()=>f.Window.Current=false;r=f.Run();
        Check(r.Reason=="target-ended"&&f.Finds==1&&f.Activations==0,"ended pin after host observation is not retargeted");
        f=new Fixture{Host=WarmHostState.Unavailable};r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cancelled&&r.Reason=="user-cancelled","unhosted ordinary client never silently succeeds");
        Check(f.Prompts==1&&f.Activations==0&&f.Clears==0,"cancel retains existing client without another launch");
        f=new Fixture{Host=WarmHostState.Unverified};f.RetryBehavior=n=>true;f.RunningBehavior=n=>false;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cold&&r.Reason=="manual-retry-cold","explicit retry with fresh verified absence permits cold");
        Check(f.Clears==1&&f.Activations==0&&f.Now>8000,"human prompt time is not an automatic loading timeout");
        f=new Fixture{Host=WarmHostState.Unavailable};f.RetryBehavior=n=>n<=2;f.RunningBehavior=n=>true;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cancelled&&f.Prompts==3&&f.RunningChecks==2,"still-running retries remain explanatory until cancel");
        Check(!f.PromptStillRunning[0]&&f.PromptStillRunning[1]&&f.PromptStillRunning[2],"retry explains background process remains");
        Check(f.Activations==0&&f.Finds==1&&f.Clears==0,"manual retry does not reactivate or reselect visible target");
        f=new Fixture{Host=WarmHostState.Unavailable};f.FindBehavior=n=>n==1?null:f.Window;f.RetryBehavior=n=>true;f.RunningBehavior=n=>n==1;r=f.Run();
        Check(r.Decision==WarmStartupDecision.Cold&&r.ActivationCount==1&&f.Activations==1,"completed wake then explicit full-exit retry may cold launch once");
        f=new Fixture{Host=WarmHostState.Unavailable};r=f.Run(false);
        Check(r.Decision==WarmStartupDecision.Replay&&r.Reason=="animation-only"&&r.HostState==WarmHostState.AnimationOnly,"explicit wallpaper-off configuration remains animation-only");
        Check(f.Inspections==0&&f.Prompts==0,"requested animation-only avoids host mutation or quit prompt");
        f=new Fixture{Host=WarmHostState.Unavailable};f.RetryBehavior=n=>true;f.RunningBehavior=n=>{throw new TimeoutException();};r=f.Run();
        Check(r.Decision==WarmStartupDecision.Unavailable&&r.Reason=="observation-timeout"&&f.Clears==0,"manual retry requires affirmative absence, not read failure");
        Check(ExistingClientStartup.ShouldCoordinate(new Settings{AppId=BridgeClientIdentity.OfficialAppId},false),"official entry reclassifies even when parent replay flag is false");
        Check(!ExistingClientStartup.ShouldCoordinate(new Settings{AppId=BridgeClientIdentity.OfficialAppId},true),"preview never coordinates real app");
        Check(!ExistingClientStartup.ShouldCoordinate(new Settings{AppId=BridgeClientIdentity.OfficialAppId,Exe="fixture.exe"},false),"custom executable keeps existing route");
        Check(!ExistingClientStartup.ShouldCoordinate(new Settings{AppId="Other.App!App"},false),"nonofficial app keeps existing route");
        // The coordinator deliberately does not start Host. Its cold result is
        // a route decision; existing Host performs both locked running checks.
        f=new Fixture();f.FindBehavior=n=>null;f.RunningBehavior=n=>false;r=f.Run();
        Check(r.Target==null&&f.Activations==0&&f.RunningChecks==1,"cold race remains delegated to existing locked host guard");
    }
    static void HostStatusCases(){
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=6,Disabled=true,DesiredMode="disabled"})==WarmHostState.Disabled,"actual processed user-disable code6 is disabled, not fault");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=166,Disabled=true,DesiredMode="enabled"})==WarmHostState.Faulted,"terminal host failure remains faulted");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=5,DesiredMode="user-paused"})==WarmHostState.Paused,"actual user pause remains paused");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=2,MemoryPressure=true,DesiredMode="enabled"})==WarmHostState.Managed,"resource suspension retains managed intent");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=4,Ready=true})==WarmHostState.Managed,"managed readiness does not claim playback progress");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=7,DesiredMode="enabled"})==WarmHostState.Unsupported,"an unsupported layout is not a fault that a restart clears");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=7,Disabled=true,DesiredMode="disabled"})==WarmHostState.Disabled,"a disable still outranks the layout code");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=6,DesiredMode="enabled"})==WarmHostState.Faulted,"a wallpaper released by the page stays a fault");
        Check(ExistingClientStartup.ClassifyManagedHost(new BridgeStatus{MediaCode=8,DesiredMode="enabled"})==WarmHostState.Faulted,"an abnormal wallpaper state stays a fault");
    }
    // A client whose own host has retired the wallpaper for this run is offered
    // one ordinary exit instead of a replay. A paused wallpaper, an unsupported
    // layout and a declined offer change nothing.
    static void RetiredHostCases(){
        foreach(var state in new[]{WarmHostState.Disabled,WarmHostState.Faulted}){
            string name=state==WarmHostState.Disabled?"disabled":"faulted";
            var f=new Fixture{Host=state}.Retired();var r=f.Run();
            Check(r.Decision==WarmStartupDecision.Cancelled&&r.Reason=="user-cancelled"&&r.HostState==state,"declined retired offer keeps the client "+name);
            Check(f.RetiredPrompts==1&&f.AssistedPrompts==0&&f.ExitRequests==0&&f.Prompts==0&&f.Activations==0&&f.Clears==0,"declined retired offer asks once and requests nothing "+name);
            Check(f.Logged("decision=needs-exit reason=host-retired")&&f.Logged("hostState="+name)&&!f.Logged("reason=host-unavailable"),"retired route is recorded with its own reason "+name);
            f=new Fixture{Host=state}.Retired();f.RetiredBehavior=n=>true;f.RunningBehavior=n=>false;r=f.Run();
            Check(r.Decision==WarmStartupDecision.Cold&&r.Reason=="manual-retry-cold"&&f.ExitRequests==1&&f.Clears==1,"accepted retired offer with verified absence permits cold "+name);
            Check(f.RetiredPrompts==1&&f.AssistedPrompts==0&&f.Prompts==0&&f.Activations==0&&f.Logged("assisted-exit outcome=exited"),"accepted retired offer sends one exit request "+name);
            f=new Fixture{Host=state}.Retired();f.RetiredBehavior=n=>true;r=f.Run();
            Check(r.Decision==WarmStartupDecision.Cancelled&&f.ExitRequests==1&&f.Prompts==1&&f.PromptStillRunning[0]&&f.Clears==0,"a client that stays after a retired offer reaches the manual prompt "+name);
        }
        foreach(var state in new[]{WarmHostState.Managed,WarmHostState.Paused,WarmHostState.Unsupported}){
            var f=new Fixture{Host=state}.Retired();var r=f.Run();
            Check(r.Decision==WarmStartupDecision.Replay&&r.HostState==state&&f.RetiredPrompts==0&&f.AssistedPrompts==0&&f.ExitRequests==0,"no exit is offered for "+state);
        }
        var g=new Fixture{Host=WarmHostState.Unsupported};var s=g.Run();
        Check(s.Decision==WarmStartupDecision.Replay&&g.Logged("hostState=unsupported"),"unsupported layout is recorded by name");
        // The offer needs the exit request too; without it the old replay stays.
        g=new Fixture{Host=WarmHostState.Disabled};g.Hooks.AskRetiredExit=()=>{g.RetiredPrompts++;return true;};s=g.Run();
        Check(s.Decision==WarmStartupDecision.Replay&&g.RetiredPrompts==0,"retired offer needs both hooks");
        // Wallpaper switched off in the configuration never inspects the host.
        g=new Fixture{Host=WarmHostState.Disabled}.Retired();s=g.Run(false);
        Check(s.Decision==WarmStartupDecision.Replay&&s.Reason=="animation-only"&&g.RetiredPrompts==0&&g.Inspections==0,"configured wallpaper-off stays animation-only");
        // The uninvited after-restart entry leaves a hosted client alone.
        g=new Fixture{Host=WarmHostState.Disabled}.Retired();s=g.RunAfterRestart();
        Check(s==null&&g.RetiredPrompts==0&&g.AssistedPrompts==0&&g.Logged("after-restart outcome=already-hosted"),"after-restart entry never offers an exit to a retired host");
        // A client without this package's host keeps its own offer and reason.
        g=new Fixture{Host=WarmHostState.Unavailable}.Retired();s=g.Run();
        Check(s.Decision==WarmStartupDecision.Cancelled&&g.AssistedPrompts==1&&g.RetiredPrompts==0&&g.Logged("reason=host-unavailable"),"unhosted client keeps its own offer");
    }
    // A verified client window minimized under the movie keeps a prepared
    // wallpaper. Every other combination stays on the existing failure route.
    static void MinimizedTargetCases(){
        Func<BridgeStatus> prepared=()=>new BridgeStatus{ProtocolVersion=2,Disposition=2,Ready=true,MediaCode=3,DesiredMode="enabled"};
        Check(MinimizedTargetPolicy.KeepWallpaper(true,0,true,prepared()),"minimized client with prepared media keeps the wallpaper");
        var state=prepared();state.MediaCode=4;
        Check(MinimizedTargetPolicy.KeepWallpaper(true,0,true,state),"recoverable media code still counts as prepared");
        Check(!MinimizedTargetPolicy.KeepWallpaper(false,0,true,prepared()),"a window that is not minimized stays a failure");
        Check(!MinimizedTargetPolicy.KeepWallpaper(true,1,true,prepared()),"an already sent reveal is not repeated");
        Check(!MinimizedTargetPolicy.KeepWallpaper(true,-1,true,prepared()),"a wallpaper already given up is not revived");
        Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,false,prepared()),"an exited host keeps nothing");
        Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,true,null),"no status keeps nothing");
        state=prepared();state.Ready=false;Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,true,state),"unprepared media keeps nothing");
        state=prepared();state.Disabled=true;Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,true,state),"a disabled host keeps nothing");
        state=prepared();state.MediaCode=6;Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,true,state),"a released wallpaper keeps nothing");
        state=prepared();state.MediaCode=172;Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,true,state),"a faulted host keeps nothing");
        state=prepared();state.Disposition=3;Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,true,state),"a client this host did not start keeps nothing");
        state=prepared();state.ProtocolVersion=1;Check(!MinimizedTargetPolicy.KeepWallpaper(true,0,true,state),"an unknown protocol keeps nothing");
    }
    static void LateObservationCase(){
        using(var release=new ManualResetEvent(false))using(var finished=new ManualResetEvent(false)){
            var f=new Fixture();f.Hooks.Find=scope=>{try{release.WaitOne(2000);return f.Window;}finally{finished.Set();}};
            f.Hooks.Read=(read,budget)=>ExistingClientStartup.BoundedRead(read,Math.Min(40,budget));
            var clock=Stopwatch.StartNew();var result=f.Run();
            Check(result.Reason=="observation-timeout"&&clock.ElapsedMilliseconds<1000,"blocked read has a real caller bound");
            int logCount=f.Logs.Count;release.Set();Check(finished.WaitOne(1000),"late synthetic read released cooperatively");
            Check(f.Activations==0&&f.Clears==0&&f.Prompts==0&&f.Logs.Count==logCount,"late result never changes terminal decision or activates app");
        }
    }
    static void LateActivationCases(){
        foreach(bool fault in new[]{false,true}){
            using(var release=new ManualResetEvent(false))using(var finished=new ManualResetEvent(false)){
                var f=new Fixture();f.FindBehavior=n=>null;
                f.ActivationBehavior=budget=>AppActivation.OpenBoundedCore(()=>{
                    try{release.WaitOne(2000);if(fault)throw new InvalidOperationException("owned late activation fixture fault");return 123u;}
                    finally{finished.Set();}
                },40);
                var clock=Stopwatch.StartNew();var result=f.Run();
                Check(result.Decision==WarmStartupDecision.Unavailable&&result.Reason=="activation-timeout"&&clock.ElapsedMilliseconds<1000,"real bounded activation times out before late "+(fault?"fault":"success"));
                int logCount=f.Logs.Count;release.Set();Check(finished.WaitOne(1000),"owned late activation delegate finishes cooperatively");
                Check(f.Activations==1&&f.Finds==1&&f.Prompts==0&&f.Clears==0&&f.Logs.Count==logCount,"late activation outcome never authorizes another request or cold branch");
            }
        }
    }

    // Native checks run only on a newly created NON-INPUT desktop and use this
    // test executable as their app. No SwitchDesktop or official app launch.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct StartInfo{public int Size;public string Reserved,Desktop,Title;public uint X,Y,XSize,YSize,XCount,YCount,Fill,Flags;public short Show,ReservedSize;public IntPtr ReservedBytes,Input,Output,Error;}
    [StructLayout(LayoutKind.Sequential)] struct ProcessInfo{public IntPtr Process,Thread;public uint Pid,Tid;}
    [StructLayout(LayoutKind.Sequential)] struct Message{public IntPtr Hwnd;public uint Code;public IntPtr WParam,LParam;public uint Time;public int X,Y;public uint Private;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateProcess(string application,StringBuilder command,IntPtr processAttributes,IntPtr threadAttributes,bool inherit,uint flags,IntPtr environment,string directory,ref StartInfo startup,out ProcessInfo result);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr attrs);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool PeekMessage(out Message message,IntPtr window,uint first,uint last,uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref Message message);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref Message message);
    static Process StartPrivate(string desktop,string args){
        string executable=Assembly.GetExecutingAssembly().Location;var startup=new StartInfo{Size=Marshal.SizeOf(typeof(StartInfo)),Desktop=desktop,Flags=1,Show=0};ProcessInfo info;
        if(!CreateProcess(executable,new StringBuilder("\""+executable+"\" "+args),IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,AppDomain.CurrentDomain.BaseDirectory,ref startup,out info))throw new Exception("private fixture creation failed");
        try{var process=Process.GetProcessById((int)info.Pid);if(process.Handle==IntPtr.Zero){process.Dispose();throw new Exception("owned fixture handle missing");}return process;}
        finally{CloseHandle(info.Thread);CloseHandle(info.Process);}
    }
    static int NativeTarget(string readyName,string stopName){
        IntPtr window=CreateWindowEx(0x08000000,"STATIC","Owned startup decision fixture",0x00cf0000,100,100,800,600,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(window==IntPtr.Zero)return 3;
        try{using(var ready=EventWaitHandle.OpenExisting(readyName))using(var stop=EventWaitHandle.OpenExisting(stopName)){
            ShowWindow(window,4);ready.Set();var clock=Stopwatch.StartNew();
            while(!stop.WaitOne(10)&&clock.ElapsedMilliseconds<20000){Message message;while(PeekMessage(out message,IntPtr.Zero,0,0,1)){TranslateMessage(ref message);DispatchMessage(ref message);}}
            return 0;
        }}finally{DestroyWindow(window);}
    }
    static object NativeField(string name){return typeof(NativeHandoff).GetField(name,BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);}
    static void NativeSuite(string desktop){
        string suffix=Guid.NewGuid().ToString("N"),readyName="Local\\WarmReady"+suffix,stopName="Local\\WarmStop"+suffix;
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,readyName))using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,stopName))
        using(var child=StartPrivate(desktop,"--native-target "+readyName+" "+stopName)){
            try{
                Check(ready.WaitOne(3000),"owned target ready on private desktop");
                NativeHandoff.ClearUncommittedBridgeTarget();
                var settings=new Settings{Exe=Assembly.GetExecutingAssembly().Location,AppId="",WallpaperEnabled=false};
                var target=ExistingReplayTarget.FindUncommitted(settings,AppDomain.CurrentDomain.BaseDirectory);
                Check(target!=null&&BridgeActivation.WindowProcessId(target.Window)==(uint)child.Id,"uncommitted lookup selects owned fixture generation");
                Check(((IDictionary)NativeField("VerifiedTargets")).Count==0&&((IDictionary)NativeField("ProcessCache")).Count==0&&NativeField("bridgeTarget")==null,"uncommitted observation publishes no native or bridge cache");
                Check(target.IsCurrent,"uncommitted target validates without global cache");
                Check(((IDictionary)NativeField("VerifiedTargets")).Count==0&&((IDictionary)NativeField("ProcessCache")).Count==0,"uncommitted current check remains pure");
                Check(target.CommitSelection()&&NativeHandoff.FindCurrentStillValid(target.Window),"accepted caller commits exact owned target");
                Check(((IDictionary)NativeField("VerifiedTargets")).Count==1,"only accepted target becomes native capability");
                stop.Set();Check(child.WaitForExit(2500),"owned target exits cooperatively");
                Check(!target.IsCurrent&&!target.CommitSelection(),"ended pinned generation cannot recommit or retarget");
                NativeHandoff.ClearUncommittedBridgeTarget();
                Check(((IDictionary)NativeField("VerifiedTargets")).Count==0&&((IDictionary)NativeField("ProcessCache")).Count==0&&NativeField("bridgeTarget")==null,"cold transition clears prior authorization");
            }finally{stop.Set();if(!child.HasExited)Check(child.WaitForExit(2500),"owned target cleanup completes");}
        }
    }
    // The exit request itself is exercised against this test executable only:
    // a child with one top-level window that is created but never shown, on the
    // current desktop. Nothing appears, focus does not change, and the official
    // app is never touched.
    sealed class ExitWindow : System.Windows.Forms.Form {
        internal bool Refuse,Queried,Ended;
        protected override void WndProc(ref System.Windows.Forms.Message m){
            if(m.Msg==0x0011){Queried=true;m.Result=Refuse?IntPtr.Zero:(IntPtr)1;return;} // WM_QUERYENDSESSION
            if(m.Msg==0x0016){if(m.WParam!=IntPtr.Zero){Ended=true;System.Windows.Forms.Application.ExitThread();}m.Result=IntPtr.Zero;return;} // WM_ENDSESSION
            base.WndProc(ref m);
        }
    }
    static int ExitTarget(string readyName,bool refuse){
        using(var window=new ExitWindow{Refuse=refuse})using(var ready=EventWaitHandle.OpenExisting(readyName))using(var limit=new System.Windows.Forms.Timer{Interval=25000}){
            if(window.Handle==IntPtr.Zero)return 6;
            limit.Tick+=(sender,e)=>System.Windows.Forms.Application.ExitThread();limit.Start();
            ready.Set();System.Windows.Forms.Application.Run();
            return window.Queried&&window.Ended?0:(window.Queried?7:5);
        }
    }
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process,out long created,out long exited,out long kernel,out long user);
    static void AssistedExitNative(){
        foreach(bool refuse in new[]{false,true}){
            string readyName="Local\\ExitReady"+Guid.NewGuid().ToString("N");
            var start=new ProcessStartInfo{FileName=Assembly.GetExecutingAssembly().Location,Arguments="--exit-target "+readyName+(refuse?" refuse":" accept"),UseShellExecute=false,CreateNoWindow=true};
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,readyName))using(var child=Process.Start(start)){
                try{
                    Check(ready.WaitOne(5000),"owned exit fixture ready");
                    long created,exited,kernel,user;Check(GetProcessTimes(child.Handle,out created,out exited,out kernel,out user),"owned exit fixture generation read");
                    var clock=Stopwatch.StartNew();
                    int code=AssistedExit.Shutdown(new[]{AssistedExit.Identify(child.Id,created)});
                    if(!refuse){
                        Check(code==0,"ordinary exit request accepted, code "+code);
                        Check(child.WaitForExit(5000)&&child.ExitCode==0,"owned fixture left through query-end-session and end-session");
                    }else{
                        Check(code!=0,"a refused exit request is reported");
                        Check(!child.WaitForExit(300),"a refusing process is never forced to exit");
                    }
                    Check(clock.ElapsedMilliseconds<40000,"exit request is bounded, ms "+clock.ElapsedMilliseconds);
                }finally{try{if(!child.HasExited){child.Kill();child.WaitForExit(2000);}}catch{}}
            }
        }
    }
    static void NativeParent(string output){
        string name="CodexWarmTest"+Guid.NewGuid().ToString("N");IntPtr desktop=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0x1ff,IntPtr.Zero);
        Check(desktop!=IntPtr.Zero,"non-input fixture desktop created");
        try{using(var child=StartPrivate(name,"--native-suite "+name+" \""+output+"\"")){
            Check(child.WaitForExit(15000),"native private suite has bounded lifetime");
            Check(child.ExitCode==0,"native private suite passes: "+(File.Exists(output)?File.ReadAllText(output):"no receipt"));
        }}finally{CloseDesktop(desktop);}
    }
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length==3&&args[0]=="--native-target")return NativeTarget(args[1],args[2]);
            if(args.Length==3&&args[0]=="--native-suite"){
                try{NativeSuite(args[1]);File.WriteAllText(args[2],"{\"passed\":true,\"checks\":"+checks+",\"privateNonInputDesktop\":true}");return 0;}
                catch(Exception error){File.WriteAllText(args[2],error.Message);return 1;}
            }
            if(args.Length==3&&args[0]=="--exit-target")return ExitTarget(args[1],args[2]=="refuse");
            DecisionCases();AssistedExitCases();AfterRestartCases();HostStatusCases();RetiredHostCases();MinimizedTargetCases();LateObservationCase();LateActivationCases();AssistedExitNative();NativeParent(Path.Combine(args[0],"native-results.json"));
            Console.WriteLine("{\"passed\":true,\"checks\":"+checks+",\"actualCodexStarted\":false,\"syntheticDecisionsAndPrivateDesktop\":true}");return 0;
        }catch(Exception error){Console.WriteLine("FAIL: "+error);return 1;}
    }
}
}
