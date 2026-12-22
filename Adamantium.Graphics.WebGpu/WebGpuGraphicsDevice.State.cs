using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    public PrimitiveType PrimitiveTopology { get; set; }

    public IEffectPass CurrentEffectPass { get; set; }

    public GraphicsPresenter Presenter { get; set; }

    public Color ClearColor { get; set; }

    public bool RasterizerDiscardEnabled { get; set; }

    public BlendEquation ColorBlendEquation { get; set; } = new(BlendingFactor.Zero, BlendingFactor.Zero,
        BlendingOperation.Add, BlendingFactor.Zero, BlendingFactor.Zero, BlendingOperation.Add);

    public BlendEquation[] TargetBlendEquations { get; set; }

    public bool ColorBlendEnabled { get; set; } = true;

    public ColorWriteMask ColorComponentFlags { get; set; } = ColorWriteMask.All;

    public bool LogicOperationsEnabled { get; set; }

    public LogicOperation LogicOperation { get; set; }

    public bool PrimitiveRestartEnable { get; set; }

    public MSAALevel MSAALevel { get; set; } = MSAALevel.None;

    public uint[] SampleMask { get; set; }

    public bool AlphaToCoverageEnable { get; set; }

    public FillMode PolygonMode { get; set; }

    public CullMode CullMode { get; set; } = CullMode.None;

    public WindingOrder FrontFace { get; set; } = WindingOrder.Clockwise;

    public bool IsWireFrame { get; set; }

    public float LineWidth { get; set; } = 1.0f;

    public uint PatchControlPoints { get; set; }

    public TessellationOrigin TessellationDomainOrigin { get; set; } = TessellationOrigin.UpperLeft;

    public bool DepthTestEnabled { get; set; } = true;

    public bool DepthWriteEnable { get; set; } = true;

    public CompareFunction DepthCompareFunction { get; set; } = CompareFunction.GreaterOrEqual;

    public bool DepthBoundsTestEnabled { get; set; }

    public bool DepthBiasEnabled { get; set; }

    public float DepthBiasConstantFactor { get; set; }

    public float DepthBiasSlopeFactor { get; set; }

    public float DepthBiasClamp { get; set; }

    public bool DepthClampEnable { get; set; }

    public bool StencilTestEnabled { get; set; }

    public CompareFunction StencilCompareOp { get; set; } = CompareFunction.Always;

    public StencilOperation StencilPassOp { get; set; } = StencilOperation.Unchanged;

    public uint StencilReference { get; set; }

    public uint StencilWriteMask { get; set; } = 0xFF;
}
