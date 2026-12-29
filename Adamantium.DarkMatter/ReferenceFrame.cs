namespace Adamantium.DarkMatter;

/// <summary>A frame of reference of a <see cref="PhysicsSimulation"/>: a space that goes and turns in the world, its
/// bodies with it, as a ship's deck does. Its bodies are simulated as if it stood still, pulled by its own gravity, and
/// meet only each other.</summary>
public readonly record struct ReferenceFrame
{
    internal ReferenceFrame(int index) => Index = index;

    /// <summary>The world itself, which bodies are in unless told.</summary>
    public static ReferenceFrame World => default;

    internal int Index { get; }

    public override string ToString() => Index == 0 ? "ReferenceFrame World" : $"ReferenceFrame {Index}";
}
