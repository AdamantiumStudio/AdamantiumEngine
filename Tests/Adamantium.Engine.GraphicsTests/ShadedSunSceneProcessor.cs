extern alias engine;
using System;
using Adamantium.ECS.Components;
using engine::Adamantium.Engine.EntityServices;
using engine::Adamantium.Engine.Rendering;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A scene's processor that hangs the shade it is given in the way of every directional light.</summary>
internal sealed class ShadedSunSceneProcessor(Func<LightShade> shade) : ForwardPlusRenderingProcessor
{
    protected override LightShade? ShadeOf(Light light, Camera camera) => shade();
}
