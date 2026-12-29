using System;
using Adamantium.EffectsCompiler;

namespace Adamantium.Graphics.Core;

/// <summary>The shaders of an effect pass a device made for the pass's data and Y'CbCr conversions, shared by the cache.</summary>
public interface IEffectPassShaders : IDisposable
{
    EffectData.Pass Pass { get; }

    YCbCrConversion[] Conversions { get; }

    string UnsupportedReason { get; }

    /// <summary>Makes the shaders once, unless the device cannot run the pass; after a failure the next call tries again.</summary>
    void Create();
}
