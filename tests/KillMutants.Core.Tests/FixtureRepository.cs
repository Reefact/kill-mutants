using System.Runtime.CompilerServices;

namespace KillMutants.Core.Tests;

/// <summary>Locates the real fixture projects the integration tests run against.</summary>
/// <remarks>
/// A copy of them, one per test process, never the fixtures in the repository. The suite runs once
/// per target framework (DEC0032), and the testing platform runs the two processes side by side:
/// both queried MSBuild on the same <c>tests/fixtures/single</c>, which rewrites its <c>obj</c> and
/// <c>bin</c>, and one of them read an empty compiler command line. <c>SerialFixtureAccess</c> keeps
/// the tests of one process from overlapping, and cannot reach the other process.
/// </remarks>
internal static class FixtureRepository
{
    private static readonly string Root = CopyOfTheFixtures();

    /// <summary>The directory holding <c>Sample.Library</c> and <c>Sample.Library.Tests</c>.</summary>
    public static string SampleDirectory { get; } = Path.Combine(Root, "single");

    public static string SampleLibraryProject { get; } =
        Path.Combine(SampleDirectory, "Sample.Library", "Sample.Library.csproj");

    /// <summary>The generator fixture's project, built before any test reads its output.</summary>
    public static string GeneratorProject { get; } = Path.Combine(
        Root, "generator", "Sample.Generator", "Sample.Generator.csproj");

    /// <summary>The generator fixture's own assembly, which declares a type marked [Generator].</summary>
    public static string GeneratorAssembly { get; } = Path.Combine(
        Root, "generator", "Sample.Generator", "bin", "Release", "netstandard2.0", "Sample.Generator.dll");

    /// <summary>Its dependency, which is an ordinary library and declares no such type.</summary>
    public static string GeneratorSupportAssembly { get; } = Path.Combine(
        Root, "generator", "Sample.Generator.Support", "bin", "Release", "netstandard2.0",
        "Sample.Generator.Support.dll");

    /// <summary>
    /// Copies the two fixtures this suite reads, without their build output, into a directory of
    /// this process's own, removed when the process exits.
    /// </summary>
    private static string CopyOfTheFixtures()
    {
        string source = Path.Combine(RepositoryRoot(), "tests", "fixtures");
        string root = Directory.CreateTempSubdirectory("killmutants-core-fixtures-").FullName;

        foreach (string fixture in new[] { "single", "generator" })
        {
            CopyDirectory(Path.Combine(source, fixture), Path.Combine(root, fixture));
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A file a build server still holds; the temporary directory is the system's to clear.
            }
            catch (UnauthorizedAccessException)
            {
                // Same.
            }
        };

        return root;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.GetDirectories(source))
        {
            string name = Path.GetFileName(directory);

            if (name is "bin" or "obj")
            {
                continue;
            }

            CopyDirectory(directory, Path.Combine(destination, name));
        }
    }

    /// <summary>
    /// Resolved from this source file's own path rather than from the test assembly's location, so
    /// the tests keep working regardless of configuration or output layout.
    /// </summary>
    private static string RepositoryRoot([CallerFilePath] string sourceFilePath = "")
    {
        // <root>/tests/KillMutants.Core.Tests/FixtureRepository.cs
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", ".."));
    }
}
