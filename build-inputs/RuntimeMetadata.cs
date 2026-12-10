using System.Runtime.Versioning;
using System.Reflection;
[assembly:TargetFramework(".NETFramework,Version=v4.8",FrameworkDisplayName=".NET Framework 4.8")]
[assembly:AssemblyVersion(RippleRelease.Number)]
[assembly:AssemblyFileVersion(RippleRelease.Number)]
[assembly:AssemblyInformationalVersion(RippleRelease.Number + "-shell-1204")]

internal static class RippleRelease {
    internal const string Number = "34.16.0.11";
}
