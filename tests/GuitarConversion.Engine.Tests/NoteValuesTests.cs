using GuitarConversion.Engine.Output;

namespace GuitarConversion.Engine.Tests;

public class NoteValuesTests
{
    [Theory]
    [InlineData(4, 4, "quarter", 0)]
    [InlineData(6, 4, "quarter", 1)]
    [InlineData(16, 4, "whole", 0)]
    [InlineData(1, 4, "16th", 0)]
    [InlineData(24, 4, "whole", 1)]
    public void Single_values_and_dotted_values(long ticks, int tpq, string type, int dots)
    {
        var value = Assert.Single(NoteValues.Decompose(ticks, tpq));

        Assert.Equal((type, dots, false), (value.Type, value.Dots, value.IsTuplet));
    }

    [Fact]
    public void Triplet_eighths_are_written_as_tuplets()
    {
        // Three triplet eighths fill one beat; with 6 ticks per quarter each is 2 ticks.
        var value = Assert.Single(NoteValues.Decompose(2, 6));

        Assert.Equal(("eighth", 3, 2), (value.Type, value.ActualNotes, value.NormalNotes));
    }

    [Fact]
    public void Awkward_durations_are_split_into_tied_values()
    {
        var values = NoteValues.Decompose(5, 4); // a quarter tied to a sixteenth

        Assert.Equal(["quarter", "16th"], values.Select(v => v.Type));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(10)]
    [InlineData(480)]
    public void Decomposition_always_sums_to_the_input(int tpq)
    {
        for (var ticks = 1; ticks <= tpq * 8; ticks++)
        {
            Assert.Equal(ticks, NoteValues.Decompose(ticks, tpq).Sum(v => v.Ticks));
        }
    }
}
