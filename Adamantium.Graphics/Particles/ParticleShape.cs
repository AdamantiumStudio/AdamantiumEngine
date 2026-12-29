namespace Adamantium.Graphics.Particles;

/// <summary>Where on its emitter a particle starts.</summary>
public enum ParticleShape
{
    /// <summary>At the emitter's very place.</summary>
    Point,

    /// <summary>Anywhere within a disc of the shape size's X for its radius, in the emitter's XY plane.</summary>
    Circle,

    /// <summary>Anywhere along a line of the shape size's X for its length, along the emitter's X.</summary>
    Line,

    /// <summary>Anywhere within a rectangle of the shape size's X by Y, in the emitter's XY plane.</summary>
    Rectangle
}
