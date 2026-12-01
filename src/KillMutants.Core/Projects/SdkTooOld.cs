namespace KillMutants.Projects;

/// <summary>
/// What to say when the .NET SDK refuses a framework it does not know, beyond MSBuild's own words.
/// </summary>
/// <remarks>
/// MSBuild's <c>NETSDK1045</c> names the SDK and suggests downloading a newer one, which is right
/// and not enough: the SDK that ran is the one KillMutants found, not necessarily the one the
/// developer has on the <c>PATH</c>. A process resolves a bare <c>dotnet</c> from its own directory
/// before the <c>PATH</c>, so <c>dotnet killmutants.dll</c> builds with the installation it was
/// started from - an SDK 11 first on the <c>PATH</c> changed nothing for a run started from an
/// installation holding SDK 10 alone, measured on 2026-12-01 (#135). Installed as a tool, the
/// command is not beside a <c>dotnet</c>, and the <c>PATH</c> decides. Saying which is what turns the
/// refusal into something to do.
/// </remarks>
internal static class SdkTooOld
{
    private const string Code = "NETSDK1045";

    /// <summary>
    /// A line to add after MSBuild's output when it holds <c>NETSDK1045</c>; empty otherwise.
    /// </summary>
    public static string Hint(string output) =>
        output.Contains(Code, StringComparison.Ordinal)
            ? Environment.NewLine +
              $"The .NET SDK that ran this build cannot target the project's framework ({Code}). " +
              "KillMutants builds with the first 'dotnet' it finds: the installation it was started " +
              "from when run as 'dotnet killmutants.dll', the PATH when run as an installed tool. " +
              "Run it with a .NET SDK that supports the framework."
            : string.Empty;
}
