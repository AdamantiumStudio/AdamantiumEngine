namespace Adamantium.Pulsar;

/// <summary>A bus's loudest sample of each channel lately, 1 at full scale (<see cref="AudioEngine.LevelOf"/>).</summary>
public readonly record struct BusLevel(float Left, float Right)
{
    public double LeftDecibels => Decibels(Left);

    public double RightDecibels => Decibels(Right);

    private static double Decibels(float level) => level <= 1e-6f ? -120 : 20 * Math.Log10(level);
}
