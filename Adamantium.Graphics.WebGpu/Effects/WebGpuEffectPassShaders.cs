using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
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
    private readonly Dictionary<WebGpuPipelineState, GpuRenderPipeline> _pipelines = [];
    private GpuShaderModule _vertex;
    private GpuShaderModule _pixel;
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

    public void Create()
    {
        if (_layout != null || UnsupportedReason != null)
        {
            return;
        }

        var stages = new SortedDictionary<(uint Group, uint Binding), (WgslBinding Binding, GpuShaderStage Stages)>();
        foreach (var link in Pass.Stages)
        {
            var shader = _data.Shaders[link.Index];
            var stage = link.Stage == EffectStage.Vertex ? GpuShaderStage.Vertex : GpuShaderStage.Fragment;
            foreach (var binding in WgslBinding.Read(shader.Wgsl))
            {
                stages.TryGetValue((binding.Group, binding.Binding), out var known);
                stages[(binding.Group, binding.Binding)] = (binding, known.Stages | stage);
            }

            var module = _main.Device.CreateShaderModule(new GpuShaderModuleDescriptor
            {
                Label = $"{_name} {shader.EntryPoint}", Code = shader.Wgsl
            });
            _modules.Add(module);
            if (link.Stage == EffectStage.Vertex)
            {
                _vertex = module;
            }
            else
            {
                _pixel = module;
                _outputs = WgslOutputs.Count(shader.Wgsl);
            }
        }

        CreateLayout(stages.Values);
    }

    /// <summary>The pipeline drawing with these shaders in <paramref name="state"/>, made the first time.</summary>
    public GpuRenderPipeline PipelineOf(in WebGpuPipelineState state)
    {
        if (!_pipelines.TryGetValue(state, out var pipeline))
        {
            // A pass without a pixel shader still draws into targets, whose colors it leaves alone.
            pipeline = _main.Device.CreateRenderPipeline(state.ToDescriptor(_name, _layout, _vertex,
                _pixel ?? _main.DepthClear.Module, _outputs));
            _pipelines.Add(state, pipeline);
        }

        return pipeline;
    }

    public void Dispose()
    {
        foreach (var pipeline in _pipelines.Values)
        {
            pipeline.Dispose();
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

    private void CreateLayout(IEnumerable<(WgslBinding Binding, GpuShaderStage Stages)> declared)
    {
        var all = declared.ToArray();
        var groups = new WebGpuPassGroup[all.Length == 0 ? 0 : all.Max(item => item.Binding.Group) + 1];
        for (var i = 0u; i < groups.Length; i++)
        {
            var own = all.Where(item => item.Binding.Group == i).ToArray();
            groups[i] = new WebGpuPassGroup(_main.Device, own.Select(item => item.Binding).ToArray(),
                own.Select(item => Pass.Resources.FindIndex(item.Binding.Is)).ToArray(),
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
            if (link.Stage is not (EffectStage.Vertex or EffectStage.Pixel))
            {
                return $"{_name}: the WebGPU back end runs vertex and pixel shaders, not {link.Stage}.";
            }

            var wgsl = _data.Shaders[link.Index].Wgsl;
            if (wgsl == null)
            {
                return $"{_name} was compiled without WGSL: add Wgsl to AdamantiumShaderTargets.";
            }

            foreach (var binding in WgslBinding.Read(wgsl))
            {
                if (!binding.IsDeviceMemory && !Pass.Resources.Exists(binding.Is))
                {
                    return $"{_name}: {binding.Name} of the shader in WGSL is not a parameter of the pass.";
                }
            }
        }

        return Pass.Resources.Exists(resource => resource.Count == 0)
            ? $"{_name}: WebGPU has no texture arrays of no length."
            : null;
    }
}
