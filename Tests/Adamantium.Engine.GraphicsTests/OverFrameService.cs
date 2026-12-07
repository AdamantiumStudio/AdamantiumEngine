extern alias engine;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A service that draws nothing over the frame while it says it draws (<see cref="Draws"/>), noting each frame
/// it was handed and each device it let go of.</summary>
internal sealed class OverFrameService : EntityService, IOverFrameDrawing
{
    public OverFrameService(EntityWorld world) : base(world)
    {
    }

    public bool Draws { get; set; }

    public List<ITexture> Frames { get; } = [];

    public List<Camera> Cameras { get; } = [];

    public List<IGraphicsDevice> Released { get; } = [];

    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public bool DrawsOver(Camera camera) => Draws;

    public void DrawOverFrame(IGraphicsDevice device, Camera camera, ITexture frame)
    {
        Frames.Add(frame);
        Cameras.Add(camera);
    }

    public void ReleaseDevice(IGraphicsDevice device) => Released.Add(device);
}
