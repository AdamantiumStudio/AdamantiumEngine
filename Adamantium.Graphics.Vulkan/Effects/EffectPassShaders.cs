using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan.Effects;

/// <summary>
/// The shaders of a pass on a logical device and what they are bound with: made once for the pass's data, shared by every
/// effect of that data on any render device, and fixed once made. How the resources reach the shaders - the descriptor
/// heap or descriptor sets - is up to the implementation the device chose.
/// </summary>
internal abstract class EffectPassShaders : IEffectPassShaders
{
    private protected const ulong LayoutSeed = 0xCBF29CE484222325UL;

    private protected readonly VulkanGraphicsDevice graphicsDevice;
    private protected readonly EffectData effectData;
    private protected readonly string passName;
    private protected readonly ShaderStageFlagBits[] stages;
    private protected readonly ShaderEXT[] shaders;
    private readonly string cacheName;
    private readonly object creating = new();
    // The Vulkan conversions of the samplers of the textures with samplers, made as the shaders are; null for one of no
    // conversion.
    private readonly SamplerYcbcrConversion[] madeConversions;
    private bool isCreated;

    private protected EffectPassShaders(VulkanGraphicsDevice device, EffectData data, EffectData.Pass pass, string effectName,
        string techniqueName, string passName, YCbCrConversion[] conversions)
    {
        graphicsDevice = device;
        effectData = data;
        Pass = pass;
        Conversions = conversions;
        madeConversions = new SamplerYcbcrConversion[conversions.Length];
        this.passName = $"{effectName}.{passName}";
        cacheName = $"{effectName}.{techniqueName}.{passName}";
        foreach (var conversion in conversions)
        {
            cacheName += conversion == null ? ".Linear" : $".{conversion.Format.Value}.{conversion.Matrix}.{conversion.Range}";
        }

        stages = new ShaderStageFlagBits[pass.Stages.Count];
        shaders = new ShaderEXT[pass.Stages.Count];
        UnsupportedReason = FindUnsupportedReason();
    }

    /// <summary>The data the shaders are made of.</summary>
    public EffectData.Pass Pass { get; }

    /// <summary>The conversions the samplers of the pass's textures with samplers turn Y'CbCr to RGB by, in the order of
    /// the pass's resources; null for one that samples linearly, clamped at the edges. Each set of them is shaders of its
    /// own: the samplers are fixed in them.</summary>
    public YCbCrConversion[] Conversions { get; }

    /// <summary>Why the device cannot run the pass; null when it can.</summary>
    public string UnsupportedReason { get; }

    /// <summary>The stages a draw with the pass binds, in pipeline order: the pass's own, then those it binds empty.
    /// </summary>
    public ShaderStageFlagBits[] BindStages { get; private set; } = [];

    /// <summary>The shaders of <see cref="BindStages"/>; null for an empty one.</summary>
    public ShaderEXT[] BindShaders { get; private set; } = [];

    /// <summary>How many control points the hull shader reads a patch of; 0 for a pass that does not tessellate.</summary>
    public uint InputPatchSize { get; private set; }

    public bool Draws { get; private set; }

    /// <summary>Makes the shaders, once, unless the device cannot run the pass; those made are destroyed when one fails,
    /// and the next call tries again. Callers of other passes do not wait for it.</summary>
    /// <exception cref="NotSupportedException">The pass's resources do not fit the descriptor model or the device's
    /// limits.</exception>
    public void Create()
    {
        lock (creating)
        {
            if (isCreated)
            {
                return;
            }

            if (UnsupportedReason == null)
            {
                MakeShaders();
            }

            isCreated = true;
        }
    }

    /// <summary>Destroys the shaders, then what they were bound with; the cache retires them once no submitted work can
    /// still use them.</summary>
    public void Dispose()
    {
        for (var i = 0; i < shaders.Length; i++)
        {
            if (shaders[i] != null)
            {
                graphicsDevice.DestroyShader(shaders[i]);
                shaders[i] = null;
            }
        }

        DisposeBindings();
        for (var i = 0; i < madeConversions.Length; i++)
        {
            if (madeConversions[i] != null)
            {
                graphicsDevice.LogicalDevice.DestroySamplerYcbcrConversion(madeConversions[i]);
                madeConversions[i] = null;
            }
        }
    }

    /// <summary>Destroys what the shaders were bound with - layouts, the samplers fixed in them -, after the shaders and
    /// before the conversions of those samplers.</summary>
    private protected virtual void DisposeBindings()
    {
    }

    private protected abstract void CreateShaders();

    /// <summary>The sampler the <paramref name="index"/>th texture with a sampler is read with: of a conversion, one turning
    /// it to RGB, its conversion made now; else a linear one clamped at the edges.</summary>
    private protected SamplerCreateInfo SamplerInfoOf(int index)
    {
        var conversion = Conversions[index];
        if (conversion == null)
        {
            return SamplerStates.LinearClampToEdge.Description.ToSamplerCreateInfo();
        }

        madeConversions[index] ??= VulkanTextureImplementation.CreateConversion(graphicsDevice, conversion);
        return VulkanTextureImplementation.YCbCrSamplerInfoOf(graphicsDevice, conversion, madeConversions[index]);
    }

    /// <summary>Where <paramref name="resource"/>, a texture with a sampler, is in <see cref="Conversions"/>.</summary>
    private protected int TextureWithSamplerIndexOf(EffectData.PassResource resource)
    {
        var index = 0;
        foreach (var other in Pass.Resources)
        {
            if (other == resource)
            {
                return index;
            }

            if (other.Type == EffectParameterType.TextureWithSampler)
            {
                index++;
            }
        }

        throw new ArgumentException($"{resource.Name} is not a resource of {passName}.", nameof(resource));
    }

    /// <summary>What a layout's key takes of a sampler's conversion: the same of equal ones, across runs.</summary>
    private protected static ulong KeyOf(YCbCrConversion conversion) => conversion == null
        ? 0
        : (1UL << 63) | ((ulong)(uint)conversion.Format.Value << 16) | ((ulong)conversion.Matrix << 8) | (ulong)conversion.Range;

    private protected ShaderCreateInfoEXT NewCreateInfo(int stage)
    {
        var link = Pass.Stages[stage];
        var shader = effectData.Shaders[link.Index];
        var hasTaskShader = Pass.Stages.Exists(other => other.Stage == EffectStage.Task);
        var flags = link.Stage == EffectStage.Mesh && !hasTaskShader ? ShaderCreateFlagBitsEXT.NoTaskShaderBitExt : 0;
        if (stages.Length > 1)
            flags |= ShaderCreateFlagBitsEXT.LinkStageBitExt;

        return new ShaderCreateInfoEXT
        {
            Flags = flags,
            Stage = stages[stage],
            NextStage = stage + 1 < stages.Length ? stages[stage + 1] : 0,
            CodeType = ShaderCodeTypeEXT.SpirvExt,
            CodeSize = (uint)shader.Bytecode.Length,
            PCode = shader.Bytecode,
            PName = shader.EntryPoint
        };
    }

    private protected void CreateShadersFrom(ShaderCreateInfoEXT[] createInfos, ulong[] layouts)
    {
        var names = new string[createInfos.Length];
        for (var i = 0; i < names.Length; i++)
        {
            names[i] = $"{cacheName}.{Pass.Stages[i].Stage}";
        }

        graphicsDevice.CreateShaders(createInfos, names, layouts).CopyTo(shaders, 0);
    }

    private protected static ulong Mix(ulong hash, ulong value)
    {
        var mixed = (hash ^ value) * 0x9E3779B97F4A7C15UL;
        return mixed ^ (mixed >> 31);
    }

    private void MakeShaders()
    {
        try
        {
            var present = (ShaderStageFlagBits)0;
            for (var i = 0; i < stages.Length; i++)
            {
                var link = Pass.Stages[i];
                stages[i] = EffectPass.GetShaderStage(link.Stage);
                present |= stages[i];
                if (link.Stage == EffectStage.Hull)
                {
                    InputPatchSize = effectData.Shaders[link.Index].InputPatchSize;
                }
            }

            CreateShaders();
            FillBindArrays(present);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void FillBindArrays(ShaderStageFlagBits present)
    {
        var empty = GetEmptyStages(present);
        var count = stages.Length + BitOperations.PopCount((uint)empty);
        var bindStages = new ShaderStageFlagBits[count];
        var bindShaders = new ShaderEXT[count];
        Array.Copy(stages, bindStages, stages.Length);
        Array.Copy(shaders, bindShaders, shaders.Length);

        var next = stages.Length;
        for (var bit = 1u; bit != 0 && next < count; bit <<= 1)
        {
            if (((uint)empty & bit) != 0)
            {
                bindStages[next++] = (ShaderStageFlagBits)bit;
            }
        }

        BindStages = bindStages;
        BindShaders = bindShaders;
        Draws = Array.IndexOf(bindStages, ShaderStageFlagBits.ComputeBit) < 0;
    }

    private ShaderStageFlagBits GetEmptyStages(ShaderStageFlagBits present)
    {
        if ((present & ShaderStageFlagBits.ComputeBit) != 0)
        {
            return 0;
        }

        var device = graphicsDevice.MainDevice;
        var empty = ShaderStageFlagBits.VertexBit | ShaderStageFlagBits.FragmentBit;
        if (device.IsTessellationEnabled)
        {
            empty |= ShaderStageFlagBits.TessellationControlBit | ShaderStageFlagBits.TessellationEvaluationBit;
        }

        if (device.IsMeshShaderEnabled)
        {
            empty |= ShaderStageFlagBits.MeshBitExt;
        }

        if (device.IsTaskShaderEnabled)
        {
            empty |= ShaderStageFlagBits.TaskBitExt;
        }

        return empty & ~present;
    }

    private string FindUnsupportedReason()
    {
        if (Pass.HitGroups.Count > 0)
        {
            return GetRayTracingReason();
        }

        foreach (var link in Pass.Stages)
        {
            var shader = effectData.Shaders[link.Index];
            if (shader.Bytecode == null)
            {
                return $"{passName} was compiled without SPIR-V: add Spirv to AdamantiumShaderTargets.";
            }

            var reason = FindMissingFeature(link.Stage) ?? FindMissingNumbers(shader) ?? FindUnboundResource(shader);
            if (reason != null)
            {
                return reason;
            }
        }

        return null;
    }

    private string FindMissingFeature(EffectStage stage)
    {
        var device = graphicsDevice.MainDevice;
        return stage switch
        {
            EffectStage.Hull or EffectStage.Domain when !device.IsTessellationEnabled =>
                GetMissingFeatureReason($"{stage} shaders", "the tessellationShader feature"),
            EffectStage.Mesh when !device.IsMeshShaderEnabled =>
                GetMissingFeatureReason("mesh shaders", "VK_EXT_mesh_shader and its meshShader feature"),
            EffectStage.Task when !device.IsTaskShaderEnabled =>
                GetMissingFeatureReason("task shaders", "VK_EXT_mesh_shader and its taskShader feature"),
            EffectStage.RayGeneration or EffectStage.Miss or EffectStage.Callable or EffectStage.ClosestHit
                or EffectStage.AnyHit or EffectStage.Intersection => GetRayTracingReason(),
            _ => null
        };
    }

    private string FindMissingNumbers(EffectData.Shader shader) =>
        !graphicsDevice.Adapter.Supports16BitNumbers && ComputesWith16Bits(shader.Bytecode)
            ? GetMissingFeatureReason("16-bit numbers", "the shaderFloat16 and shaderInt16 features")
            : null;

    // A SPIR-V module says what it needs right after its header of five words, an instruction for each capability.
    private static bool ComputesWith16Bits(byte[] bytecode)
    {
        const uint capabilityInstruction = 2u << 16 | 17;
        const uint float16 = 9;
        const uint int16 = 22;
        var words = MemoryMarshal.Cast<byte, uint>(bytecode);
        for (var index = 5; index + 1 < words.Length && words[index] == capabilityInstruction; index += 2)
        {
            if (words[index + 1] is float16 or int16)
            {
                return true;
            }
        }

        return false;
    }

    private string FindUnboundResource(EffectData.Shader shader)
    {
        foreach (var resource in shader.ResourceParameters)
        {
            if (!IsBoundByEffects(resource.Type))
            {
                return $"{passName}: '{resource.Name}' is a {resource.Type}; " +
                       "effects bind uniform and storage buffers, sampled images, samplers and textures with samplers.";
            }

            if (resource.Type == EffectParameterType.TextureWithSampler && resource.Count != 1)
            {
                return $"{passName}: '{resource.Name}' is an array of textures with samplers; effects bind them one by one.";
            }
        }

        return null;
    }

    private static bool IsBoundByEffects(EffectParameterType type) => type is EffectParameterType.UniformBuffer
        or EffectParameterType.StorageBuffer or EffectParameterType.Sampler or EffectParameterType.SampledImage1D
        or EffectParameterType.SampledImage2D or EffectParameterType.SampledImage3D or EffectParameterType.SampledImageCube
        or EffectParameterType.TextureWithSampler;

    private string GetMissingFeatureReason(string what, string feature) =>
        $"{passName}: {what} need {feature}, which {graphicsDevice.Adapter.Name} does not have.";

    private string GetRayTracingReason() =>
        $"{passName}: ray-tracing shaders run in a ray-tracing pipeline, which effects do not create yet.";
}
