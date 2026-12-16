namespace Relight.Core.Tests;

/// <summary>The rule of <see cref="NativeBuild.Require(string, string)"/>: skipped where the native build may be missing, a failure where it must not be.</summary>
public class NativeBuildTests
{
    private const string Nowhere = "/no/such/folder/binkw32.dll";

    [Fact]
    public void A_missing_native_build_fails_the_test_when_the_run_requires_it()
    {
        var failed = Assert.Throws<Xunit.Sdk.FailException>(() => NativeBuild.Require(Nowhere, "The loader is not built.", "1"));

        Assert.Equal("The loader is not built. RELIGHT_REQUIRE_NATIVE=1 says this run must have it: a failure, not a skip.", failed.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("true")]
    public void A_missing_native_build_only_skips_the_test_otherwise(string? required)
    {
        var skipped = Assert.ThrowsAny<Exception>(() => NativeBuild.Require(Nowhere, "The loader is not built.", required));

        Assert.IsNotType<Xunit.Sdk.FailException>(skipped);
        Assert.Contains("The loader is not built.", skipped.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_that_is_there_is_given_back()
    {
        var path = typeof(NativeBuildTests).Assembly.Location;

        Assert.Equal(path, NativeBuild.Require(path, "unused", "1"));
    }
}
