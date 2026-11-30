using System;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>The shadow of one directional light over a view: four cascades side by side in one depth map, each a quarter
/// of it - placed round the view's slices, drawn from the light, and read by the lit effects.</summary>
internal sealed class ShadowCascades : IDisposable
{
    public const int Count = 4;

    // How much of a cascade's reach follows the near ones' spacing; the side of a cascade by default and at most.
    private const float Spacing = 0.75f;
    private const int DefaultSide = 1024;
    private const int LargestSide = 4096;

    private readonly IGraphicsDevice device;
    private readonly Matrix4x4F[] views = new Matrix4x4F[Count];
    private readonly Matrix4x4F[] lookups = new Matrix4x4F[Count];
    private readonly BoundingFrustum<float>[] reaches = new BoundingFrustum<float>[Count];
    private readonly float[] ends = new float[Count];
    private readonly float[] texels = new float[Count];
    private readonly IRenderTarget[] noTargets = [];
    private readonly IRenderTarget[] frameTargets = new IRenderTarget[1];
    private IDepthStencilBuffer map;
    private uint side;

    public ShadowCascades(IGraphicsDevice device)
    {
        this.device = device;
    }

    /// <summary>Whether a box, relative to the camera, lies in any cascade's reach - which goes back towards the light, so
    /// what stands out of view between them casts too.</summary>
    public bool Reaches(in BoundingBox<float> box)
    {
        foreach (var reach in reaches)
        {
            if (reach.Contains(box) != ContainmentType.Disjoint)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Places the cascades over the camera's view as far as <paramref name="distance"/>, seen along the
    /// caster's light, each <see cref="Light.ShadowMapResolution"/> texels square. Each is a sphere round its slice of the
    /// view, the near ones short and the far ones long: it stays one size however the camera turns, and its middle moves
    /// by whole texels of the world, so the shadow's edges do not crawl as the camera moves.</summary>
    public void Place(Camera camera, Light caster, float distance)
    {
        EnsureMap(caster.ShadowMapResolution);
        var near = Math.Max(camera.ZNear, 1e-3f);
        var far = Math.Max(Math.Min(camera.ZFar, distance), near * 2);
        var fromView = Matrix4x4F.Invert(camera.ViewMatrix);
        var fromClip = Matrix4x4F.Invert(camera.ProjectionMatrix);
        Span<Vector3F> nearCorners = stackalloc Vector3F[4];
        Span<Vector3F> farCorners = stackalloc Vector3F[4];
        for (var i = 0; i < 4; i++)
        {
            var x = (i & 1) == 0 ? -1f : 1f;
            var y = (i & 2) == 0 ? -1f : 1f;
            nearCorners[i] = Vector3F.TransformCoordinate(new Vector3F(x, y, 0), fromClip);
            farCorners[i] = Vector3F.TransformCoordinate(new Vector3F(x, y, 1), fromClip);
        }

        var direction = caster.Direction;
        var up = MathF.Abs(direction.Y) > 0.99f ? Vector3F.UnitZ : Vector3F.UnitY;
        var toLight = Matrix4x4.CreateLookToLH(Vector3F.Zero, direction, up);
        var eye = camera.WorldPosition.ToVector();
        // The camera along the light's axes, in double: where whole texels of the world fall.
        var eyeAcross = eye.X * toLight.M11 + eye.Y * toLight.M21 + eye.Z * toLight.M31;
        var eyeUp = eye.X * toLight.M12 + eye.Y * toLight.M22 + eye.Z * toLight.M32;
        var start = near;
        Span<Vector3F> slice = stackalloc Vector3F[8];
        for (var cascade = 0; cascade < Count; cascade++)
        {
            var share = (cascade + 1) / (float)Count;
            var end = Spacing * near * MathF.Pow(far / near, share) + (1 - Spacing) * (near + (far - near) * share);
            var middle = Vector3F.Zero;
            for (var i = 0; i < 4; i++)
            {
                slice[i] = Vector3F.TransformCoordinate(AtDepth(nearCorners[i], farCorners[i], start), fromView);
                slice[i + 4] = Vector3F.TransformCoordinate(AtDepth(nearCorners[i], farCorners[i], end), fromView);
            }

            foreach (var corner in slice)
            {
                middle += corner;
            }

            middle /= slice.Length;
            var radius = 0f;
            foreach (var corner in slice)
            {
                radius = Math.Max(radius, Vector3F.Distance(corner, middle));
            }

            radius = MathF.Ceiling(radius * 16f) / 16f;
            var texel = 2f * radius / side;
            var center = Vector3F.TransformCoordinate(middle, toLight);
            var across = (float)(Math.Floor((center.X + eyeAcross) / texel) * texel - eyeAcross);
            var upward = (float)(Math.Floor((center.Y + eyeUp) / texel) * texel - eyeUp);
            // What stands between the light and the slice casts onto it too: the box reaches back towards the light.
            var square = Matrix4x4.CreateOrthoOffCenterLH(across - radius, across + radius, upward - radius,
                upward + radius, center.Z - radius - distance, center.Z + radius);
            views[cascade] = toLight * square;
            reaches[cascade] = new BoundingFrustum<float>(views[cascade]);
            lookups[cascade] = fromView * views[cascade] * QuarterOf(cascade);
            ends[cascade] = end;
            texels[cascade] = texel;
            start = end;
        }
    }

    /// <summary>Tells a lit effect the shadow the light at <paramref name="light"/> in its list casts, or none for a
    /// negative one.</summary>
    public void SetParameters(Effect target, int light)
    {
        var parameters = target.Parameters;
        var shadowed = light >= 0 && map != null;
        parameters["ShadowMap"].SetValue(shadowed
            ? device.MainDevice.DescriptorManager.TextureIndex(map)
            : MeshInstance.NoMap);
        parameters["ShadowLight"].SetValue(shadowed ? (uint)light : MeshInstance.NoMap);
        if (!shadowed)
        {
            return;
        }

        parameters["ShadowCascades"].SetValue(lookups);
        parameters["ShadowSplits"].SetValue(new Vector4F(ends[0], ends[1], ends[2], ends[3]));
        parameters["ShadowTexels"].SetValue(new Vector4F(texels[0], texels[1], texels[2], texels[3]));
        parameters["ShadowStep"].SetValue(1f / map.Width);
    }

    /// <summary>The depth from the light into each cascade's quarter of the map, beside the frame, by
    /// <paramref name="drawCasters"/> given each cascade's view; the map left to be read and the frame as it was.</summary>
    public void Draw(Action<Matrix4x4F> drawCasters, Viewport viewport, Rect2D scissor)
    {
        var frame = device.CurrentRenderTarget;
        var depth = device.CurrentDepthStencilBuffer;
        var samples = device.MSAALevel;
        var biased = device.DepthBiasEnabled;
        var constantBias = device.DepthBiasConstantFactor;
        var slopeBias = device.DepthBiasSlopeFactor;
        device.SuspendRendering();
        try
        {
            device.KeepDepthForNextPass();
            device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, map, AccessFlagBits2.ShaderReadBit,
                AccessFlagBits2.DepthStencilAttachmentWriteBit, ImageLayout.Undefined,
                ImageLayout.DepthStencilAttachmentOptimal, PipelineStageFlagBits2.FragmentShaderBit,
                PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit);
            device.SetRenderTargets(noTargets);
            device.SetDepthBuffer(map);
            device.MSAALevel = MSAALevel.None;
            // Pushed back a little, more where a surface slopes away from the light, so it does not shadow itself.
            device.DepthBiasEnabled = true;
            device.DepthBiasConstantFactor = 1.25f;
            device.DepthBiasSlopeFactor = 1.75f;
            device.BeginRendering(device.CurrentCommandBuffer);
            try
            {
                for (var cascade = 0; cascade < Count; cascade++)
                {
                    var x = (int)side * (cascade & 1);
                    var y = (int)side * (cascade >> 1);
                    device.SetViewports(new Viewport { X = x, Y = y, Width = side, Height = side, MinDepth = 0, MaxDepth = 1 });
                    device.SetScissors(new Rect2D
                    {
                        Offset = new Offset2D { X = x, Y = y }, Extent = new Extent2D { Width = side, Height = side }
                    });
                    drawCasters(views[cascade]);
                }
            }
            finally
            {
                device.SuspendRendering();
                device.InsertImageMemoryBarrier(device.CurrentCommandBuffer, map,
                    AccessFlagBits2.DepthStencilAttachmentWriteBit, AccessFlagBits2.ShaderReadBit,
                    ImageLayout.DepthStencilAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
                    PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit,
                    PipelineStageFlagBits2.FragmentShaderBit);
            }
        }
        finally
        {
            device.DepthBiasEnabled = biased;
            device.DepthBiasConstantFactor = constantBias;
            device.DepthBiasSlopeFactor = slopeBias;
            device.MSAALevel = samples;
            device.SetDepthBuffer(depth);
            frameTargets[0] = frame;
            device.SetRenderTargets(frameTargets);
            device.SetViewports(viewport);
            device.SetScissors(scissor);
            device.ResumeRendering();
        }
    }

    /// <summary>Lets go of the map once the frames in flight are done with it.</summary>
    public void Dispose()
    {
        ReleaseMap();
    }

    // A map of four cascades, each the light's resolution square: made anew when that changes.
    private void EnsureMap(int resolution)
    {
        var wanted = (uint)(resolution > 0 ? Math.Clamp(resolution, 256, LargestSide) : DefaultSide);
        if (map is { IsDisposed: false } && side == wanted)
        {
            return;
        }

        ReleaseMap();
        side = wanted;
        map = device.CreateReadableDepthBuffer(side * 2, side * 2, DepthFormat.Depth32, "Shadow map");
    }

    private void ReleaseMap()
    {
        if (map is IDisposable disposable && !map.IsDisposed)
        {
            map.GraphicsDevice.AddToDeferDisposeQueue(disposable);
        }

        map = null;
    }

    // Where along the view's ray through two corners its depth is the given one.
    private static Vector3F AtDepth(Vector3F nearCorner, Vector3F farCorner, float depth)
    {
        return Vector3F.Lerp(nearCorner, farCorner, (depth - nearCorner.Z) / (farCorner.Z - nearCorner.Z));
    }

    // From a cascade's clip space to its quarter of the map: the first two across the top, the last two below.
    private static Matrix4x4F QuarterOf(int cascade)
    {
        var quarter = Matrix4x4F.Identity;
        quarter.M11 = 0.25f;
        quarter.M22 = 0.25f;
        quarter.M41 = 0.25f + 0.5f * (cascade & 1);
        quarter.M42 = 0.25f + 0.5f * (cascade >> 1);
        return quarter;
    }
}
