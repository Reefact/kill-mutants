using KillMutants.Reporting;

namespace KillMutants.EndToEnd.Tests;

/// <summary>
/// A project on a framework the SDK does not know is set aside with MSBuild's <c>NETSDK1045</c>,
/// and with the line that says which SDK KillMutants built with and how it found it (#135).
/// </summary>
/// <remarks>
/// <c>net99.0</c> stands for the case that motivated it, a <c>net11.0</c> project run from an
/// installation holding SDK 10 alone: the same refusal, with no second SDK to install.
/// </remarks>
[Collection(nameof(SerialEndToEnd))]
public class SdkTooOldTests
{
    [Smoke]
    [Fact]
    public async Task A_framework_the_SDK_does_not_know_is_set_aside_with_what_to_do_about_it()
    {
        using var fixture = FixtureCopy.Create();
        fixture.TargetAFrameworkNoSdkKnows();

        MutationTestReport report = await MutationTesting.RunAsync(
            fixture.Root, cancellationToken: TestContext.Current.CancellationToken);

        SetAside failure = Assert.Single(report.SetAside);
        Assert.Contains("NETSDK1045", failure.Reason, StringComparison.Ordinal);
        Assert.Contains("KillMutants builds with the first 'dotnet' it finds", failure.Reason, StringComparison.Ordinal);
    }
}
