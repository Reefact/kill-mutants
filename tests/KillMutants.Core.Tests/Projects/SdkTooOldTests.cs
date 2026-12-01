using KillMutants.Projects;

namespace KillMutants.Core.Tests.Projects;

/// <summary>
/// <c>NETSDK1045</c> gains the line that says which SDK KillMutants built with and how it found it;
/// any other failure is left as MSBuild wrote it (#135).
/// </summary>
public class SdkTooOldTests
{
    [Fact]
    public void A_refused_framework_is_explained()
    {
        const string output =
            "error NETSDK1045: The current .NET SDK does not support targeting .NET 11.0.  Either target " +
            ".NET 10.0 or lower, or use a version of the .NET SDK that supports .NET 11.0.";

        string hint = SdkTooOld.Hint(output);

        Assert.StartsWith(Environment.NewLine, hint, StringComparison.Ordinal);
        Assert.Contains("'dotnet killmutants.dll'", hint, StringComparison.Ordinal);
        Assert.Contains("the PATH when run as an installed tool", hint, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("error CS1002: ; expected")]
    [InlineData("error NETSDK1005: Assets file doesn't have a target for 'net10.0'.")]
    public void Any_other_failure_is_left_as_it_is(string output)
    {
        Assert.Equal(string.Empty, SdkTooOld.Hint(output));
    }
}
