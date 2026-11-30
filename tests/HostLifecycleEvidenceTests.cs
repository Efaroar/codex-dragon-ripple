using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;

namespace CodexDragonWallpaper {
public static class HostLifecycleEvidenceTests {
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static int checks;
    static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
    static void Set(object target,string name,object value){target.GetType().GetField(name,Hidden).SetValue(target,value);}
    static object Get(object target,string name){return target.GetType().GetField(name,Hidden).GetValue(target);}
    static CdpTransport Transport(){var cdp=(CdpTransport)FormatterServices.GetUninitializedObject(typeof(CdpTransport));Set(cdp,"gate",new object());var f=typeof(CdpTransport).GetField("pending",Hidden);f.SetValue(cdp,Activator.CreateInstance(f.FieldType));return cdp;}
    static void Frame(CdpTransport cdp,object packet){var bytes=Encoding.UTF8.GetBytes(Json.Serializer().Serialize(packet));typeof(CdpTransport).GetMethod("Frame",Hidden).Invoke(cdp,new object[]{bytes,bytes.Length});}
    static void Reject(Action action){bool failed=false;try{action();}catch(ArgumentOutOfRangeException){failed=true;}Check(failed,"invalid diagnostic value was accepted");}
    public static int Main(string[] args){try{
        Check(Configuration.NeedsInitialHide("OpenAI.Codex_26.1111.9664.0_x64__2p2nqsd0c76g0"),"bootstrap-window client retains initial hide");
        Check(!Configuration.NeedsInitialHide("OpenAI.Codex_26.1117.3838.0_x64__2p2nqsd0c76g0"),"single-window client owns its first show");
        Check(!Configuration.NeedsInitialHide("OpenAI.Codex_26.1120.1.0_x64__2p2nqsd0c76g0"),"later client uses ordinary initial visibility");
        // Every fixture is in-process. No real app, native window, profile or
        // process is launched, inspected or altered.
        Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"output"));
        foreach(string kind in new[]{"transport-fault","target-detached","target-crashed","inspector-detached","unknown"})foreach(int exited in new[]{-1,0,1}){
            string line=PreparationDiagnostics.FormatLoss(12,20000,kind,35,exited);
            Check(line.Contains("phase=46")&&line.Contains("sourcePhase=12")&&line.Contains("lossKind="+kind)&&line.Contains("processExited="+exited),"missing loss classification");
            Check(line.Length<1024&&!line.Contains("app://")&&!line.Contains("sessionId")&&!line.Contains("targetId"),"unexpected diagnostic payload");
        }
        Reject(()=>PreparationDiagnostics.FormatLoss(64,0,"unknown",0,0));
        Reject(()=>PreparationDiagnostics.FormatLoss(0,0,"secret-payload",0,0));
        Reject(()=>PreparationDiagnostics.FormatLoss(0,0,"unknown",100,0));
        Reject(()=>PreparationDiagnostics.FormatLoss(0,0,"unknown",0,2));
        string unknown=PreparationDiagnostics.FormatProcessExit(50,false,uint.MaxValue);
        Check(unknown.Contains("exitCodeKnown=0 processExitCode=0"),"unknown exit exported stale code");
        Check(PreparationDiagnostics.FormatProcessExit(50,true,uint.MaxValue).Contains("processExitCode=4294967295"),"native unsigned code truncated");
        for(int outcome=1;outcome<=8;outcome++){
            string line=PreparationDiagnostics.FormatInitialVisibility(outcome,10,2,129,0,true);
            Check(line.Contains("phase=49")&&line.Contains("eligibleHidden=129 visible=0 markerOwned=1")&&line.Length<1024,"visibility evidence incorrect");
        }
        Reject(()=>PreparationDiagnostics.FormatInitialVisibility(9,0,0,0,0,false));
        Reject(()=>PreparationDiagnostics.FormatInitialVisibility(1,0,7,0,0,false));
        Reject(()=>PreparationDiagnostics.FormatInitialVisibility(1,0,0,130,0,false));
        {
            var cdp=Transport();var state=new HostState();var session=new WallpaperSession(cdp,state,null,true);Set(session,"session","trusted_session");
            var handler=(Action<string,string>)Delegate.CreateDelegate(typeof(Action<string,string>),session,typeof(WallpaperSession).GetMethod("OnSignal",Hidden));cdp.Signal+=handler;
            foreach(string method in new[]{"Target.detachedFromTarget","Inspector.targetCrashed","Inspector.detached"}){
            bool previous=(bool)Get(session,"targetLost");
            object foreign=method=="Target.detachedFromTarget"?Json.Obj("method",method,"params",Json.Obj("sessionId","foreign_session")):Json.Obj("method",method,"sessionId","foreign_session");
            Frame(cdp,foreign);Check((bool)Get(session,"targetLost")==previous,"foreign session marked own target lost");
            object own=method=="Target.detachedFromTarget"?Json.Obj("method",method,"params",Json.Obj("sessionId","trusted_session")):Json.Obj("method",method,"sessionId","trusted_session");
            Frame(cdp,own);Check((bool)Get(session,"targetLost"),"own target loss ignored");
            Check(cdp.TargetLossKind==(method=="Target.detachedFromTarget"?1:method=="Inspector.targetCrashed"?2:3),"loss reason collapsed");
            Frame(cdp,own);
            }
            cdp.Signal-=handler;state.Work.Dispose();state.TerminalRead.Dispose();
        }
        {
            var cdp=Transport();var state=new HostState();var session=new WallpaperSession(cdp,state,null,true);
            var handler=(Action<string,string>)Delegate.CreateDelegate(typeof(Action<string,string>),session,typeof(WallpaperSession).GetMethod("OnSignal",Hidden));cdp.Signal+=handler;
            typeof(CdpTransport).GetMethod("Fail",Hidden).Invoke(cdp,new object[]{35});
            Check((bool)Get(session,"transportLost")&&cdp.FaultCode==35&&cdp.ProcessExitState==-1,"unknown process exit misreported");
            typeof(CdpTransport).GetMethod("Fail",Hidden).Invoke(cdp,new object[]{33});Check(cdp.FaultCode==35,"terminal first cause overwritten");
            cdp.Signal-=handler;state.Work.Dispose();state.TerminalRead.Dispose();
        }
        {
            // Retired-host follow-up after the client returns on its own. Pure
            // decision fixtures: a fake clock, no process and no package entry.
            Check(RestartFollowUp.Eligible(false,true,true,true,"enabled"),"revealed wallpaper whose client exited is followed up");
            Check(!RestartFollowUp.Eligible(true,true,true,true,"enabled")&&!RestartFollowUp.Eligible(false,false,true,true,"enabled")&&!RestartFollowUp.Eligible(false,true,false,true,"enabled"),"isolated, still-running or wallpaper-off hosts never follow up");
            Check(!RestartFollowUp.Eligible(false,true,true,false,"enabled")&&!RestartFollowUp.Eligible(false,true,true,true,"disabled")&&!RestartFollowUp.Eligible(false,true,true,true,"user-paused"),"never-revealed or user-disabled wallpaper never follows up");
            long now=0;int looks=0,starts=0,hostChecks=0;Func<long> time=()=>now;Action<int> wait=ms=>now+=ms;
            Func<bool> started=()=>{starts++;return true;};Func<bool> noHost=()=>{hostChecks++;return false;};
            Check(RestartFollowUp.Run(()=>{looks++;return false;},noHost,started,time,wait)==0&&starts==0&&hostChecks==0,"a client that stays away starts nothing");
            Check(now>=RestartFollowUp.ReturnWindowMilliseconds&&now<=RestartFollowUp.ReturnWindowMilliseconds+RestartFollowUp.PollMilliseconds&&looks>10,"the wait for a return is bounded");
            now=0;looks=0;
            Check(RestartFollowUp.Run(()=>++looks>=3,noHost,started,time,wait)==1&&starts==1&&hostChecks==1,"a returned client starts the ask-only entry exactly once");
            Check(now>=RestartFollowUp.SettleMilliseconds&&looks==4,"the returned client is given time to settle and is looked at again");
            now=0;looks=0;starts=0;
            Check(RestartFollowUp.Run(()=>++looks==1,noHost,started,time,wait)==0&&starts==0,"leftover children of the exited client are not mistaken for a return");
            now=0;looks=0;
            Check(RestartFollowUp.Run(()=>{if(++looks<3)throw new InvalidOperationException();return true;},noHost,started,time,wait)==1&&starts==1,"an unverifiable servicing window is waited out");
            now=0;starts=0;
            Check(RestartFollowUp.Run(()=>true,()=>true,started,time,wait)==3&&starts==0,"a client another host already owns is left alone");
            Check(RestartFollowUp.Run(()=>true,noHost,()=>false,time,wait)==2&&RestartFollowUp.Run(()=>true,noHost,()=>{throw new IOException();},time,wait)==2,"an entry that cannot start is reported, not retried");
            for(int outcome=0;outcome<=3;outcome++){string line=PreparationDiagnostics.FormatFollowUp(40,outcome);Check(line.Contains("phase=48 ")&&line.Contains(" code=0 ")&&line.TrimEnd().EndsWith("followUp="+outcome)&&line.Length<512,"follow-up evidence incorrect");}
            Reject(()=>PreparationDiagnostics.FormatFollowUp(0,4));Reject(()=>PreparationDiagnostics.FormatFollowUp(0,-1));
        }
        {
            // A Store update shuts the client down by force. The pipe breaks
            // first and the session retires the wallpaper with its own
            // Command("disable") a moment before the exit is seen. Only a
            // command from the control pipe counts as the user's decision.
            var updated=new HostState();updated.UserCommand("reveal");
            updated.Stale("transport-fault");updated.Command("disable");updated.MediaError(172);
            Check(updated.DesiredMode=="disabled"&&updated.Disabled&&updated.IntendedMode=="enabled"&&updated.RevealEverRequested,"a lost connection changed what the user asked for");
            bool shown;string wanted;
            Check(RestartFollowUp.Decide(updated,false,true,true,out shown,out wanted)&&shown&&wanted=="enabled","a wallpaper retired by a lost connection is still followed up");
            Check(!RestartFollowUp.Decide(updated,true,true,true,out shown,out wanted)&&!RestartFollowUp.Decide(updated,false,false,true,out shown,out wanted)&&!RestartFollowUp.Decide(updated,false,true,false,out shown,out wanted),"isolated, still-running or wallpaper-off hosts never follow up");
            var committed=new HostState();lock(committed.Gate){committed.RevealEverRequested=true;}committed.Command("disable");committed.MediaError(172);
            Check(RestartFollowUp.Decide(committed,false,true,true,out shown,out wanted),"a wallpaper revealed by commit and then retired is still followed up");
            var never=new HostState();never.Command("disable");never.MediaError(172);
            Check(!RestartFollowUp.Decide(never,false,true,true,out shown,out wanted)&&!shown&&wanted=="enabled","a wallpaper that was never shown was followed up");
            var off=new HostState();off.UserCommand("reveal");off.UserCommand("disable");
            Check(off.DesiredMode=="disabled"&&off.IntendedMode=="disabled"&&!RestartFollowUp.Decide(off,false,true,true,out shown,out wanted)&&wanted=="disabled","a wallpaper the user turned off was followed up");
            var paused=new HostState();paused.UserCommand("reveal");paused.UserCommand("pause");
            Check(paused.DesiredMode=="user-paused"&&paused.IntendedMode=="user-paused"&&!RestartFollowUp.Decide(paused,false,true,true,out shown,out wanted),"a wallpaper the user paused was followed up");
            paused.UserCommand("reveal");Check(paused.DesiredMode=="enabled"&&paused.IntendedMode=="enabled"&&RestartFollowUp.Decide(paused,false,true,true,out shown,out wanted),"a resumed wallpaper is followed up again");
            paused.UserCommand("pause");paused.Command("disable");paused.UserCommand("reveal");
            Check(paused.IntendedMode=="user-paused"&&paused.DesiredMode=="disabled","a reveal the retired host ignores must not change what the user asked for");
            paused.UserCommand("status");Check(paused.IntendedMode=="user-paused","status changed what the user asked for");
            bool refused=false;try{paused.UserCommand("unknown");}catch(HostFailure){refused=true;}
            Check(refused&&paused.IntendedMode=="user-paused","a rejected command changed what the user asked for");
            foreach(var item in new[]{updated,committed,never,off,paused}){item.Work.Dispose();item.TerminalRead.Dispose();}
            string yes=PreparationDiagnostics.FormatFollowUpDecision(40,true,true,true,"enabled"),no=PreparationDiagnostics.FormatFollowUpDecision(40,false,true,true,"disabled"),odd=PreparationDiagnostics.FormatFollowUpDecision(40,false,false,false,"secret text");
            Check(yes.Contains("phase=48 ")&&yes.TrimEnd().EndsWith("followUpEligible=1 wallpaperEnabled=1 revealEverRequested=1 intendedMode=enabled")&&yes.Length<512,"follow-up decision evidence incorrect");
            Check(no.TrimEnd().EndsWith("followUpEligible=0 wallpaperEnabled=1 revealEverRequested=1 intendedMode=disabled"),"declined follow-up decision evidence incorrect");
            Check(odd.TrimEnd().EndsWith("followUpEligible=0 wallpaperEnabled=0 revealEverRequested=0 intendedMode=unknown")&&!odd.Contains("secret"),"follow-up decision evidence is not a fixed vocabulary");
        }
        PreparationDiagnostics.RecordProcessExit(100,true,0);var clock=Stopwatch.StartNew();PreparationDiagnostics.FlushOnExit();Check(clock.ElapsedMilliseconds<1000,"termination flush unbounded");
        var log=File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"output","wallpaper-readiness.log"));
        foreach(string kind in new[]{"target-detached","target-crashed","inspector-detached","transport-fault"})Check(log.Split(new[]{"lossKind="+kind},StringSplitOptions.None).Length-1==1,"loss missing or duplicate "+kind);
        Check(log.Contains("phase=47")&&log.Contains("exitCodeKnown=1 processExitCode=0"),"final process evidence lost");
        Check(!log.Contains("trusted_session")&&!log.Contains("foreign_session")&&!log.Contains("secret-payload"),"private fixture values exported");
        // A stuck logging sink must not hold application exit. No IO thread is
        // scheduled: this exercises the production monotonic wait directly.
        var writer=typeof(PreparationDiagnostics).GetField("writerBusy",BindingFlags.Static|BindingFlags.NonPublic);writer.SetValue(null,1);clock.Restart();PreparationDiagnostics.FlushOnExit();writer.SetValue(null,0);
        Check(clock.ElapsedMilliseconds>=150&&clock.ElapsedMilliseconds<1000,"stuck sink did not obey 200ms cap");
        Console.WriteLine(Json.Serializer().Serialize(Json.Obj("passed",true,"checks",checks,"liveAppTouched",false,"lossAndExitSeparated",true)));return 0;
    }catch(Exception error){Console.Error.WriteLine(error);return 1;}}
}
}
