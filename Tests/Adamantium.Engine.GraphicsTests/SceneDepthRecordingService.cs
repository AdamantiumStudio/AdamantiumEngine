extern alias engine;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A service drawing into the scene's light that draws nothing and notes the depth each drawing hands it.
/// </summary>
internal sealed class SceneDepthRecordingService(EntityWorld world) : EntityService(world), ISceneLightDrawing
{
    /// <summary>The depth handed to each drawing, in order; null where none was.</summary>
    public List<ITexture> Handed { get; } = [];

    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public void PrepareSceneLight(IGraphicsDevice device, Scene scene)
    {
    }

    public int DrawInSceneLight(IGraphicsDevice device, Camera camera, Scene scene, ITexture sceneDepth)
    {
        Handed.Add(sceneDepth);
        return 0;
    }
}
