extern alias engine;
using System.IO;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A module that shades its world's scenes by an effect of <c>EffectsData</c>, handing it a tint for a
/// directional light: most of its red, little of its green and blue.</summary>
internal sealed class SceneShadingService(EntityWorld world, string file) : EntityService(world), ISceneShading
{
    /// <summary>How many views were readied.</summary>
    public int Readied { get; private set; }

    public EffectData Effect { get; } = EffectCompiler.CompileFromFile(Path.Combine("EffectsData", file)).EffectData;

    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public ulong Upload(IGraphicsDevice device, Scene scene, Camera camera)
    {
        Readied++;
        return device.UploadFrameData<Vector4F>([new Vector4F(1, 0.2f, 0.2f, 1)]);
    }
}
