using System.Runtime.InteropServices;

namespace Adamantium.Graphics.VisualEffects;

/// <summary>A straight piece of a lightning channel, as the shader reads it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct LightningSegment(Vector4F From, Vector4F To, Vector4F Arrival)
{
    /// <summary>A piece <paramref name="thickness"/> meters thick, <paramref name="brightness"/> of the main channel's
    /// light, reached by the leader from <paramref name="reachedFrom"/> to <paramref name="reachedTo"/> of its way.</summary>
    public static LightningSegment Between(Vector3F from, Vector3F to, float thickness, float brightness,
        float reachedFrom, float reachedTo) =>
        new(new Vector4F(from, thickness), new Vector4F(to, brightness), new Vector4F(reachedFrom, reachedTo, 0, 0));
}
