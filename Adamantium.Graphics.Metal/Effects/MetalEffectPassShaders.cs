using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>The shaders of a pass on Metal, and a pipeline for each state met; every render device draws with them.</summary>
internal sealed partial class MetalEffectPassShaders : IEffectPassShaders
{
    private readonly Lock _sync = new();
    private readonly MetalMainGraphicsDevice _main;
    private readonly EffectData _data;
    private readonly string _name;
    private readonly Dictionary<MetalPipelineState, RenderPipelineState> _pipelines = [];
    private MetalPassStage _vertex;
    private MetalPassStage _pixel;
    private int _outputs;

    public MetalEffectPassShaders(MetalMainGraphicsDevice main, EffectData data, EffectData.Pass pass, string name,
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

    public MetalPassStage[] Stages { get; private set; } = [];

    /// <summary>The pipeline of a pass that computes; null of one that draws.</summary>
    public ComputePipelineState Compute { get; private set; }

    /// <summary>How many threads one group of the compute shader is.</summary>
    public Size GroupSize { get; private set; }

    /// <summary>Whether its vertex shader reads textures, which pixels drawn before may have written.</summary>
    public bool ReadsTexturesInVertices { get; private set; }

    public void Create()
    {
        // Effects of one data share these, and may be made on two threads at once.
        lock (_sync)
        {
            if (Stages.Length > 0 || UnsupportedReason != null)
            {
                return;
            }

            List<MetalPassStage> made = [];
            try
            {
                foreach (var link in Pass.Stages)
                {
                    var shader = _data.Shaders[link.Index];
                    var stage = new MetalPassStage(_main, link.Stage, Pass, shader, $"{_name} {shader.EntryPoint}");
                    made.Add(stage);
                    Take(stage, shader);
                }
            }
            catch
            {
                made.ForEach(stage => stage.Dispose());
                throw;
            }

            Stages = [.. made];
        }
    }

    /// <summary>The pipeline drawing with these shaders in <paramref name="state"/>, made the first time.</summary>
    public RenderPipelineState GetPipeline(in MetalPipelineState state)
    {
        lock (_sync)
        {
            if (_pipelines.TryGetValue(state, out var made))
            {
                return made;
            }

            using var pool = AutoreleasePool.Create();
            using var descriptor = new RenderPipelineDescriptor { VertexFunctionDescriptor = _vertex.Function };
            if (_pixel != null)
            {
                descriptor.FragmentFunctionDescriptor = _pixel.Function;
            }

            descriptor.Label = _name;
            state.Describe(descriptor, _outputs);
            made = _main.Compiler.NewRenderPipelineState(descriptor, null);
            _pipelines.Add(state, made);
            return made;
        }
    }

    public void Dispose()
    {
        // A render device being removed has its last frames drawn yet, and Metal keeps no pipeline for them.
        foreach (var pipeline in _pipelines.Values)
        {
            _main.Releases.Add(pipeline);
        }

        if (Compute != null)
        {
            _main.Releases.Add(Compute);
        }

        foreach (var stage in Stages)
        {
            stage.Dispose();
        }

        _pipelines.Clear();
        Stages = [];
        Compute = null;
    }

    [GeneratedRegex(@"\[\[color\(\d+\)")]
    private static partial Regex Output();

    private void Take(MetalPassStage stage, EffectData.Shader shader)
    {
        switch (stage.Stage)
        {
            case EffectStage.Vertex:
                _vertex = stage;
                ReadsTexturesInVertices = Array.Exists(stage.Bindings,
                    binding => binding.Kind == BindingType.Texture || binding.IsTextureTable);
                break;
            case EffectStage.Pixel:
                _pixel = stage;
                _outputs = Output().Count(shader.Metal);
                break;
            default:
                var size = shader.GroupSize;
                GroupSize = new Size { Width = size[0], Height = size[1], Depth = size[2] };
                using (var descriptor = new ComputePipelineDescriptor { ComputeFunctionDescriptor = stage.Function })
                {
                    descriptor.Label = _name;
                    descriptor.RequiredThreadsPerThreadgroup = GroupSize;
                    Compute = _main.Compiler.NewComputePipelineState(descriptor, null);
                }

                break;
        }
    }

    private string FindUnsupported()
    {
        foreach (var link in Pass.Stages)
        {
            if (link.Stage is not (EffectStage.Vertex or EffectStage.Pixel or EffectStage.Compute))
            {
                return $"{_name}: the Metal back end runs vertex, pixel and compute shaders, not {link.Stage}.";
            }

            var shader = _data.Shaders[link.Index];
            if (shader.Metal == null)
            {
                return $"{_name} was compiled without Metal: add Metal to AdamantiumShaderTargets.";
            }

            if (link.Stage == EffectStage.Compute && shader.GroupSize.Length == 0)
            {
                return $"{_name}: {shader.EntryPoint} declares no fixed size of its groups, which Metal has to be told.";
            }
        }

        return null;
    }
}
