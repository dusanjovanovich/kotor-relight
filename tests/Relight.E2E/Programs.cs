using System.Reflection;

namespace Relight.E2E;

/// <summary>The programs these tests run, at the paths MSBuild built them to (see Relight.E2E.csproj).</summary>
internal static class Programs
{
    /// <summary>The built dll of a program by its assembly name ("relight", "relight-e2e-host").</summary>
    public static string PathOf(string name)
    {
        var path = typeof(Programs).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "program:" + name).Value!;
        Assert.True(File.Exists(path), $"{name} is not built: {path}");
        return path;
    }
}
