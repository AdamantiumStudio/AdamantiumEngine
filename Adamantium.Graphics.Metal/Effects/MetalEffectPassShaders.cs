using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal.Effects;

/// <summary>The shaders of a pass on Metal, and a pipeline for each state met; every render device draws with them.</summary>
internal sealed class MetalEffectPassShaders : IEffectPassShaders
{
    private readonly Lock _sync = new();
    private readonly MetalMainGraphicsDevice _main;
    private readonly EffectData _data;
    private readonly string _name;
    private readonly MetalPassLayout _layout;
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
        _layout = new MetalPassLayout(pass, conversions);
        UnsupportedReason = FindUnsupported();
    }

    public EffectData.Pass Pass { get; }

    public YCbCrConversion[] Conversions { get; }

    public string UnsupportedReason { get; private set; }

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
                    var compiled = _data.Shaders[link.Index];
                    var shader = new MetalShader(compiled.Bytecode, compiled.EntryPoint, _layout);
                    var stage = new MetalPassStage(_main, link.Stage, shader, Pass, _layout,
                        $"{_name} {compiled.EntryPoint}");
                    made.Add(stage);
                    Take(stage, shader);
                }
            }
            catch (Exception failure)
            {
                Stages = [.. made];
                Dispose();
                if (failure is not (NotSupportedException or NSErrorException))
                {
                    throw;
                }

                // Known only once translated: applying the pass throws this, and the effect's others run.
                UnsupportedReason = $"{_name}: {failure.Message}";
                return;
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

            if (state.Vertices != null)
            {
                CheckBuffers(state.Vertices.Types.Length);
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
        _vertex = null;
        _pixel = null;
        Compute = null;
    }

    private void Take(MetalPassStage stage, MetalShader shader)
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
                _outputs = shader.OutputCount;
                break;
            default:
                GroupSize = shader.GroupSize;
                using (var descriptor = new ComputePipelineDescriptor { ComputeFunctionDescriptor = stage.Function })
                {
                    descriptor.Label = _name;
                    descriptor.RequiredThreadsPerThreadgroup = GroupSize;
                    Compute = _main.Compiler.NewComputePipelineState(descriptor, null);
                }

                break;
        }
    }

    /// <summary>Throws where the vertex shader's own buffers reach the numbers of the vertex buffers.</summary>
    private void CheckBuffers(int vertexBuffers)
    {
        var lowest = MetalVertexLayout.GetBufferIndex(vertexBuffers - 1);
        if (Array.Exists(_vertex.Bindings, binding => binding.Kind == BindingType.Buffer && binding.Index >= lowest))
        {
            throw new NotSupportedException(
                $"{_name}: its buffers and those of the vertices are more than the {MetalArguments.BufferCount} Metal takes.");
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
            if (shader.Bytecode == null)
            {
                return $"{_name} was compiled without SPIR-V: add Spirv to AdamantiumShaderTargets.";
            }

            var unplaced = shader.ResourceParameters.Find(declared =>
                !Pass.Resources.Exists(resource => resource.Name == declared.Name));
            if (unplaced != null)
            {
                return $"{_name}: the Metal back end binds no {unplaced.Type}, as {unplaced.Name} is.";
            }
        }

        var reason = _layout.FindUnsupported();
        return reason == null ? null : $"{_name}: {reason}.";
    }
}
