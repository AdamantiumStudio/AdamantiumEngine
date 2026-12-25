using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>The shaders of a pass on WebGPU, the layout of what they read, a pipeline for each state met.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuEffectPassShaders : IEffectPassShaders
{
    private readonly WebGpuMainGraphicsDevice _main;
    private readonly EffectData _data;
    private readonly string _name;
    private readonly List<GpuShaderModule> _modules = [];
    private readonly List<WebGpuPassPipeline> _pipelines = [];
    private GpuShaderModule _vertex;
    private GpuShaderModule _compute;
    private GpuComputePipeline _computePipeline;
    private GpuPipelineLayout _layout;
    private int _outputs;

    public WebGpuEffectPassShaders(WebGpuMainGraphicsDevice main, EffectData data, EffectData.Pass pass, string name,
        YCbCrConversion[] conversions)
    {
        _main = main;
        _data = data;
        _name = name;
        Pass = pass;
        Conversions = conversions;
        UnsupportedReason = FindUnsupported();
    }

    public EffectData.Pass Pass { get; }

    public YCbCrConversion[] Conversions { get; }

    public string UnsupportedReason { get; }

    public WebGpuPassGroup[] Groups { get; private set; } = [];

    public GpuShaderModule PixelModule { get; private set; }

    public void Create()
    {
        if (_layout != null || UnsupportedReason != null)
        {
            return;
        }

        var stages = new SortedDictionary<(uint Group, uint Binding), (WebGpuBinding Binding, GpuShaderStage Stages)>();
        foreach (var link in Pass.Stages)
        {
            var shader = _data.Shaders[link.Index];
            var stage = link.Stage switch
            {
                EffectStage.Vertex => GpuShaderStage.Vertex,
                EffectStage.Compute => GpuShaderStage.Compute,
                _ => GpuShaderStage.Fragment
            };
            foreach (var resource in shader.WgslResources)
            {
                stages.TryGetValue((resource.Group, resource.Binding), out var known);
                stages[(resource.Group, resource.Binding)] = (new WebGpuBinding(resource), known.Stages | stage);
            }

            var module = _main.Device.CreateShaderModule(new GpuShaderModuleDescriptor
            {
                Label = $"{_name} {shader.EntryPoint}", Code = shader.Wgsl
            });
            _modules.Add(module);
            switch (link.Stage)
            {
                case EffectStage.Vertex:
                    _vertex = module;
                    break;
                case EffectStage.Compute:
                    _compute = module;
                    break;
                default:
                    PixelModule = module;
                    _outputs = (int)shader.WgslColorCount;
                    break;
            }
        }

        CreateLayout(stages.Values);
    }

    /// <summary>The pipeline drawing with these shaders in <paramref name="state"/>, made the first time, for which the
    /// card waits.</summary>
    public GpuRenderPipeline PipelineOf(in WebGpuPipelineState state)
    {
        var known = Find(state);
        if (known?.Handle != null)
        {
            return known.Handle;
        }

        // Described first: a state WebGPU has no words for is told to who draws, and leaves nothing behind.
        var descriptor = Describe(state);
        known ??= Add(state);
        known.Handle = _main.Device.CreateRenderPipeline(descriptor);
        return known.Handle;
    }

    /// <summary>The pipeline drawing with these shaders in <paramref name="state"/>, or null while the browser makes it
    /// beside the others.</summary>
    public GpuRenderPipeline FindPipeline(in WebGpuPipelineState state)
    {
        if (Find(state) is { } known)
        {
            return known.Handle;
        }

        var descriptor = Describe(state);

        // The calls before it are made now: an error of theirs is not the pipeline's.
        _main.Gpu.Flush();
        _ = MakeAsync(Add(state), descriptor);
        return null;
    }

    /// <summary>The pipeline running its compute shader, made the first time.</summary>
    public GpuComputePipeline TakeComputePipeline()
    {
        if (_compute == null)
        {
            throw new InvalidOperationException($"{_name} has no compute shader to dispatch.");
        }

        return _computePipeline ??= _main.Device.CreateComputePipeline(new GpuComputePipelineDescriptor
        {
            Label = _name, Layout = _layout, Compute = new GpuProgrammableStage { Module = _compute }
        });
    }

    public void Dispose()
    {
        _computePipeline?.Dispose();
        _computePipeline = null;
        foreach (var pipeline in _pipelines)
        {
            pipeline.Handle?.Dispose();
        }

        foreach (var group in Groups)
        {
            group.Dispose();
        }

        foreach (var module in _modules)
        {
            module.Dispose();
        }

        _pipelines.Clear();
        _modules.Clear();
        Groups = [];
        _layout?.Dispose();
        _layout = null;
    }

    private WebGpuPassPipeline Find(in WebGpuPipelineState state)
    {
        foreach (var known in _pipelines)
        {
            if (known.State.Matches(state))
            {
                return known;
            }
        }

        return null;
    }

    private WebGpuPassPipeline Add(in WebGpuPipelineState state)
    {
        var added = new WebGpuPassPipeline(state);
        _pipelines.Add(added);
        return added;
    }

    private GpuRenderPipelineDescriptor Describe(in WebGpuPipelineState state)
    {
        // A pass without a pixel shader still draws into targets, whose colors it leaves alone.
        var pixel = PixelModule ?? _main.DepthClear.PixelModule;
        return state.ToDescriptor(_name, _layout, _vertex, pixel, _outputs);
    }

    private async Task MakeAsync(WebGpuPassPipeline wanted, GpuRenderPipelineDescriptor descriptor)
    {
        GpuRenderPipeline made = null;
        try
        {
            made = await _main.Device.CreateRenderPipelineAsync(descriptor);
        }
        catch (JSException)
        {
            // Made below as any other, it fails again, and the device tells what is wrong.
        }

        // Meanwhile the shaders may have gone, or a draw that could not wait has had it made.
        if (!_pipelines.Contains(wanted) || wanted.Handle != null)
        {
            made?.Dispose();
            return;
        }

        wanted.Handle = made ?? _main.Device.CreateRenderPipeline(descriptor);
    }

    private void CreateLayout(IEnumerable<(WebGpuBinding Binding, GpuShaderStage Stages)> declared)
    {
        var all = declared.ToArray();
        var groups = new WebGpuPassGroup[all.Length == 0 ? 0 : all.Max(item => item.Binding.Group) + 1];
        for (var i = 0u; i < groups.Length; i++)
        {
            var own = all.Where(item => item.Binding.Group == i).ToArray();
            groups[i] = new WebGpuPassGroup(_main.Device, own.Select(item => item.Binding).ToArray(),
                own.Select(item => Pass.Resources.FindIndex(resource => resource.Name == item.Binding.Name)).ToArray(),
                own.Select(item => item.Stages).ToArray());
        }

        Groups = groups;
        _layout = _main.Device.CreatePipelineLayout(new GpuPipelineLayoutDescriptor
        {
            BindGroupLayouts = groups.Select(group => group.Layout).ToArray()
        });
    }

    private string FindUnsupported()
    {
        foreach (var link in Pass.Stages)
        {
            if (link.Stage is not (EffectStage.Vertex or EffectStage.Pixel or EffectStage.Compute))
            {
                return $"{_name}: the WebGPU back end runs vertex, pixel and compute shaders, not {link.Stage}.";
            }

            if (_data.Shaders[link.Index].Wgsl == null)
            {
                return $"{_name} was compiled without WGSL: add Wgsl to AdamantiumShaderTargets.";
            }
        }

        return Pass.Resources.Exists(resource => resource.Count == 0)
            ? $"{_name}: WebGPU has no texture arrays of no length."
            : null;
    }
}
