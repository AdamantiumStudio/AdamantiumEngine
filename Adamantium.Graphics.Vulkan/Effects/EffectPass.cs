using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Effects;
using Adamantium.Vulkan.Core;
using Serilog;

namespace Adamantium.Graphics.Vulkan.Effects;

/// <summary>
/// Contains rendering state for drawing with an effect; updates constant buffers and directly sets all needed resources
/// for each shader stage. The shaders are the pass data's <see cref="EffectPassShaders"/>, which every effect of that data
/// shares; how the resources reach them - the descriptor heap or descriptor sets - is up to the implementation the device
/// chose.
/// </summary>
internal abstract class EffectPass : DisposableObject, IEffectPass
{
    /// <summary>
    /// The parent effect of this pass.
    /// </summary>
    public readonly Effect Effect;

    internal EffectTechnique Technique;

    private protected readonly VulkanGraphicsDevice graphicsDevice;
    private protected EffectData.Pass pass;
    private protected EffectPassShaders shaders;
    private protected BoundPassResource[] resources = [];
    // The shaders taken from the cache: those of no conversion first, then those of each set of conversions the textures
    // with samplers were bound with; the ones held before a Reset until the new ones are taken.
    private List<EffectPassShaders> held = [];
    private List<EffectPassShaders> previousHeld = [];
    // The pass's textures with samplers, among its resources: what picks the shaders.
    private BoundPassResource[] texturesWithSamplers = [];
    private HashSet<EffectParameter> _reportedUnbound;

    private protected EffectPass(VulkanGraphicsDevice device, Logger logger, Effect effect, EffectTechnique technique,
        EffectData.Pass pass, string name)
        : base(name)
    {
        Technique = technique;
        this.pass = pass;
        Effect = effect;
        graphicsDevice = device;
    }

    /// <inheritdoc />
    public bool ResourcesBound { get; private set; } = true;

    private protected DynamicBufferPool CurrentBufferPool => graphicsDevice.CurrentBufferPool;

    /// <summary>Applies this pass: binds each stage's shader, uploads dirty constant buffers and binds its resources.
    /// </summary>
    /// <exception cref="NotSupportedException">The pass runs a stage the device has not enabled, or ray tracing.
    /// </exception>
    /// <exception cref="InvalidOperationException">The pass has no shaders: its effect could not be made.</exception>
    public void Apply()
    {
        if (shaders == null)
        {
            throw new InvalidOperationException($"{Effect.Name}.{Name} has no shaders: its effect could not be made.");
        }

        if (shaders.UnsupportedReason != null)
        {
            throw new NotSupportedException(shaders.UnsupportedReason);
        }

        Effect.CurrentTechnique = Technique;
        graphicsDevice.CurrentEffectPass = this;
        ResourcesBound = true;

        if (texturesWithSamplers.Length > 0)
        {
            ChooseShaders();
        }

        ApplyResources();
    }

    // The shaders whose fixed samplers are those of the conversions the textures with samplers are bound with - a
    // texture not bound, or gone, is read as the stand-in, of none.
    private void ChooseShaders()
    {
        var linker = (EffectResourceLinker)Effect.ResourceLinker;
        if (Matches(shaders, linker))
        {
            return;
        }

        foreach (var variant in held)
        {
            if (Matches(variant, linker))
            {
                shaders = variant;
                return;
            }
        }

        var conversions = new YCbCrConversion[texturesWithSamplers.Length];
        for (var i = 0; i < conversions.Length; i++)
        {
            conversions[i] = ConversionOf(texturesWithSamplers[i], linker);
        }

        shaders = AcquireShaders(conversions);
        held.Add(shaders);
        if (shaders.UnsupportedReason != null)
        {
            throw new NotSupportedException(shaders.UnsupportedReason);
        }
    }

    private bool Matches(EffectPassShaders variant, EffectResourceLinker linker)
    {
        for (var i = 0; i < texturesWithSamplers.Length; i++)
        {
            if (!Equals(variant.Conversions[i], ConversionOf(texturesWithSamplers[i], linker)))
            {
                return false;
            }
        }

        return true;
    }

    private static YCbCrConversion ConversionOf(BoundPassResource bound, EffectResourceLinker linker)
    {
        var images = linker.GetSampledImages(bound.Parameter.ParameterDescription);
        return images.Length > 0 && images[0]?.Resource is { IsRetired: false, IsDisposed: false } texture
            ? texture.YCbCrConversion
            : null;
    }

    /// <summary>Takes a recompiled declaration of this same pass. The shaders it has are held until it takes the new
    /// ones, so a version that cannot be made goes back to them as they are.</summary>
    public void Reset(EffectTechnique technique, EffectData.Pass pass, Logger logger)
    {
        if (shaders != null)
        {
            ReleasePrevious();
            previousHeld = held;
            held = [];
            shaders = null;
        }

        resources = [];
        texturesWithSamplers = [];
        Technique = technique;
        this.pass = pass;
    }

    /// <summary>
    /// Initializes this pass: the constant buffers and the parameters its stages declare - those of a pass the device
    /// cannot run too, though <see cref="Apply"/> then says why.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public void Initialize(Logger logger)
    {
        foreach (var link in pass.Stages)
        {
            var shader = Effect.Data.Shaders[link.Index];
            foreach (var buffer in shader.ConstantBuffers)
            {
                if (buffer.Size > 0)
                {
                    Effect.DeclareConstantBuffer(buffer, logger);
                }
            }

            foreach (var declared in shader.ResourceParameters)
            {
                if (declared.Type != EffectParameterType.UniformBuffer
                    || pass.Resources.Exists(resource => resource.Name == declared.Name))
                {
                    DeclareResource(declared, logger);
                }
            }
        }
    }

    /// <summary>Takes the shaders of the pass's data, and finds each resource the parameter of this effect that holds it.
    /// </summary>
    public void PrepareData()
    {
        shaders = AcquireShaders(null);
        held.Add(shaders);
        ReleasePrevious();

        var bound = new BoundPassResource[pass.Resources.Count];
        List<BoundPassResource> withSamplers = [];
        for (var i = 0; i < bound.Length; i++)
        {
            var resource = pass.Resources[i];
            bound[i] = new BoundPassResource(resource, Effect.Parameters[resource.Name],
                resource.Type == EffectParameterType.UniformBuffer ? Effect.ConstantBuffers[resource.Name] : null);
            if (resource.Type == EffectParameterType.TextureWithSampler)
            {
                withSamplers.Add(bound[i]);
            }
        }

        resources = bound;
        texturesWithSamplers = [.. withSamplers];
    }

    private protected abstract void ApplyResources();

    // The stand-in read for a parameter with no live resource in it. One left empty on purpose
    // (GraphicsResource.UnboundResource) is what was asked for: neither reported nor counted as a resource not bound.
    private protected void ReportUnbound(EffectParameter parameter, IHeapResource bound = null)
    {
        if (bound is { IsLeftUnbound: true })
        {
            return;
        }

        ResourcesBound = false;
        if ((_reportedUnbound ??= []).Add(parameter))
        {
            UnboundResource.ReportOnce(Effect.Name, parameter?.Name);
        }
    }

    private protected void BindShaders() => graphicsDevice.BindPassShaders(shaders);

    private void DeclareResource(EffectData.ResourceParameter declared, Logger logger)
    {
        var parameter = Effect.Parameters[declared.Name];
        if (parameter == null)
        {
            Effect.DeclareResourceParameter(declared);
        }
        else if (IsRedefined(declared, (EffectData.ResourceParameter)parameter.ParameterDescription))
        {
            logger.Error("{0}.{1}: {2} is declared differently by another stage.", Effect.Name, Name, declared.Name);
        }
    }

    /// <summary>The Vulkan stage an effect's <paramref name="stage"/> runs at.</summary>
    public static ShaderStageFlagBits GetShaderStage(EffectStage stage) => stage switch
    {
        EffectStage.Vertex => ShaderStageFlagBits.VertexBit,
        EffectStage.Hull => ShaderStageFlagBits.TessellationControlBit,
        EffectStage.Domain => ShaderStageFlagBits.TessellationEvaluationBit,
        EffectStage.Pixel => ShaderStageFlagBits.FragmentBit,
        EffectStage.Task => ShaderStageFlagBits.TaskBitExt,
        EffectStage.Mesh => ShaderStageFlagBits.MeshBitExt,
        EffectStage.Compute => ShaderStageFlagBits.ComputeBit,
        EffectStage.RayGeneration => ShaderStageFlagBits.RaygenBitKhr,
        EffectStage.Miss => ShaderStageFlagBits.MissBitKhr,
        EffectStage.Callable => ShaderStageFlagBits.CallableBitKhr,
        EffectStage.ClosestHit => ShaderStageFlagBits.ClosestHitBitKhr,
        EffectStage.AnyHit => ShaderStageFlagBits.AnyHitBitKhr,
        EffectStage.Intersection => ShaderStageFlagBits.IntersectionBitKhr,
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, null)
    };

    private static bool IsRedefined(EffectData.ResourceParameter left, EffectData.ResourceParameter right)
    {
        return left.Class != right.Class || left.Type != right.Type || left.Count != right.Count
               || left.Access != right.Access || left.IsArrayed != right.IsArrayed;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        Log.Logger.Debug("Disposing EffectPass resources");
        ReleaseShaders();
        base.Dispose(disposeManagedResources);
    }

    private EffectPassShaders AcquireShaders(YCbCrConversion[] conversions) =>
        (EffectPassShaders)GetShaderCache().Acquire(Effect.Data, pass, Effect.Name, Technique?.Name, Name, conversions);

    private IEffectPassShaderCache GetShaderCache() => graphicsDevice.MainDevice.EffectPassShaders;

    private void ReleaseShaders()
    {
        ReleasePrevious();
        foreach (var variant in held)
        {
            GetShaderCache().Release(variant);
        }

        held.Clear();
        shaders = null;
        resources = [];
        texturesWithSamplers = [];
    }

    private void ReleasePrevious()
    {
        foreach (var variant in previousHeld)
        {
            GetShaderCache().Release(variant);
        }

        previousHeld = [];
    }
}
