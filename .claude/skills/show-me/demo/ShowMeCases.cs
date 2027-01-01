#if UNITY_EDITOR
using System.Collections;
using Ami.BroAudio;

/// <summary>The part to write for each demo: its sounds and its cases. ShowMe.cs has the helpers and the meaning of each field.</summary>
public partial class ShowMe
{
    private const string DemoTitle = "TODO: what this demo shows";

    /// <summary>Each sound should make its fault easy to hear: a sharp attack for a lost start, a steady tone for a wrong level.</summary>
    public static SoundSpec[] DefineSounds() => new[]
    {
        new SoundSpec { Name = "Tone", Seconds = 3f, Wave = OrganWave },
        new SoundSpec { Name = "Hit", Seconds = 0.25f, Wave = time => HitWave(1000f, time) },
    };

    // The sample shows the format. Replace it.
    private Case[] DefineCases() => new[]
    {
        new Case
        {
            Title = "TODO: the symptom, in the words of someone who hears it",
            When = "TODO: what the game does to get it.",
            Listen = "TODO: what is right in the reference and wrong in the issue run.",
            Why = "TODO: the cause, in one or two sentences.",
            Status = "TODO: new or older, on which versions, and any workaround.",
            Takes = 3,
            Measure = samples =>
            {
                float peak = Peak(samples, 0.1f);
                return new Measurement($"{Percent(peak)} in the first 0.1 s", peak);
            },
            Runs = new[]
            {
                new Run { Name = "With a fade-in", Code = "BroAudio.Play(tone, 1f);", Play = () => PlayTone(1f) },
                new Run { Name = "Without one", IsIssue = true, Code = "BroAudio.Play(tone, 0f);", Play = () => PlayTone(0f) },
            },
        },
    };

    private IEnumerator PlayTone(float fadeIn)
    {
        yield return Wait(0.3f);
        MeasureFromHere();
        MarkFault("Start", 0.1f);
        BroAudio.Play(Sound("Tone"), fadeIn);
        yield return Wait(1.5f);
    }
}
#endif
