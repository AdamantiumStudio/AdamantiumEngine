using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A main device with no graphics card behind it: only what <see cref="MainGraphicsDevice"/> does itself.
/// </summary>
internal sealed class CardlessMainDevice() : MainGraphicsDevice(new GraphicsSettings())
{
    public override GraphicsAdapter GraphicsAdapter => null;

    public override IGraphicsDevice ResourceLoaderDevice => null;

    public override IDescriptorManager DescriptorManager => null;

    public override IEffectPassShaderCache EffectPassShaders => null;

    public override ulong MemoryBlockBytes => 0;

    public override long ImageBytes => 0;

    public override long StagingBytes => 0;

    /// <summary>A render device whose members answer as <paramref name="answer"/> says; null is the default.</summary>
    public IGraphicsDevice Add(Func<string, object> answer)
    {
        var device = StandInDevice.Make(answer);
        Register(device);
        return device;
    }

    public override IGraphicsDevice CreateRenderDevice() => Add(_ => null);

    public override void WaitIdle()
    {
    }

    public override void ReportLost() => ReportLost(() => "");

    protected override void Dispose(bool disposeManaged)
    {
    }
}
