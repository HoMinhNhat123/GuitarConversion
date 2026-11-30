using GuitarConversion.Engine.Music;

namespace GuitarConversion.Engine.Tests;

public class PitchSpellerTests
{
    [Theory]
    [InlineData(60, 0, 'C', 0, 4)]
    [InlineData(70, -1, 'B', -1, 4)]   // Bb in F major
    [InlineData(66, 1, 'F', 1, 4)]     // F# in G major
    [InlineData(65, 7, 'E', 1, 4)]     // E# in C# major
    [InlineData(59, -7, 'C', -1, 4)]   // Cb in Cb major
    [InlineData(61, 0, 'C', 1, 4)]     // chromatic note in C uses a sharp
    [InlineData(61, -2, 'D', -1, 4)]   // ... but a flat in a flat key
    [InlineData(40, 0, 'E', 0, 2)]     // low E string
    public void Spells_pitches_to_suit_the_key(int midi, int fifths, char step, int alter, int octave)
    {
        Assert.Equal(new SpelledPitch(step, alter, octave), PitchSpeller.Spell(midi, fifths));
    }

    [Theory]
    [InlineData(0, 2, 2)]    // C -> D major
    [InlineData(0, 7, 1)]    // C -> G major
    [InlineData(0, 1, -5)]   // C -> Db, not C#
    [InlineData(-1, -2, -3)] // F -> Eb major
    [InlineData(2, -12, 2)]  // octave shifts keep the key
    public void Transposes_key_signatures(int fifths, int semitones, int expected)
    {
        Assert.Equal(expected, PitchSpeller.TransposeFifths(fifths, semitones));
    }

    [Fact]
    public void Every_pitch_round_trips_in_every_key()
    {
        for (var fifths = -7; fifths <= 7; fifths++)
        {
            for (var midi = 28; midi <= 100; midi++)
            {
                var spelled = PitchSpeller.Spell(midi, fifths);
                var back = ((spelled.Octave + 1) * 12) + PitchSpeller.StepToSemitone(spelled.Step) + spelled.Alter;
                Assert.Equal(midi, back);
                Assert.InRange(spelled.Alter, -1, 1);
            }
        }
    }
}
