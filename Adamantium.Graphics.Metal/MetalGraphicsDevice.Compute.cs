using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Effects;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

internal sealed partial class MetalGraphicsDevice
{
    private const ulong AsidePageSize = 128 * 1024;

    private const PipelineStages PixelWork = PipelineStages.FragmentShader | PipelineStages.AllGraphics |
                                             PipelineStages.AllCommands;

    private const PipelineStages VertexWork = PipelineStages.DrawIndirect | PipelineStages.VertexInput |
                                              PipelineStages.VertexShader | PipelineStages.IndexInput |
                                              PipelineStages.VertexAttributeInput |
                                              PipelineStages.PreRasterizationShaders | PipelineStages.AllGraphics |
                                              PipelineStages.AllCommands;

    private const MemoryAccess ShaderWrites = MemoryAccess.ShaderWrite | MemoryAccess.ShaderStorageWrite |
                                              MemoryAccess.MemoryWrite;

    private readonly List<(DynamicBufferPool Pages, ulong Number)> _spareAsidePages = [];
    private MetalCommands _aside;
    private DynamicBufferPool _asidePages;
    private ulong _lastAside;

    public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        if (_shaders is not { IsComputePass: true })
        {
            throw new InvalidOperationException("A pass with a compute shader is applied before a dispatch.");
        }

        // First: one that Metal refuses leaves nothing half recorded.
        var pipeline = _shaders.GetComputePipeline();
        if (groupCountX == 0 || groupCountY == 0 || groupCountZ == 0)
        {
            // Nothing to do on Vulkan, an error in Metal.
            return;
        }

        FollowTextureTable();
        var compute = OpenTransfers();
        compute.SetComputePipelineState(pipeline);
        compute.SetArgumentTable(_computeArguments.Table);
        compute.DispatchThreadgroups(new Size { Width = groupCountX, Height = groupCountY, Depth = groupCountZ },
            _shaders.GroupSize);
    }

    public ulong SubmitCompute(Action record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (_aside != null)
        {
            throw new InvalidOperationException("An aside compute is already being recorded.");
        }

        var pages = TakeAsidePages();
        var number = 0ul;
        try
        {
            number = MainDevice.Asides.Run(commands =>
            {
                _aside = commands;
                _asidePages = pages;
                try
                {
                    record();
                }
                finally
                {
                    _aside = null;
                    _asidePages = null;
                }
            });
            _lastAside = number;
            return number;
        }
        finally
        {
            _spareAsidePages.Add((pages, number));
        }
    }

    public bool IsAsideDone(ulong value) => MainDevice.IsLost || MainDevice.Queue.IsDone(value);

    /// <summary>Has the vertices of later renderings wait for pixels, or all of them for what vertex, task and mesh
    /// shaders write, where asked to: all else waits of itself.</summary>
    public void BufferBarrier(IBuffer buffer, PipelineStages srcStage, MemoryAccess srcAccess, PipelineStages dstStage,
        MemoryAccess dstAccess)
    {
        if ((srcStage & PixelWork) != 0 && (dstStage & VertexWork) != 0)
        {
            _verticesAwaitPixels = true;
        }

        if ((srcStage & VertexWork) != 0 && (srcAccess & ShaderWrites) != 0 &&
            (dstStage & (VertexWork | PixelWork)) != 0)
        {
            _drawingAwaitsGeometry = true;
        }
    }

    /// <summary>The encoder that copies, computes and builds what rays are traced through, after what was recorded; the
    /// rendering open is suspended.</summary>
    public ComputeCommandEncoder OpenTransfers()
    {
        if (_aside == null)
        {
            LeaveRenderingForTransfers();
            // This work waits for all drawn before, and each rendering waits for it: no other wait is needed.
            _verticesAwaitPixels = false;
            _drawingAwaitsGeometry = false;
        }

        return Commands.OpenCompute();
    }

    /// <summary>Records what <paramref name="scaler"/> does, after what was recorded; the rendering open is suspended.
    /// </summary>
    public void Denoise(TemporalDenoisedScaler scaler)
    {
        OpenTransfers();
        Commands.Denoise(scaler);
    }

    private DynamicBufferPool TakeAsidePages()
    {
        for (var i = 0; i < _spareAsidePages.Count; i++)
        {
            var (pages, number) = _spareAsidePages[i];
            if (IsAsideDone(number))
            {
                _spareAsidePages.RemoveAt(i);
                pages.Reset();
                return pages;
            }
        }

        return new DynamicBufferPool(this, AsidePageSize);
    }
}
