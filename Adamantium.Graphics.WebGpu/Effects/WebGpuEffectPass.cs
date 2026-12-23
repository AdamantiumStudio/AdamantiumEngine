using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.WebGpu;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>A pass on WebGPU: a bind group for each its shaders declare, constants at offsets of their own.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuEffectPass : DisposableObject, IEffectPass
{
    private const ulong ConstantsAlignment = 256;

    private readonly WebGpuGraphicsDevice _device;
    private readonly Effect _effect;
    private readonly HashSet<EffectParameter> _reportedUnbound = [];
    private EffectTechnique _technique;
    private EffectData.Pass _pass;
    private WebGpuEffectPassShaders _shaders;
    private WebGpuEffectPassShaders _previousShaders;
    private WebGpuPassResource[] _resources = [];
    private object[][] _bound = [];
    private ulong[][] _sizes = [];
    private uint[][] _offsets = [];

    public WebGpuEffectPass(WebGpuGraphicsDevice device, Effect effect, EffectTechnique technique, EffectData.Pass pass,
        string name) : base(name)
    {
        _device = device;
        _effect = effect;
        _technique = technique;
        _pass = pass;
    }

    public bool ResourcesBound { get; private set; } = true;

    /// <summary>Declares the constant buffers and parameters of its stages, even of a pass WebGPU cannot run.</summary>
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
        _bound = [];
        _technique = technique;
        _pass = pass;
    }

    /// <summary>Takes the shaders, and finds each resource the parameter of the effect that holds it.</summary>
    public void PrepareData()
    {
        _shaders = (WebGpuEffectPassShaders)_device.MainDevice.EffectPassShaders.Acquire(_effect.Data, _pass,
            _effect.Name, _technique?.Name, Name, null);
        ReleasePrevious();
        _resources = new WebGpuPassResource[_pass.Resources.Count];
        for (var i = 0; i < _resources.Length; i++)
        {
            var declared = _pass.Resources[i];
            _resources[i] = new WebGpuPassResource(declared, _effect.Parameters[declared.Name],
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

        var groups = _shaders.Groups;
        if (_bound.Length != groups.Length)
        {
            MakeRoom(groups);
        }

        _device.BeginPass(_shaders);
        for (var i = 0; i < groups.Length; i++)
        {
            FillGroup(i, groups[i]);
            _device.UseGroup(i, groups[i].Take(_bound[i], _sizes[i], _device.MainDevice.Frames), _offsets[i]);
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

    private void MakeRoom(WebGpuPassGroup[] groups)
    {
        _bound = new object[groups.Length][];
        _sizes = new ulong[groups.Length][];
        _offsets = new uint[groups.Length][];
        for (var i = 0; i < groups.Length; i++)
        {
            _bound[i] = new object[groups[i].Bindings.Length];
            _sizes[i] = new ulong[groups[i].Bindings.Length];
            _offsets[i] = new uint[Array.FindAll(groups[i].Bindings, binding => binding.IsUniform).Length];
        }
    }

    private void FillGroup(int index, WebGpuPassGroup group)
    {
        var constants = 0;
        for (var binding = 0; binding < group.Bindings.Length; binding++)
        {
            var declared = group.Bindings[binding];
            var resource = group.Resources[binding];
            if (declared.IsUniform)
            {
                var (page, offset) = Upload(_resources[resource].Constants, out _sizes[index][binding]);
                _bound[index][binding] = page;
                _offsets[index][constants++] = (uint)offset;
            }
            else
            {
                _bound[index][binding] = declared.IsDeviceMemory
                    ? _device.MainDevice.DeviceMemory.Buffer
                    : Find(declared, _resources[resource]);
            }
        }
    }

    private (GpuBuffer Page, ulong Offset) Upload(EffectConstantBuffer constants, out ulong size)
    {
        // Outside the device memory: a compute shader writes that, and WebGPU lets a buffer written be read no other way.
        var (page, offset) = _device.ConstantPages.UploadRange(constants, ConstantsAlignment);
        var memory = page.WebGpu;
        size = constants.BackingBuffer.Size;
        return (memory.Handle, memory.Offset + offset);
    }

    private object Find(in WebGpuBinding declared, in WebGpuPassResource resource)
    {
        var parameter = resource.Parameter;
        var standIns = _device.MainDevice.StandIns;
        if (resource.Declared.Type == EffectParameterType.TextureWithSampler && declared.IsSampler)
        {
            return standIns.Sampler;
        }

        var bound = ((WebGpuResourceLinker)_effect.ResourceLinker).FirstOf(parameter.ParameterDescription);
        switch (resource.Declared.Type)
        {
            case EffectParameterType.Sampler:
                if (bound.Sampler != null) return bound.Sampler;

                ReportUnbound(parameter, bound);
                return standIns.Sampler;
            case EffectParameterType.StorageBuffer:
                if (IsLive(bound.Resource))
                {
                    throw new NotSupportedException(
                        $"{_effect.Name}.{parameter.Name}: on WebGPU a buffer is read by its address, not bound.");
                }

                ReportUnbound(parameter, bound);
                return standIns.Buffer;
            default:
                if (bound.Resource is ITexture texture && IsLive(texture))
                {
                    return texture.WebGpu.ViewOf(declared.Dimension, declared.SampleType);
                }

                ReportUnbound(parameter, bound);
                return standIns.TextureOf(declared);
        }
    }

    private static bool IsLive(object resource) =>
        resource is GraphicsResource { IsRetired: false } and not DisposableObject { IsDisposed: true };

    private void ReportUnbound(EffectParameter parameter, in WebGpuBoundResource bound)
    {
        if (bound.IsLeftUnbound)
        {
            return;
        }

        ResourcesBound = false;
        if (_reportedUnbound.Add(parameter))
        {
            _device.MainDevice.ReportUnbound(_effect.Name, parameter.Name);
        }
    }
}
