using Relight.TestKit;

namespace Relight.Core.Tests;

/// <summary>
/// Files the native build makes (eng/native.ps1). A test that needs one is skipped where they were not built (a
/// machine without LLVM), and fails where the run must have built them: RELIGHT_REQUIRE_NATIVE=1, as CI sets it on
/// Windows. There a skip would let a run pass that never looked at the real loader.
/// </summary>
internal static class NativeBuild
{
    /// <summary>The variable that makes a missing native build a failure, as in eng/native.ps1 and eng/loader-run.ps1.</summary>
    public const string RequireVariable = "RELIGHT_REQUIRE_NATIVE";

    /// <summary>The loader, where eng/native.ps1 leaves it for the .NET build to embed.</summary>
    public static string Loader => Path.Combine(RepoPaths.Root, "artifacts", "payload", "binkw32.dll");

    /// <summary>The stand-in for the game's video library, built beside the loader.</summary>
    public static string StandInVideoLibrary => Path.Combine(RepoPaths.Root, "native", "build", "x86-clang", "relight_bink.dll");

    /// <summary>The path when the file is there. Otherwise the test is skipped, or fails when this run must have the native build.</summary>
    public static string Require(string path, string missing) => Require(path, missing, Environment.GetEnvironmentVariable(RequireVariable));

    /// <summary><see cref="Require(string, string)"/> with the variable's value given (its own tests).</summary>
    internal static string Require(string path, string missing, string? required)
    {
        if (!File.Exists(path))
        {
            if (required == "1")
            {
                Assert.Fail($"{missing} {RequireVariable}=1 says this run must have it: a failure, not a skip.");
            }

            Assert.Skip(missing);
        }

        return path;
    }
}
