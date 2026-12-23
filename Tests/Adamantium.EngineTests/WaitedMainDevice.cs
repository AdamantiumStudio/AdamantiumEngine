using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.EngineTests;

/// <summary>A main device with no graphics card behind it, that tells when it is waited for.</summary>
internal sealed class WaitedMainDevice(Action onWait) : MainGraphicsDevice(new GraphicsSettings())
{
    public override GraphicsAdapter GraphicsAdapter => null;

    public override IGraphicsDevice ResourceLoaderDevice => null;

    public override IDescriptorManager DescriptorManager => null;

    public override IEffectPassShaderCache EffectPassShaders => null;

    public override ulong MemoryBlockBytes => 0;

    public override long ImageBytes => 0;

    public override long StagingBytes => 0;

    public override IGraphicsDevice CreateRenderDevice() => null;

    public override void WaitIdle() => onWait();

    public override void ReportLost() => ReportLost(() => "");

    protected override void Dispose(bool disposeManaged)
    {
    }
}
