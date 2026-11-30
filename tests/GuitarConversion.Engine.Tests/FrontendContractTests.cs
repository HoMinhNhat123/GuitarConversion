using GuitarConversion.Engine.Guitar;

namespace GuitarConversion.Engine.Tests;

/// <summary>
/// The frontend's alphaTab contract test reads a MusicXML file produced by this engine.
/// This test keeps that fixture identical to what the engine writes today, so a change to the
/// output format cannot slip past the renderer unnoticed. Regenerate with UPDATE_GOLDEN=1.
/// </summary>
public class FrontendContractTests
{
    private const string FixturePath = "frontend/src/test/fixtures/ode-to-joy.guitar.musicxml";

    [Fact]
    public void Frontend_fixture_matches_current_engine_output()
    {
        var output = GuitarConverter.Convert(TestScores.Sample("ode-to-joy-piano.musicxml"), new ArrangementOptions { Difficulty = Difficulty.Intermediate });
        var path = Path.Combine(RepositoryRoot(), FixturePath);

        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, output.MusicXml);
        }

        Assert.True(File.Exists(path), $"Missing {FixturePath}; run the tests once with UPDATE_GOLDEN=1.");
        Assert.True(
            File.ReadAllText(path).ReplaceLineEndings() == output.MusicXml.ReplaceLineEndings(),
            $"{FixturePath} is out of date with the MusicXML writer. Run the engine tests with UPDATE_GOLDEN=1 and re-run the frontend tests.");
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MyApp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Could not find the repository root.");
    }
}
