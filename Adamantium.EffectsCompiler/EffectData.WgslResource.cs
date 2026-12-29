using MessagePack;

namespace Adamantium.EffectsCompiler;

public sealed partial class EffectData
{
    /// <summary>A resource a shader reads in WGSL: which of the effect's it is, where it is bound, what it is.</summary>
    [MessagePackObject]
    public sealed class WgslResource
    {
        /// <summary>The storage buffer every address is an offset in, which no effect declares itself.</summary>
        public const string DeviceMemory = "DeviceMemory";

        /// <summary>The effect's resource it holds; one with a sampler of its own is two in WGSL.</summary>
        [Key(0)]
        public string Name;

        /// <summary>What it is in WGSL: a uniform buffer, a sampled image, a sampler or a storage buffer.</summary>
        [Key(1)]
        public EffectParameterType Type;

        /// <summary>The bind group it is bound in.</summary>
        [Key(2)]
        public uint Group;

        /// <summary>Its binding in the group.</summary>
        [Key(3)]
        public uint Binding;

        /// <summary>What the shader does with a storage buffer.</summary>
        [Key(4)]
        public EffectResourceAccess Access;

        /// <summary>Of an image: what its texels are read as, <see cref="EffectParameterType.Float"/>,
        /// <see cref="EffectParameterType.Int"/> or <see cref="EffectParameterType.UInt"/>.</summary>
        [Key(5)]
        public EffectParameterType Texel;

        /// <summary>Of an image: whether it has layers.</summary>
        [Key(6)]
        public bool IsArrayed;

        /// <summary>Of an image: whether it has several samples a texel.</summary>
        [Key(7)]
        public bool IsMultisampled;

        /// <summary>Of an image: whether it is read as a depth.</summary>
        [Key(8)]
        public bool IsDepth;

        public override string ToString() => $"{Type} {Name}: group {Group}, binding {Binding}";
    }
}
