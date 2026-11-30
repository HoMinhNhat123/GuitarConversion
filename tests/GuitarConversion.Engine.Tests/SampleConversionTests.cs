using GuitarConversion.Engine.Arrangement;
using GuitarConversion.Engine.Guitar;

namespace GuitarConversion.Engine.Tests;

/// <summary>End-to-end runs over the demo scores shipped in samples/.</summary>
public class SampleConversionTests
{
    [Theory]
    [InlineData("ode-to-joy-piano.musicxml", Difficulty.Beginner)]
    [InlineData("ode-to-joy-piano.musicxml", Difficulty.Intermediate)]
    [InlineData("ode-to-joy-piano.musicxml", Difficulty.Advanced)]
    [InlineData("minuet-in-g-piano.musicxml", Difficulty.Beginner)]
    [InlineData("minuet-in-g-piano.musicxml", Difficulty.Intermediate)]
    [InlineData("minuet-in-g-piano.musicxml", Difficulty.Advanced)]
    public void Demo_scores_convert_to_playable_tab_with_the_whole_melody(string sample, Difficulty difficulty)
    {
        var output = GuitarConverter.Convert(TestScores.Sample(sample), new ArrangementOptions { Difficulty = difficulty });

        Assert.Empty(output.Report.PlayabilityIssues);
        Assert.Equal(100, output.Report.Stats.MelodyRetainedPercent);
        Assert.Equal(8, output.Report.Measures);
        Assert.Contains("<technical>", output.MusicXml, StringComparison.Ordinal);
    }

    [Fact]
    public void Ode_to_joy_melody_sits_in_open_position_for_beginners()
    {
        var output = GuitarConverter.Convert(TestScores.Sample("ode-to-joy-piano.musicxml"), new ArrangementOptions { Difficulty = Difficulty.Beginner });

        var melody = output.Arrangement.Notes.Where(n => n.Role == NoteRole.Melody).ToList();
        Assert.Equal(30, melody.Count);
        Assert.All(melody, n => Assert.InRange(n.Fret, 0, 4));
    }
}
