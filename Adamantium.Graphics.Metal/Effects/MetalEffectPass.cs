using System;
using System.Collections.Generic;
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

    // One for each set of conversions its textures with samplers were met with.
    private List<MetalEffectPassShaders> _held = [];
    private List<MetalEffectPassShaders> _previousHeld = [];
    private MetalPassResource[] _resources = [];
    private EffectParameter[] _texturesWithSamplers = [];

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
            Release(_previousHeld);
            _previousHeld = _held;
            _held = [];
            _shaders = null;
        }

        _resources = [];
        _texturesWithSamplers = [];
        _technique = technique;
        _pass = pass;
    }

    /// <summary>Takes the shaders, and finds each resource the parameter of the effect that holds it.</summary>
    public void PrepareData()
    {
        _shaders = Hold(null);
        Release(_previousHeld);
        _resources = new MetalPassResource[_pass.Resources.Count];
        List<EffectParameter> withSamplers = [];
        for (var i = 0; i < _resources.Length; i++)
        {
            var declared = _pass.Resources[i];
            _resources[i] = new MetalPassResource(declared, _effect.Parameters[declared.Name],
                declared.Type == EffectParameterType.UniformBuffer ? _effect.ConstantBuffers[declared.Name] : null);
            if (declared.Type == EffectParameterType.TextureWithSampler)
            {
                withSamplers.Add(_resources[i].Parameter);
            }
        }

        _texturesWithSamplers = [.. withSamplers];
    }

    public void Apply()
    {
        if (_shaders == null)
        {
            throw new InvalidOperationException($"{_effect.Name}.{Name} has no shaders: its effect could not be made.");
        }

        var linker = (MetalResourceLinker)_effect.ResourceLinker;
        _shaders = FindShaders(linker);
        if (_shaders.UnsupportedReason != null)
        {
            throw new NotSupportedException(_shaders.UnsupportedReason);
        }

        _effect.CurrentTechnique = _technique;
        _device.CurrentEffectPass = this;
        ResourcesBound = true;

        _device.UseShaders(_shaders);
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
                    case BindingType.InstanceAccelerationStructure:
                        arguments.SetScene(declared.Index, FindScene(linker, declared));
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
        Release(_previousHeld);
        Release(_held);
        _shaders = null;
        _resources = [];
        _texturesWithSamplers = [];
        base.Dispose(disposeManagedResources);
    }

    /// <summary>The conversion of the texture bound to <paramref name="parameter"/>; null where it has none, or is
    /// gone.</summary>
    private static YCbCrConversion FindConversion(MetalResourceLinker linker, EffectParameter parameter) =>
        linker.GetBound(parameter.ParameterDescription).Resource is ITexture { IsRetired: false } texture
            ? texture.YCbCrConversion
            : null;

    /// <summary>The shaders written for the conversions of the textures bound now.</summary>
    private MetalEffectPassShaders FindShaders(MetalResourceLinker linker)
    {
        foreach (var shaders in _held)
        {
            if (IsWrittenFor(shaders, linker))
            {
                return shaders;
            }
        }

        var conversions = new YCbCrConversion[_texturesWithSamplers.Length];
        for (var i = 0; i < conversions.Length; i++)
        {
            conversions[i] = FindConversion(linker, _texturesWithSamplers[i]);
        }

        return Hold(conversions);
    }

    private bool IsWrittenFor(MetalEffectPassShaders shaders, MetalResourceLinker linker)
    {
        for (var i = 0; i < _texturesWithSamplers.Length; i++)
        {
            if (!Equals(shaders.Conversions[i], FindConversion(linker, _texturesWithSamplers[i])))
            {
                return false;
            }
        }

        return true;
    }

    private MetalEffectPassShaders Hold(YCbCrConversion[] conversions)
    {
        var shaders = (MetalEffectPassShaders)_device.MainDevice.EffectPassShaders.Acquire(_effect.Data, _pass,
            _effect.Name, _technique?.Name, Name, conversions);
        _held.Add(shaders);
        return shaders;
    }

    private void Release(List<MetalEffectPassShaders> held)
    {
        foreach (var shaders in held)
        {
            _device.MainDevice.EffectPassShaders.Release(shaders);
        }

        held.Clear();
    }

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
        if (bound.Resource is IBuffer { IsRetired: false } buffer)
        {
            return buffer.Metal.Memory.Address;
        }

        ReportUnbound(resource.Parameter, bound);
        return _device.MainDevice.StandIns.BufferAddress;
    }

    private ResourceID FindScene(MetalResourceLinker linker, MetalBinding declared)
    {
        var parameter = _resources[declared.Resource].Parameter;
        var bound = linker.GetBound(parameter.ParameterDescription);
        if (bound.Resource is RayTracingScene { IsRetired: false } scene)
        {
            return scene.Metal.Id;
        }

        ReportUnbound(parameter, bound);
        return _device.MainDevice.StandIns.SceneId;
    }

    private void SetTextures(MetalResourceLinker linker, MetalArguments arguments, MetalBinding declared)
    {
        var parameter = _resources[declared.Resource].Parameter;
        for (var i = 0u; i < declared.Count; i++)
        {
            var bound = linker.GetBound(parameter.ParameterDescription, i);
            if (bound.Resource is ITexture { IsRetired: false } texture)
            {
                arguments.SetTexture(declared.Index + i, declared.IsChroma
                    ? texture.Metal.ChromaId
                    : texture.Metal.GetId(declared.TextureType));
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
