using Clipton.WinUI;

namespace Clipton.WinUI.Tests;

public sealed class ReleaseDisplayVersionTests
{
    [Theory]
    [InlineData("27.102.1.0", "27.102.1")]
    [InlineData("27.1231.65535.0", "27.1231.65535")]
    [InlineData("28.229.1.0", "28.229.1")]
    [InlineData("1.0.2.0", "1.0.2.0")]
    [InlineData("27.102.1.3", "27.102.1.3")]
    [InlineData("27.102.1", "27.102.1")]
    [InlineData("27.0102.1.0", "27.0102.1.0")]
    [InlineData("27.229.1.0", "27.229.1.0")]
    [InlineData("27.1301.1.0", "27.1301.1.0")]
    [InlineData("27.102.65536.0", "27.102.65536.0")]
    [InlineData("27.102.0.0", "27.102.0.0")]
    [InlineData("27.102.1-beta.1", "27.102.1-beta.1")]
    [InlineData("0.0.0", "0.0.0")]
    public void OnlyCanonicalStableCalVerHidesZeroRevision(string value, string expected)
        => Assert.Equal(expected, CliptonRuntime.FormatAppDisplayVersion(value));

    [Fact]
    public void UnpackagedRuntimeShowsThreeComponentsButAssemblyRemainsFour()
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-release-version-tests", Guid.NewGuid().ToString("N"));
        using var runtime = new CliptonRuntime(directory, isSafeMode: true);
        var numeric = typeof(CliptonRuntime).Assembly.GetName().Version!;
        Assert.Equal(0, numeric.Revision);
        Assert.Equal(numeric.ToString(3), runtime.AppVersion);
    }
}
