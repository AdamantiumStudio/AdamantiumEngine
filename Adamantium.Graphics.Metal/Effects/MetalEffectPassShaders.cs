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
    private MetalPassStage _task;
    private MetalPassStage _mesh;
    private MetalPassStage _pixel;
    private MetalPassStage _compute;
    private ComputePipelineState _computePipeline;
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

    /// <summary>Whether the pass computes, not draws.</summary>
    public bool IsComputePass => _compute != null;

    /// <summary>How many threads one group of the compute shader is.</summary>
    public Size GroupSize { get; private set; }

    /// <summary>Whether a mesh shader makes what the pass draws, not a vertex shader.</summary>
    public bool IsMeshPass => _mesh != null;

    /// <summary>Whether a task shader launches the mesh shaders.</summary>
    public bool HasTaskShader => _task != null;

    /// <summary>How many threads one group of the task shader is; one with no task shader.</summary>
    public Size TaskGroupSize { get; private set; } = new() { Width = 1, Height = 1, Depth = 1 };

    /// <summary>How many threads one group of the mesh shader is.</summary>
    public Size MeshGroupSize { get; private set; }

    /// <summary>The most groups of the mesh shader one draw launches; known once a pipeline is made.</summary>
    public ulong MostMeshGroups { get; private set; }

    /// <summary>Whether the mesh shader makes triangles, not lines or points.</summary>
    public bool MeshesAreTriangles { get; private set; }

    /// <summary>Whether a shader before the pixel shader reads textures, which pixels drawn before may have
    /// written.</summary>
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
            made = IsMeshPass ? CreateMeshPipeline(state) : CreateVertexPipeline(state);
            MostMeshGroups = made.MaxTotalThreadgroupsPerMeshGrid;
            _pipelines.Add(state, made);
            return made;
        }
    }

    /// <summary>The pipeline of a pass that computes, made the first time: of a long shader that takes a second.
    /// </summary>
    public ComputePipelineState GetComputePipeline()
    {
        lock (_sync)
        {
            return _computePipeline ??= CreateComputePipeline();
        }
    }

    public void Dispose()
    {
        // A render device being removed has its last frames drawn yet, and Metal keeps no pipeline for them.
        foreach (var pipeline in _pipelines.Values)
        {
            _main.Releases.Add(pipeline);
        }

        if (_computePipeline != null)
        {
            _main.Releases.Add(_computePipeline);
        }

        foreach (var stage in Stages)
        {
            stage.Dispose();
        }

        _pipelines.Clear();
        Stages = [];
        _vertex = null;
        _task = null;
        _mesh = null;
        _pixel = null;
        _compute = null;
        _computePipeline = null;
    }

    private ComputePipelineState CreateComputePipeline()
    {
        using var pool = AutoreleasePool.Create();
        using var descriptor = new ComputePipelineDescriptor { ComputeFunctionDescriptor = _compute.Function };
        descriptor.Label = _name;
        descriptor.RequiredThreadsPerThreadgroup = GroupSize;
        try
        {
            return _main.Compiler.NewComputePipelineState(descriptor, null);
        }
        catch (NSErrorException refusal)
        {
            // Remembered: applying the pass throws it from now on, and it is not compiled again each frame.
            UnsupportedReason = $"{_name}: {refusal.Message}";
            throw new NotSupportedException(UnsupportedReason, refusal);
        }
    }

    private RenderPipelineState CreateVertexPipeline(in MetalPipelineState state)
    {
        using var descriptor = new RenderPipelineDescriptor { VertexFunctionDescriptor = _vertex.Function };
        if (_pixel != null)
        {
            descriptor.FragmentFunctionDescriptor = _pixel.Function;
        }

        descriptor.Label = _name;
        state.Describe(descriptor, _outputs);
        return _main.Compiler.NewRenderPipelineState(descriptor, null);
    }

    private RenderPipelineState CreateMeshPipeline(in MetalPipelineState state)
    {
        using var descriptor = new MeshRenderPipelineDescriptor
        {
            MeshFunctionDescriptor = _mesh.Function, RequiredThreadsPerMeshThreadgroup = MeshGroupSize,
            FragmentFunctionDescriptor = _pixel == null ? _main.StandIns.PixelFunction : _pixel.Function
        };
        if (_task != null)
        {
            descriptor.ObjectFunctionDescriptor = _task.Function;
            descriptor.RequiredThreadsPerObjectThreadgroup = TaskGroupSize;
        }

        descriptor.Label = _name;
        state.Describe(descriptor, _outputs);
        return _main.Compiler.NewRenderPipelineState(descriptor, null);
    }

    private void Take(MetalPassStage stage, MetalShader shader)
    {
        switch (stage.Stage)
        {
            case EffectStage.Vertex:
                _vertex = stage;
                ReadsTexturesInVertices = stage.ReadsTextures;
                break;
            case EffectStage.Task:
                _task = stage;
                TaskGroupSize = shader.GroupSize;
                ReadsTexturesInVertices |= stage.ReadsTextures;
                break;
            case EffectStage.Mesh:
                _mesh = stage;
                MeshGroupSize = shader.GroupSize;
                MeshesAreTriangles = shader.MakesTriangles;
                ReadsTexturesInVertices |= stage.ReadsTextures;
                break;
            case EffectStage.Pixel:
                _pixel = stage;
                _outputs = shader.OutputCount;
                break;
            default:
                _compute = stage;
                GroupSize = shader.GroupSize;
                break;
        }
    }

    /// <summary>Throws where the vertex shader's own buffers reach the numbers of the vertex buffers.</summary>
    private void CheckBuffers(int vertexBuffers)
    {
        var lowest = MetalVertexLayout.GetBufferIndex(vertexBuffers - 1);
        if (Array.Exists(_vertex.Bindings, binding => binding.Index >= lowest &&
                binding.Kind is BindingType.Buffer or BindingType.InstanceAccelerationStructure))
        {
            throw new NotSupportedException(
                $"{_name}: its buffers and those of the vertices are more than the {MetalArguments.BufferCount} Metal takes.");
        }
    }

    private string FindUnsupported()
    {
        foreach (var link in Pass.Stages)
        {
            if (link.Stage is EffectStage.Hull or EffectStage.Domain)
            {
                return $"{_name}: Metal 4 has no tessellation; a mesh shader makes the triangles there.";
            }

            if (link.Stage is not (EffectStage.Vertex or EffectStage.Task or EffectStage.Mesh or EffectStage.Pixel or
                EffectStage.Compute))
            {
                return $"{_name}: the Metal back end runs no {link.Stage} shaders.";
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
