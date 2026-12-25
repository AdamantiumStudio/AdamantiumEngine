using System.Runtime.Versioning;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu.Effects;

/// <summary>The pipeline of a pass for one drawing state; without a handle while the browser is still making it.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuPassPipeline(WebGpuPipelineState state)
{
    public WebGpuPipelineState State { get; } = state;

    public GpuRenderPipeline Handle { get; set; }
}
