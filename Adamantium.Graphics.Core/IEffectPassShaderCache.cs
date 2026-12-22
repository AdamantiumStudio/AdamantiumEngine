using System;
using Adamantium.EffectsCompiler;

namespace Adamantium.Graphics.Core;

/// <summary>The shaders of effect passes: one per logical device, owned by <see cref="IMainGraphicsDevice"/>. A pass's
/// shaders are made once for its data and shared by every effect of that data on any of the render devices.</summary>
public interface IEffectPassShaderCache : IDisposable
{
    int Count { get; }

    /// <summary>The shaders of a pass for these Y'CbCr conversions (none, where not given), made the first time; each call is answered by one <see cref="Release"/>.</summary>
    IEffectPassShaders Acquire(EffectData data, EffectData.Pass pass, string effectName, string techniqueName,
        string passName, YCbCrConversion[] conversions = null);

    /// <summary>Lets go of shaders <see cref="Acquire"/> gave; the last release retires them.</summary>
    void Release(IEffectPassShaders shaders);
}
