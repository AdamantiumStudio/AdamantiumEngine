using System;

namespace Adamantium.Graphics.Core;

/// <summary>Stages of the card's work a barrier waits on or holds back; values match VkPipelineStageFlagBits2.</summary>
[Flags]
public enum PipelineStages : ulong
{
    None = 0,
    TopOfPipe = 1,
    DrawIndirect = 2,
    VertexInput = 4,
    VertexShader = 8,
    TessellationControlShader = 16,
    TessellationEvaluationShader = 32,
    GeometryShader = 64,
    FragmentShader = 128,
    EarlyFragmentTests = 256,
    LateFragmentTests = 512,
    ColorTargetOutput = 1024,
    ComputeShader = 2048,
    AllTransfer = 4096,
    BottomOfPipe = 8192,
    Host = 16384,
    AllGraphics = 32768,
    AllCommands = 65536,
    Copy = 4294967296,
    Resolve = 8589934592,
    Blit = 17179869184,
    Clear = 34359738368,
    IndexInput = 68719476736,
    VertexAttributeInput = 137438953472,
    PreRasterizationShaders = 274877906944
}
