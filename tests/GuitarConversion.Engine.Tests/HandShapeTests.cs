using GuitarConversion.Engine.Guitar;

namespace GuitarConversion.Engine.Tests;

public class HandShapeTests
{
    /// <summary>Frets from the low E string up; 'x' for a string that is not played.</summary>
    private static List<FretPosition> Shape(string frets) =>
        frets.Select((c, i) => (c, i)).Where(t => t.c != 'x').Select(t => new FretPosition(t.i, t.c - '0')).ToList();

    [Theory]
    [InlineData("x32010")] // open C
    [InlineData("320003")] // open G
    [InlineData("000000")] // all open strings
    [InlineData("x02220")] // open A: three fingers
    public void Common_open_chords_are_playable(string frets)
    {
        Assert.True(HandShape.Assess(Shape(frets), maxSpan: 3).Playable);
    }

    [Fact]
    public void Full_f_barre_chord_uses_a_barre_and_four_fingers()
    {
        var result = HandShape.Assess(Shape("133211"), maxSpan: 3);

        Assert.True(result.Playable);
        Assert.True(result.UsesBarre);
        Assert.Equal(4, result.FingersNeeded);
    }

    [Fact]
    public void Five_fretted_notes_without_a_shared_fret_are_impossible()
    {
        Assert.False(HandShape.Assess(Shape("x12345"), maxSpan: 5).Playable);
    }

    [Fact]
    public void A_barre_cannot_have_an_open_string_underneath_it()
    {
        // The barre on fret 2 would cover the open D string.
        Assert.False(HandShape.Assess(Shape("223042"), maxSpan: 3).Playable);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void Stretches_are_limited_by_the_allowed_span(int maxSpan, bool expected)
    {
        Assert.Equal(expected, HandShape.Assess(Shape("1xxxx5"), maxSpan).Playable);
    }
}
