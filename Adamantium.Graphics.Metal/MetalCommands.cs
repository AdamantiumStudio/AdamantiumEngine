using System;
using System.Threading;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>One recording of work for the card, taken again once the card has done it.</summary>
internal sealed class MetalCommands : IDisposable
{
    /// <summary>The stages before pixels.</summary>
    public const Stages Geometry = Stages.Vertex | Stages.Object | Stages.Mesh;

    /// <summary>The stages of a rendering.</summary>
    public const Stages Drawing = Geometry | Stages.Fragment;

    private const Stages Computing = Stages.Dispatch | Stages.Blit | Stages.AccelerationStructure;

    // What was written is seen through every view of its memory: a depth buffer is resolved into as itself and read
    // through a view of its depth, and without the alias a frame now and then read the depth of the one before.
    public const VisibilityOptions Seen = VisibilityOptions.Device | VisibilityOptions.ResourceAlias;

    private readonly MetalQueue _queue;
    private readonly CommandAllocator _allocator;
    private readonly CommandBuffer _commands;
    private readonly CommitOptions _options = new();
    private readonly Action<CommitFeedback> _heedFeedback;
    private RenderCommandEncoder _rendering;
    private ComputeCommandEncoder _compute;
    private ComputePipelineState _computePipeline;
    private bool _isOpen;
    private double _gpuMilliseconds;

    public MetalCommands(Device device, MetalQueue queue)
    {
        _queue = queue;
        _allocator = device.NewCommandAllocator();
        _commands = device.NewCommandBuffer();
        _heedFeedback = HeedFeedback;
    }

    /// <summary>The number the queue gave its last commit, 0 before one.</summary>
    public ulong Number { get; private set; }

    public bool IsDone => _queue.IsDone(Number);

    /// <summary>How long the card worked on the last commit it has done.</summary>
    public double GpuMilliseconds => Volatile.Read(ref _gpuMilliseconds);

    /// <summary>Begins a recording; the card has done the one before.</summary>
    public void Begin()
    {
        _allocator.Reset();
        _commands.BeginCommandBuffer(_allocator);
        _isOpen = true;
    }

    /// <summary>An encoder drawing into the targets of <paramref name="pass"/>, after all recorded before.</summary>
    public RenderCommandEncoder OpenRendering(RenderPassDescriptor pass)
    {
        CloseEncoder();
        using var pool = AutoreleasePool.Create();
        _rendering = _commands.RenderCommandEncoder(pass);
        _rendering.Retain();

        // Metal 4 orders nothing itself. Targets are read by pixel shaders alone, so corners need not wait for them.
        _rendering.BarrierAfterQueueStages(Computing, Drawing, Seen);
        _rendering.BarrierAfterQueueStages(Stages.Fragment, Stages.Fragment, Seen);
        return _rendering;
    }

    /// <summary>The encoder that copies and computes; what it is given next waits for all recorded before.</summary>
    public ComputeCommandEncoder OpenCompute()
    {
        if (_compute != null)
        {
            _compute.BarrierAfterEncoderStages(Computing, Computing, Seen);
            return _compute;
        }

        CloseEncoder();
        using var pool = AutoreleasePool.Create();
        _compute = _commands.ComputeCommandEncoder();
        _compute.Retain();
        _compute.BarrierAfterQueueStages(Computing | Drawing, Computing, Seen);
        return _compute;
    }

    /// <summary>Has the open encoder that computes run <paramref name="pipeline"/>, unless it does already.</summary>
    public void SetComputePipeline(ComputePipelineState pipeline)
    {
        if (!ReferenceEquals(_computePipeline, pipeline))
        {
            _compute.SetComputePipelineState(pipeline);
            _computePipeline = pipeline;
        }
    }

    /// <summary>Records what <paramref name="scaler"/> does, after all recorded before; what is recorded next waits for
    /// it as for any other work.</summary>
    public void Denoise(TemporalDenoisedScaler scaler)
    {
        // It opens encoders of its own, which wait for nothing: the wait is asked for from this side.
        OpenCompute().BarrierAfterStages(Computing | Drawing, Computing | Drawing, Seen);
        CloseEncoder();
        using var pool = AutoreleasePool.Create();
        scaler.EncodeToCommandBuffer(_commands);
    }

    /// <summary>Ends the encoder open, if one is.</summary>
    public void CloseEncoder()
    {
        _rendering?.EndEncoding();
        _rendering?.Dispose();
        _rendering = null;
        _compute?.EndEncoding();
        _compute?.Dispose();
        _compute = null;
        _computePipeline = null;
    }

    /// <summary>Gives what was recorded to the card, and the number it is known by.</summary>
    public ulong Commit()
    {
        End();
        // For this commit alone: Metal calls a handler once, though the options are reused.
        _options.AddFeedbackHandler(_heedFeedback);
        Number = _queue.Commit(_commands, _options);
        return Number;
    }

    /// <summary>Throws away what was recorded and not committed.</summary>
    public void Abandon()
    {
        if (_isOpen)
        {
            End();
        }
    }

    public void Dispose()
    {
        // An allocator let go of leaves its device to a pool, once for each piece of its memory.
        using var pool = AutoreleasePool.Create();
        Abandon();
        _options.Dispose();
        _commands.Dispose();
        _allocator.Dispose();
    }

    // On a thread of Metal's, once the card has done a commit or failed at it.
    private void HeedFeedback(CommitFeedback feedback)
    {
        Volatile.Write(ref _gpuMilliseconds, (feedback.GPUEndTime - feedback.GPUStartTime) * 1000);
        if (feedback.Error is { } error)
        {
            _queue.ReportFailure(error.Description);
        }
    }

    private void End()
    {
        CloseEncoder();
        _commands.EndCommandBuffer();
        _isOpen = false;
    }
}
