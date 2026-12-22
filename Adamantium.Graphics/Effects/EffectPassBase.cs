using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Serilog;

namespace Adamantium.Graphics.Effects;

/// <summary>A pass of an effect on any back end: its shaders, shared by every effect of its data, and what its resources are bound to.</summary>
public abstract class EffectPassBase<TShaders> : DisposableObject, IEffectPass where TShaders : class, IEffectPassShaders
{
    private readonly IGraphicsDevice _device;
    private EffectTechnique _technique;
    private List<TShaders> _held = [];
    private List<TShaders> _previousHeld = [];
    private BoundPassResource[] _texturesWithSamplers = [];
    private HashSet<EffectParameter> _reportedUnbound;

    protected EffectPassBase(IGraphicsDevice device, Effect effect, EffectTechnique technique, EffectData.Pass pass,
        string name) : base(name)
    {
        _device = device;
        _technique = technique;
        Effect = effect;
        Pass = pass;
    }

    public Effect Effect { get; }

    public bool ResourcesBound { get; private set; } = true;

    protected EffectData.Pass Pass { get; private set; }

    protected TShaders Shaders { get; private set; }

    protected BoundPassResource[] Resources { get; private set; } = [];

    /// <summary>Applies the pass: its shaders, its constant buffers as they stand and its resources.</summary>
    public void Apply()
    {
        if (Shaders == null)
        {
            throw new InvalidOperationException($"{Effect.Name}.{Name} has no shaders: its effect could not be made.");
        }

        if (Shaders.UnsupportedReason != null)
        {
            throw new NotSupportedException(Shaders.UnsupportedReason);
        }

        Effect.CurrentTechnique = _technique;
        _device.CurrentEffectPass = this;
        ResourcesBound = true;

        if (_texturesWithSamplers.Length > 0)
        {
            ChooseShaders();
        }

        ApplyResources();
    }

    /// <summary>Takes a recompiled declaration of this pass; its shaders are held until the new ones are taken.</summary>
    public void Reset(EffectTechnique technique, EffectData.Pass pass, Logger logger)
    {
        if (Shaders != null)
        {
            ReleasePrevious();
            _previousHeld = _held;
            _held = [];
            Shaders = null;
        }

        Resources = [];
        _texturesWithSamplers = [];
        _technique = technique;
        Pass = pass;
    }

    /// <summary>Declares the constant buffers and parameters of its stages, even of a pass the device cannot run.</summary>
    public void Initialize(Logger logger)
    {
        foreach (var link in Pass.Stages)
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
                    || Pass.Resources.Exists(resource => resource.Name == declared.Name))
                {
                    DeclareResource(declared, logger);
                }
            }
        }
    }

    /// <summary>Takes the shaders, and finds each resource the parameter of this effect that holds it.</summary>
    public void PrepareData()
    {
        Shaders = AcquireShaders(null);
        _held.Add(Shaders);
        ReleasePrevious();

        var bound = new BoundPassResource[Pass.Resources.Count];
        List<BoundPassResource> withSamplers = [];
        for (var i = 0; i < bound.Length; i++)
        {
            var resource = Pass.Resources[i];
            bound[i] = new BoundPassResource(resource, Effect.Parameters[resource.Name],
                resource.Type == EffectParameterType.UniformBuffer ? Effect.ConstantBuffers[resource.Name] : null);
            if (resource.Type == EffectParameterType.TextureWithSampler)
            {
                withSamplers.Add(bound[i]);
            }
        }

        Resources = bound;
        _texturesWithSamplers = [.. withSamplers];
    }

    protected abstract void ApplyResources();

    /// <summary>Tells once that a parameter is not bound, unless it was left so on purpose.</summary>
    protected void ReportUnbound(EffectParameter parameter, IBoundResource bound = null)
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

    protected override void Dispose(bool disposeManagedResources)
    {
        Log.Logger.Debug("Disposing EffectPass resources");
        ReleaseShaders();
        base.Dispose(disposeManagedResources);
    }

    private static YCbCrConversion ConversionOf(BoundPassResource bound, EffectResourceLinker linker)
    {
        // A texture not bound, or gone, is read as the stand-in, of no conversion.
        var images = linker.GetSampledImages(bound.Parameter.ParameterDescription);
        return images.Length > 0 && images[0]?.Resource is { IsRetired: false, IsDisposed: false } texture
            ? texture.YCbCrConversion
            : null;
    }

    private static bool IsRedefined(EffectData.ResourceParameter left, EffectData.ResourceParameter right)
    {
        return left.Class != right.Class || left.Type != right.Type || left.Count != right.Count
               || left.Access != right.Access;
    }

    private void ChooseShaders()
    {
        // The samplers of conversions are fixed in the shaders, so each set of conversions has shaders of its own.
        var linker = (EffectResourceLinker)Effect.ResourceLinker;
        if (Matches(Shaders, linker))
        {
            return;
        }

        foreach (var variant in _held)
        {
            if (Matches(variant, linker))
            {
                Shaders = variant;
                return;
            }
        }

        var conversions = new YCbCrConversion[_texturesWithSamplers.Length];
        for (var i = 0; i < conversions.Length; i++)
        {
            conversions[i] = ConversionOf(_texturesWithSamplers[i], linker);
        }

        Shaders = AcquireShaders(conversions);
        _held.Add(Shaders);
        if (Shaders.UnsupportedReason != null)
        {
            throw new NotSupportedException(Shaders.UnsupportedReason);
        }
    }

    private bool Matches(TShaders variant, EffectResourceLinker linker)
    {
        for (var i = 0; i < _texturesWithSamplers.Length; i++)
        {
            if (!Equals(variant.Conversions[i], ConversionOf(_texturesWithSamplers[i], linker)))
            {
                return false;
            }
        }

        return true;
    }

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

    private TShaders AcquireShaders(YCbCrConversion[] conversions) =>
        (TShaders)GetShaderCache().Acquire(Effect.Data, Pass, Effect.Name, _technique?.Name, Name, conversions);

    private IEffectPassShaderCache GetShaderCache() => _device.MainDevice.EffectPassShaders;

    private void ReleaseShaders()
    {
        ReleasePrevious();
        foreach (var variant in _held)
        {
            GetShaderCache().Release(variant);
        }

        _held.Clear();
        Shaders = null;
        Resources = [];
        _texturesWithSamplers = [];
    }

    private void ReleasePrevious()
    {
        foreach (var variant in _previousHeld)
        {
            GetShaderCache().Release(variant);
        }

        _previousHeld = [];
    }
}
