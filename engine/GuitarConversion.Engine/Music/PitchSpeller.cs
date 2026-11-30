namespace GuitarConversion.Engine.Music;

public readonly record struct SpelledPitch(char Step, int Alter, int Octave);

/// <summary>Chooses note names for MIDI pitches so that they read naturally in a given key.</summary>
public static class PitchSpeller
{
    private const string Steps = "CDEFGAB";
    private static readonly int[] NaturalPitchClass = [0, 2, 4, 5, 7, 9, 11];

    public static int StepToSemitone(char step)
    {
        var index = Steps.IndexOf(step);
        return index < 0 ? throw new ArgumentOutOfRangeException(nameof(step)) : NaturalPitchClass[index];
    }

    public static SpelledPitch Spell(int midi, int fifths)
    {
        var pitchClass = Mod(midi, 12);

        // Prefer the spelling implied by the key signature, which covers E# in F# major and Cb in Gb major.
        for (var i = 0; i < Steps.Length; i++)
        {
            var alter = KeySignatureAlter(Steps[i], fifths);
            if (Mod(NaturalPitchClass[i] + alter, 12) == pitchClass)
            {
                return Build(midi, Steps[i], alter);
            }
        }

        for (var i = 0; i < Steps.Length; i++)
        {
            if (NaturalPitchClass[i] == pitchClass)
            {
                return Build(midi, Steps[i], 0);
            }
        }

        var accidental = fifths >= 0 ? 1 : -1;
        for (var i = 0; i < Steps.Length; i++)
        {
            if (Mod(NaturalPitchClass[i] + accidental, 12) == pitchClass)
            {
                return Build(midi, Steps[i], accidental);
            }
        }

        throw new InvalidOperationException($"Unreachable: no spelling for MIDI {midi}.");
    }

    /// <summary>The key signature after transposing by a number of semitones, kept within six accidentals.</summary>
    public static int TransposeFifths(int fifths, int semitones)
    {
        var moved = Mod(fifths + (7 * semitones) + 6, 12) - 6;
        return moved;
    }

    private static int KeySignatureAlter(char step, int fifths)
    {
        const string sharpOrder = "FCGDAEB";
        const string flatOrder = "BEADGCF";
        if (fifths > 0 && sharpOrder.IndexOf(step) < fifths)
        {
            return 1;
        }

        if (fifths < 0 && flatOrder.IndexOf(step) < -fifths)
        {
            return -1;
        }

        return 0;
    }

    private static SpelledPitch Build(int midi, char step, int alter)
    {
        var natural = StepToSemitone(step) + alter;
        var octave = ((midi - natural) / 12) - 1;
        return new SpelledPitch(step, alter, octave);
    }

    private static int Mod(int value, int modulus) => ((value % modulus) + modulus) % modulus;
}
