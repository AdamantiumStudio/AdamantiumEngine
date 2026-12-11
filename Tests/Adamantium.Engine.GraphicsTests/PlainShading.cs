using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A surface of one color, unlit: the technique of <c>EffectsData/SceneShading.fx</c>.</summary>
internal sealed class PlainShading(Vector4F color) : MaterialShading
{
    /// <summary>How many copies were uploaded.</summary>
    public int Uploads { get; private set; }

    /// <summary>Whether a copy cannot be uploaded.</summary>
    public bool Fails { get; init; }

    public override string Technique => "Plain";

    public override ulong Upload(IGraphicsDevice device, Entity entity)
    {
        if (Fails)
            throw new InvalidOperationException("told to fail");

        Uploads++;
        return device.UploadFrameData<Vector4F>([color]);
    }
}
