using System;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Metal;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>A pass on Metal: what it is bound to goes into the argument tables of its stages.</summary>
internal sealed class MetalEffectPass : DisposableObject, IEffectPass
{
    private const ulong ConstantsAlignment = 16;

    private readonly MetalGraphicsDevice _device;
    private readonly Effect _effect;
    private EffectTechnique _technique;
    private EffectData.Pass _pass;
    private MetalEffectPassShaders _shaders;
    private MetalEffectPassShaders _previousShaders;
    private MetalPassResource[] _resources = [];

    public MetalEffectPass(MetalGraphicsDevice device, Effect effect, EffectTechnique technique, EffectData.Pass pass,
        string name) : base(name)
    {
        _device = device;
        _effect = effect;
        _technique = technique;
        _pass = pass;
    }

    public bool ResourcesBound { get; private set; } = true;

    /// <summary>Declares the constant buffers and parameters of its stages, even of a pass Metal cannot run.</summary>
    public void Initialize(Logger logger)
    {
        foreach (var link in _pass.Stages)
        {
            var shader = _effect.Data.Shaders[link.Index];
            foreach (var buffer in shader.ConstantBuffers)
            {
                if (buffer.Size > 0)
                {
                    _effect.DeclareConstantBuffer(buffer, logger);
                }
            }

            foreach (var declared in shader.ResourceParameters)
            {
                if (declared.Type != EffectParameterType.UniformBuffer
                    || _pass.Resources.Exists(resource => resource.Name == declared.Name))
                {
                    DeclareResource(declared, logger);
                }
            }
        }
    }

    /// <summary>Takes a recompiled declaration; the shaders it has are held until the new ones are taken.</summary>
    public void Reset(EffectTechnique technique, EffectData.Pass pass, Logger logger)
    {
        if (_shaders != null)
        {
            ReleasePrevious();
            _previousShaders = _shaders;
            _shaders = null;
        }

        _resources = [];
        _technique = technique;
        _pass = pass;
    }

    /// <summary>Takes the shaders, and finds each resource the parameter of the effect that holds it.</summary>
    public void PrepareData()
    {
        _shaders = (MetalEffectPassShaders)_device.MainDevice.EffectPassShaders.Acquire(_effect.Data, _pass,
            _effect.Name, _technique?.Name, Name, null);
        ReleasePrevious();
        _resources = new MetalPassResource[_pass.Resources.Count];
        for (var i = 0; i < _resources.Length; i++)
        {
            var declared = _pass.Resources[i];
            _resources[i] = new MetalPassResource(declared, _effect.Parameters[declared.Name],
                declared.Type == EffectParameterType.UniformBuffer ? _effect.ConstantBuffers[declared.Name] : null);
        }
    }

    public void Apply()
    {
        if (_shaders == null)
        {
            throw new InvalidOperationException($"{_effect.Name}.{Name} has no shaders: its effect could not be made.");
        }

        if (_shaders.UnsupportedReason != null)
        {
            throw new NotSupportedException(_shaders.UnsupportedReason);
        }

        _effect.CurrentTechnique = _technique;
        _device.CurrentEffectPass = this;
        ResourcesBound = true;

        _device.UseShaders(_shaders);
        var linker = (MetalResourceLinker)_effect.ResourceLinker;
        foreach (var stage in _shaders.Stages)
        {
            var arguments = _device.GetArguments(stage.Stage);
            foreach (var declared in stage.Bindings)
            {
                switch (declared.Kind)
                {
                    case BindingType.Buffer:
                        arguments.SetBuffer(declared.Index, FindAddress(linker, declared));
                        break;
                    case BindingType.Texture:
                        SetTextures(linker, arguments, declared);
                        break;
                    default:
                        arguments.SetSampler(declared.Index, FindSampler(linker, declared));
                        break;
                }
            }
        }
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        ReleasePrevious();
        if (_shaders != null)
        {
            _device.MainDevice.EffectPassShaders.Release(_shaders);
            _shaders = null;
        }

        _resources = [];
        base.Dispose(disposeManagedResources);
    }

    private static bool IsLive(GraphicsResource resource) =>
        resource is { IsRetired: false } and not DisposableObject { IsDisposed: true };

    private void DeclareResource(EffectData.ResourceParameter declared, Logger logger)
    {
        var parameter = _effect.Parameters[declared.Name];
        if (parameter == null)
        {
            _effect.DeclareResourceParameter(declared);
            return;
        }

        var known = (EffectData.ResourceParameter)parameter.ParameterDescription;
        if (known.Class != declared.Class || known.Type != declared.Type || known.Count != declared.Count
            || known.Access != declared.Access)
        {
            logger.Error("{0}.{1}: {2} is declared differently by another stage.", _effect.Name, Name, declared.Name);
        }
    }

    private void ReleasePrevious()
    {
        if (_previousShaders != null)
        {
            _device.MainDevice.EffectPassShaders.Release(_previousShaders);
            _previousShaders = null;
        }
    }

    private ulong FindAddress(MetalResourceLinker linker, MetalBinding declared)
    {
        if (declared.IsTextureTable)
        {
            return _device.MainDevice.TextureTable.Address;
        }

        var resource = _resources[declared.Resource];
        if (resource.Constants != null)
        {
            return _device.Pages.Upload(resource.Constants, ConstantsAlignment);
        }

        var bound = linker.GetBound(resource.Parameter.ParameterDescription);
        if (bound.Resource is Buffer buffer && IsLive(buffer))
        {
            return buffer.Metal.Memory.Address;
        }

        ReportUnbound(resource.Parameter, bound);
        return _device.MainDevice.StandIns.BufferAddress;
    }

    private void SetTextures(MetalResourceLinker linker, MetalArguments arguments, MetalBinding declared)
    {
        var parameter = _resources[declared.Resource].Parameter;
        for (var i = 0u; i < declared.Count; i++)
        {
            var bound = linker.GetBound(parameter.ParameterDescription, i);
            if (bound.Resource is Texture texture && IsLive(texture))
            {
                arguments.SetTexture(declared.Index + i, texture.Metal.GetId(declared.TextureType));
                continue;
            }

            ReportUnbound(parameter, bound);
            arguments.SetTexture(declared.Index + i, _device.MainDevice.StandIns.GetTexture(declared));
        }
    }

    private ResourceID FindSampler(MetalResourceLinker linker, MetalBinding declared)
    {
        var resource = _resources[declared.Resource];
        if (resource.Declared.Type != EffectParameterType.Sampler)
        {
            return _device.MainDevice.StandIns.Sampler;
        }

        var bound = linker.GetBound(resource.Parameter.ParameterDescription);
        if (bound.Resource != null)
        {
            return bound.Sampler;
        }

        ReportUnbound(resource.Parameter, bound);
        return _device.MainDevice.StandIns.Sampler;
    }

    private void ReportUnbound(EffectParameter parameter, in MetalBoundResource bound)
    {
        if (!bound.IsLeftUnbound)
        {
            ResourcesBound = false;
            _device.MainDevice.ReportUnbound(_effect.Name, parameter.Name);
        }
    }
}
