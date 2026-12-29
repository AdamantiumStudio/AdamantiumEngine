namespace Adamantium.Graphics.Particles;

/// <summary>What a particle looks like within its quad.</summary>
public enum ParticleLook
{
    /// <summary>A round spot, its rim faded by the softness.</summary>
    Disc,

    /// <summary>A tongue of flame pointing the way it moves, its edges flickering with noise along its life.</summary>
    Flame,

    /// <summary>A scrap of paper, as confetti is: its width shrinking and growing as it turns over while it falls.</summary>
    Paper,

    /// <summary>A thin streak drawn out the way it moves, brightest at its head, as a hot spark or a drop is.</summary>
    Streak
}
