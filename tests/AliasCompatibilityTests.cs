using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using CodexDragon.Official;
namespace CodexDragonWallpaper {
public static class AliasCompatibilityTests {
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr handle,uint code);
 public static int Main(string[] args){OwnedClient child=null;try{
  string root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);
  using(var official=OfficialIdentityResolver.ResolveCurrent())using(var alias=OfficialExecutionAlias.Open(official)){
   child=OwnedClient.Start(official.Executable,HostEnvironment.Build(root),Path.Combine(root,"electron-profile"),null,()=>0,null,alias.Path,Configuration.NeedsInitialHide(official.PackageFullName));
   if(child.PackageFullName!=official.PackageFullName)throw new Exception("package identity mismatch");
   using(var verified=OfficialIdentityResolver.VerifyProcess(child.Pid,child.Created)){
    var cdp=new CdpTransport(child,true);
    var reply=cdp.Send("Target.getTargets",Json.Obj(),null,10000);
    Thread.Sleep(8000);
    Console.WriteLine(Json.Serializer().Serialize(Json.Obj("packageIdentityPreserved",true,"pid",child.Pid,"cdpConnected",reply.ContainsKey("targetInfos"),"isolatedProfile",true)));
    cdp.Send("Browser.close",Json.Obj(),null,3000);
    for(int i=0;i<100&&!child.HasExited;i++)Thread.Sleep(100);
    bool forced=!child.HasExited;
    if(forced&&!TerminateProcess(child.ProcessHandle,0))throw new Exception("isolated cleanup failed");
    Console.WriteLine(Json.Serializer().Serialize(Json.Obj("testProcessClosed",true,"boundedCleanupUsed",forced)));
   }
  }return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 finally{if(child!=null){if(!child.HasExited)TerminateProcess(child.ProcessHandle,1);child.Dispose();}}
 }
}
}
