using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Rendering;
using Adamantium.Engine.Tools;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Imaging;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

/// <summary>
/// Draws the <see cref="ToolsProcessor"/>s of a <see cref="ToolsService"/> into one output's frame, after its scene: in
/// the scene, in front of what it drew, and on the screen. What they draw under the scene - the ground grid - goes first
/// in the frame, through a <see cref="ToolsUnderlayProcessor"/> it attaches beside itself; what goes over everything -
/// the orientation cube, a dragged selection frame - last, through a <see cref="ToolsTopProcessor"/>.
/// </summary>
public class ToolsOverlayProcessor : RenderingProcessor
{
    private static readonly Mesh RingSquare = new Mesh(PrimitiveType.TriangleList)
        .SetPoints(new[] { new Vector3<double>(-1, -1, 0), new Vector3<double>(1, -1, 0), new Vector3<double>(-1, 1, 0), new Vector3<double>(1, 1, 0) })
        .SetIndices(new[] { 0, 1, 2, 2, 1, 3 });

    private readonly ToolsService tools;
    private readonly List<Part> parts = [];
    private GizmoInstance[] instances = [];
    private readonly Dictionary<Mesh, Ribbon> ribbons = [];
    private readonly Vector4F[] gridPhases = new Vector4F[GroundGrid.Levels / 2];
    private Matrix4x4F[] palette = [];
    private Skeleton paletteSkeleton;
    private Matrix4x4<double> paletteMesh;
    private bool[] drawn = [];
    // What an outline is drawn round, white, beside the frame; the frame's size and samples.
    private readonly IRenderTarget[] outlineMask = new IRenderTarget[1];
    // Whether the parts are being added to an outline one entity at a time, not what an earlier drawing left.
    private bool addingToOutline;
    private BasicEffect effect;
    private GridEffect gridEffect;
    private OutlineEffect outlineEffect;
    private MeshGeometryCache geometry;
    private ToolsUnderlayProcessor underlay;
    private ToolsTopProcessor top;
    private RenderingService attachedTo;

    private static readonly Action<ToolsProcessor, ToolsOverlayProcessor> Under = static (tool, on) => tool.DrawUnderlay(on);
    private static readonly Action<ToolsProcessor, ToolsOverlayProcessor> Over = static (tool, on) => tool.DrawOverlay(on);
    private static readonly Action<ToolsProcessor, ToolsOverlayProcessor> OnTop = static (tool, on) => tool.DrawOnTop(on);

    public ToolsOverlayProcessor(ToolsService tools)
    {
        this.tools = tools;
    }

    public override int Order => 100;

    /// <summary>The camera the frame is drawn with.</summary>
    public Camera Camera => ActiveCamera;

    /// <summary>How wide lines are drawn, in points: pixels at 100% scale, always a whole number of pixels on screen.</summary>
    public float LineWidth { get; set; } = 2;

    private float LinePixels => MathF.Max(1, MathF.Round(LineWidth * ActiveCamera.PixelsPerPoint));

    protected override void CreateDeviceResources()
    {
        ReleaseDeviceResources();
        effect = new BasicEffect(GraphicsDevice);
        gridEffect = new GridEffect(GraphicsDevice);
        outlineEffect = new OutlineEffect(GraphicsDevice);
        geometry = new MeshGeometryCache(GraphicsDevice);
        base.CreateDeviceResources();
    }

    protected override void ReleaseDeviceResources()
    {
        ReleaseOutlineMask();
        geometry?.Dispose();
        outlineEffect?.Dispose();
        gridEffect?.Dispose();
        effect?.Dispose();
        geometry = null;
        outlineEffect = null;
        gridEffect = null;
        effect = null;
        base.ReleaseDeviceResources();
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        attachedTo = AssociatedService;
        underlay = new ToolsUnderlayProcessor(this);
        top = new ToolsTopProcessor(this);
        attachedTo.AttachProcessor(underlay);
        attachedTo.AttachProcessor(top);
    }

    protected override void OnDetached()
    {
        attachedTo?.DetachProcessor(underlay);
        attachedTo?.DetachProcessor(top);
        underlay = null;
        top = null;
        attachedTo = null;
        ReleaseDeviceResources();
        base.OnDetached();
    }

    public override void Draw(AppTime appTime)
    {
        geometry?.ReleaseUnused();
        DrawTools(Over);
    }

    /// <summary>Lets the tools draw under the scene, before it: its <see cref="ToolsUnderlayProcessor"/> calls it. Nothing
    /// while the overlay is off.</summary>
    internal void DrawUnderlays()
    {
        if (IsEnabled)
        {
            DrawTools(Under);
        }
    }

    /// <summary>Lets the tools draw over everything in the frame: its <see cref="ToolsTopProcessor"/> calls it. Nothing
    /// while the overlay is off.</summary>
    internal void DrawOnTop()
    {
        if (IsEnabled)
        {
            DrawTools(OnTop);
        }
    }

    private void DrawTools(Action<ToolsProcessor, ToolsOverlayProcessor> draw)
    {
        ActiveCamera = Window.Camera;
        if (ActiveCamera == null)
        {
            return;
        }

        paletteSkeleton = null;
        var processors = tools.Processors;
        for (int i = 0; i < processors.Count; i++)
        {
            if (!processors[i].IsEnabled || processors[i] is not ToolsProcessor processor)
                continue;

            draw(processor, this);
        }
    }

    public override void EndDraw()
    {
    }

    /// <summary>Draws an entity and what is under it in the scene, in front of everything the scene drew.</summary>
    public void DrawInScene(Entity root)
    {
        Collect(root);
        effect.View.SetValue(ActiveCamera.ViewMatrix);
        DrawParts(ActiveCamera.ViewProjectionMatrix, true, Look.Shaded);
    }

    /// <summary>Draws an entity and what is under it in the scene as a see-through ghost of one tint, hidden where the
    /// scene stands in front of it; the tint's alpha is how much of it shows.</summary>
    public void DrawGhost(Entity root, Vector4F tint)
    {
        Collect(root);
        for (var i = 0; i < parts.Count; i++)
        {
            parts[i] = parts[i] with { Color = tint };
        }

        effect.View.SetValue(ActiveCamera.ViewMatrix);
        DrawParts(ActiveCamera.ViewProjectionMatrix, false, Look.Shaded);
    }

    /// <summary>Draws an entity and what is under it in the scene in its flat colors, in front of everything the scene
    /// drew: for pictograms, which have no form to shade.</summary>
    public void DrawFlatInScene(Entity root)
    {
        Collect(root);
        DrawParts(ActiveCamera.ViewProjectionMatrix, true, Look.Flat);
    }

    /// <summary>Draws an entity in its colors, unlit, by its meshes' own depth test and write: from an underlay, under
    /// everything the scene draws after, as the ground grid's lines.</summary>
    public void DrawFlatUnderScene(Entity root)
    {
        Collect(root);
        // Under the scene, in the color space of the target it is drawn into, as the grid's colors.
        var target = GraphicsDevice.CurrentRenderTarget;
        if (target.SupportsLinearColorSpace())
        {
            for (var i = 0; i < parts.Count; i++)
            {
                parts[i] = parts[i] with { Color = UnderScene(target, parts[i].Color) };
            }
        }

        DrawParts(ActiveCamera.ViewProjectionMatrix, false, Look.Flat);
    }

    // A color as it is on the screen, in the space of the target under the scene and however the scene is exposed.
    private Vector4F UnderScene(IRenderTarget target, Vector4F color)
    {
        var there = target.ToTargetColorSpace(color);
        var processors = AssociatedService.Processors;
        for (var i = 0; i < processors.Count; i++)
        {
            if (processors[i] is ForwardPlusRenderingProcessor scene)
            {
                var darker = 1 / scene.ShownBrighter;
                return new Vector4F(there.X * darker, there.Y * darker, there.Z * darker, there.W);
            }
        }

        return there;
    }

    /// <summary>
    /// Draws a ring - a line mesh round a circle, flat in its own space - as the circle itself, in front of everything
    /// the scene drew: each pixel's distance to the true circle, so the edge is even at any turn. The center lands on the
    /// pixel grid and the radius is whole pixels, so a line along it covers whole pixels. With
    /// <paramref name="frontHalf"/> only the half on the eye's side of its center shows, as the rings round a ball do.
    /// </summary>
    public void DrawRing(Entity ring, bool frontHalf)
    {
        var transformation = ring.Transform.GetMetadata(ActiveCamera);
        var mesh = ring.GetComponent<MeshData>()?.Mesh;
        if (!transformation.Enabled || !ring.Visible || mesh == null)
        {
            return;
        }

        var world = transformation.WorldMatrixF;
        var extent = mesh.Bounds.HalfExtent.As<float>();
        var axis = extent.X <= extent.Y && extent.X <= extent.Z ? Vector3F.UnitX
            : extent.Y <= extent.Z ? Vector3F.UnitY
            : Vector3F.UnitZ;
        var inPlane = axis == Vector3F.UnitX ? Vector3F.UnitY : Vector3F.UnitX;
        var pixels = LinePixels;
        var center = ScreenSpace.OnPixelGrid(
            Vector3F.TransformCoordinate(mesh.Bounds.Center.As<float>(), world), ActiveCamera, pixels % 2 == 0 ? 0 : 0.5f);
        var unitsPerPixel = ScreenSpace.UnitsPerPixel(ActiveCamera, ActiveCamera.WorldPosition + center);
        var normal = Vector3F.Normalize(Vector3F.TransformNormal(axis, world));
        var radius = Math.Max(extent.X, Math.Max(extent.Y, extent.Z)) * Vector3F.TransformNormal(inPlane, world).Length();
        radius = MathF.Round(radius / unitsPerPixel) * unitsPerPixel;

        var near = Math.Min(radius / center.Length(), 0.9f);
        var reach = radius / MathF.Sqrt(1 - near * near) + (pixels + 4) * unitsPerPixel;
        var placement = Matrix4x4.CreateScale<float>(reach)
                        * Matrix4x4.CreateFromQuaternion<float>(ScreenSpace.Facing(ActiveCamera))
                        * Matrix4x4.CreateTranslation<float>(center);
        effect.ViewProjection.SetValue(ActiveCamera.ViewProjectionMatrix);
        effect.LineWidth.SetValue(pixels);
        effect.Ring.SetValue(new Vector4F(normal, radius));
        effect.FrontHalfOnly.SetValue(frontHalf ? 1u : 0u);
        UploadInstances([new GizmoInstance(placement, ColorOf(ring, transformation))]);
        effect.BasicSdfRingInstancedPass.Apply();

        var blend = GraphicsDevice.ColorBlendEquation;
        GraphicsDevice.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        geometry.GetOrCreate(RingSquare, typeof(MeshVertex))
            .Draw(GraphicsDevice, new RenderState(false, CullMode.None, false, false, null), 1);
        GraphicsDevice.ColorBlendEquation = blend;
    }

    /// <summary>Draws the ground grid's cells, axes and floor: from an underlay, the scene drawn after covers it. With its
    /// floor, it leaves its depth - a little behind the ground, so lines in the plane still show - and what the scene has
    /// below the ground stays hidden.</summary>
    public void DrawGrid(GroundGrid grid)
    {
        var layout = grid.LayoutFor(ActiveCamera);
        var pointPixels = ActiveCamera.PixelsPerPoint;
        grid.PhasesFor(ActiveCamera, gridPhases);

        gridEffect.Placement.SetValue(layout.Placement);
        gridEffect.ViewProjection.SetValue(ActiveCamera.ViewProjectionMatrix);
        gridEffect.Phases.SetValue(gridPhases);
        gridEffect.Layout.SetValue(new Vector4F(layout.Cell, layout.Reach, layout.Center.X, layout.Center.Y));
        gridEffect.Lines.SetValue(new Vector4F(layout.Axes, MathF.Max(1, MathF.Round(grid.LineWidth * pointPixels)),
            grid.ShownCellPointsOrDefault * pointPixels));
        // Under the scene, in the color space of the target it is drawn into.
        var target = GraphicsDevice.CurrentRenderTarget;
        gridEffect.MinorColor.SetValue(UnderScene(target, grid.MinorColor));
        gridEffect.MajorColor.SetValue(UnderScene(target, grid.MajorColor));
        gridEffect.AxisXColor.SetValue(UnderScene(target, grid.AxisXColor));
        gridEffect.AxisZColor.SetValue(UnderScene(target, grid.AxisZColor));
        gridEffect.FloorColor.SetValue(UnderScene(target, grid.ShowsFloor ? grid.FloorColor : Vector4F.Zero));
        gridEffect.GridGroundPass.Apply();

        // Clamped, not clipped, at the far plane: with the eye far off the ground runs on past it, drawn at the farthest
        // depth, behind everything. Without the feature the grid ends at the far plane. The shader writes the floor's depth
        // itself, pushed back from the ground, so no depth bias is set.
        var blend = GraphicsDevice.ColorBlendEquation;
        var clamp = GraphicsDevice.DepthClampEnable;
        GraphicsDevice.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        GraphicsDevice.DepthClampEnable = GraphicsDevice.MainDevice.IsDepthClampEnabled;
        try
        {
            var state = new RenderState(false, CullMode.None, true, grid.ShowsFloor, null);
            geometry.GetOrCreate(RingSquare, typeof(MeshVertex)).Draw(GraphicsDevice, state, 1);
        }
        finally
        {
            GraphicsDevice.ColorBlendEquation = blend;
            GraphicsDevice.DepthClampEnable = clamp;
        }
    }

    /// <summary>Draws an entity laid out in the output's pixels.</summary>
    public void DrawOnScreen(Entity root)
    {
        Collect(root);
        effect.View.SetValue(Matrix4x4F.Identity);
        DrawParts(ActiveCamera.UiProjection, false, Look.Shaded);
    }

    /// <summary>
    /// Outlines an entity of the scene and what is under it: a band <paramref name="points"/> wide round their joint
    /// silhouette, in front of everything the scene drew. One the scene has not placed for this camera yet - added this
    /// frame - is outlined from the next.
    /// </summary>
    public void DrawOutline(Entity root, Vector4F color, float points)
    {
        parts.Clear();
        if (IsPlaced(root))
        {
            CollectInto(root, seenOnly: true);
        }

        DrawCollectedOutline(color, points);
    }

    /// <summary>
    /// Outlines several entities of the scene and what is under each: a band <paramref name="points"/> wide round their
    /// joint silhouette, in front of everything the scene drew. Those the scene has not placed for this camera yet are
    /// outlined from the next frame.
    /// </summary>
    public void DrawOutline(IReadOnlyList<Entity> roots, Vector4F color, float points)
    {
        parts.Clear();
        for (int i = 0; i < roots.Count; i++)
        {
            if (IsPlaced(roots[i]))
            {
                CollectInto(roots[i], seenOnly: true);
            }
        }

        DrawCollectedOutline(color, points);
    }

    /// <summary>
    /// Outlines an entity alone, without what is under it - an icon without its rays: a band <paramref name="points"/>
    /// wide round its silhouette, in front of everything the scene drew.
    /// </summary>
    public void DrawOutlineAlone(Entity entity, Vector4F color, float points)
    {
        parts.Clear();
        CollectInto(entity, descend: false, seenOnly: true);
        DrawCollectedOutline(color, points);
    }

    /// <summary>
    /// Adds an entity's own meshes, without what is under it, to the outline <see cref="DrawAddedOutline"/> draws next.
    /// One the scene has not placed for this camera yet - added this frame - is outlined from the next.
    /// </summary>
    public void AddToOutline(Entity entity)
    {
        if (!addingToOutline)
        {
            parts.Clear();
            addingToOutline = true;
        }

        if (IsPlaced(entity))
        {
            CollectInto(entity, descend: false, seenOnly: true);
        }
    }

    /// <summary>
    /// Outlines what <see cref="AddToOutline"/> added since the last outline: a band <paramref name="points"/> wide round
    /// its joint silhouette, in front of everything the scene drew. Nothing added, nothing is drawn.
    /// </summary>
    public void DrawAddedOutline(Vector4F color, float points)
    {
        if (addingToOutline)
        {
            DrawCollectedOutline(color, points);
        }

        parts.Clear();
        addingToOutline = false;
    }

    private void DrawCollectedOutline(Vector4F color, float points)
    {
        if (parts.Count == 0)
        {
            return;
        }

        for (int i = 0; i < parts.Count; i++)
        {
            parts[i] = parts[i] with { Color = Vector4F.One };
        }

        // Its meshes once, however heavy, into a mask beside the frame; the band is found from it pixel by pixel.
        var device = GraphicsDevice;
        EnsureOutlineMask(device.CurrentRenderTarget, device.MSAALevel);
        LeaveFrameFor(outlineMask);
        try
        {
            DrawParts(ActiveCamera.ViewProjectionMatrix, true, Look.Mask);
        }
        finally
        {
            device.SuspendRendering();
            device.TransitionToShaderRead(outlineMask[0]);
            ReturnToFrame();
        }

        var mask = outlineMask[0];
        var pixels = points * ActiveCamera.PixelsPerPoint;
        outlineEffect.Mask.SetValue(device.MainDevice.DescriptorManager.TextureIndex(mask.ResolveTexture));
        outlineEffect.EdgeSampler.SetResource(SamplerStates.LinearClampToEdge);
        outlineEffect.Reach.SetValue(new Vector4F(1f / mask.Width, 1f / mask.Height, pixels / mask.Width, pixels / mask.Height));
        outlineEffect.BandColor.SetValue(color);
        DrawOverTarget(outlineEffect.OutlineBandPass, ColorBlendEquations.AlphaBlend);
    }

    // The mask the size and samples of the frame, as it shares its depth: made anew when they change.
    private void EnsureOutlineMask(IRenderTarget frame, MSAALevel samples)
    {
        if (outlineMask[0] is { IsDisposed: false } mask && mask.Width == frame.Width && mask.Height == frame.Height
            && mask.MSAALevel == samples)
        {
            return;
        }

        ReleaseOutlineMask();
        outlineMask[0] = GraphicsDevice.CreateRenderTarget(frame.Width, frame.Height, samples, PixelFormat.R8_UNORM,
            TextureUsage.Sampled, TextureLayout.ColorTarget, "Outline mask");
    }

    // By the device that made it, which may no longer be the processor's, once the frames in flight are done with it.
    private void ReleaseOutlineMask()
    {
        if (outlineMask[0] is { IsDisposed: false } mask)
        {
            mask.GraphicsDevice.AddToDeferDisposeQueue(mask);
        }

        outlineMask[0] = null;
    }

    private bool IsPlaced(Entity entity) => entity.Transform.GetMetadata(ActiveCamera).Computed;

    private void Collect(Entity root)
    {
        parts.Clear();
        CollectInto(root);
    }

    // With seenOnly, a mesh the scene's index boxes wholly out of view is left out - what is under it still looked at: an
    // outline is of what the frame shows, and a piece of a planet round its far side or behind the camera adds nothing to
    // it, however many there are under what is selected.
    private void CollectInto(Entity root, bool descend = true, bool seenOnly = false)
    {
        var index = seenOnly ? Scene?.Index : null;
        var eye = index != null ? ActiveCamera.WorldPosition : default;
        root.VisitInDepth(current =>
        {
            if (!current.Visible)
            {
                return false;
            }

            var transformation = current.Transform.GetMetadata(ActiveCamera);
            if (!transformation.Enabled)
            {
                return descend;
            }

            if (index != null && index.TryGetBox(current, out var box) && !ActiveCamera.Sees(box, eye))
            {
                return descend;
            }

            var color = ColorOf(current, transformation);

            foreach (var data in current.GetComponents<MeshData>())
            {
                if (data?.Mesh == null || !data.IsEnabled)
                {
                    continue;
                }

                var topology = data.Mesh.MeshTopology;
                var line = topology == PrimitiveType.LineList || topology == PrimitiveType.LineStrip;
                var skin = data.RenderMode == MeshRenderMode.Skinned ? current.GetComponent<Skin>() : null;
                parts.Add(new Part(data, transformation.WorldMatrixF, color, line || !data.Mesh.IsNormalsPresent, line, skin));
            }

            return descend;
        });
    }

    private static Vector4F ColorOf(Entity current, TransformMetaData transformation)
    {
        var material = current.GetComponent<Material>();
        if (material == null)
        {
            return Colors.White.ToVector4();
        }

        return transformation.IsSelected || current.IsSelected
            ? material.HighlightColor
            : new Vector4F(material.MeshColor, material.Transparency);
    }

    private void DrawParts(Matrix4x4F viewProjection, bool inFront, Look look)
    {
        if (parts.Count == 0)
        {
            return;
        }

        effect.ViewProjection.SetValue(viewProjection);

        if (drawn.Length < parts.Count)
        {
            drawn = new bool[parts.Count];
        }

        Array.Clear(drawn, 0, parts.Count);

        var blend = GraphicsDevice.ColorBlendEquation;
        if (look is Look.Shaded or Look.Flat)
        {
            GraphicsDevice.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        }

        for (var i = 0; i < parts.Count; ++i)
        {
            if (drawn[i])
            {
                continue;
            }

            var head = parts[i];
            var count = 0;

            // A skin bends its mesh with its own palette, so its part is drawn alone.
            for (var j = i; j < parts.Count && (head.Skin == null || count < 1); ++j)
            {
                if (drawn[j] || !ReferenceEquals(parts[j].Data.Mesh, head.Data.Mesh) || parts[j].Skin != head.Skin)
                {
                    continue;
                }

                if (count == instances.Length)
                {
                    Array.Resize(ref instances, Math.Max(count * 2, 1));
                }

                instances[count] = new GizmoInstance(parts[j].World, parts[j].Color);
                drawn[j] = true;
                ++count;
            }

            UploadInstances(instances.AsSpan(0, count));
            if (head.Line && look is Look.Shaded or Look.Flat)
            {
                DrawRibbon(head.Data, inFront, (uint)count);
                continue;
            }

            if (head.Skin != null)
            {
                FillPalette(head.Skin);
            }

            PassFor(look, head.Flat, head.Skin != null).Apply();
            if (inFront)
            {
                var data = head.Data;
                var state = new RenderState(data.IsWireFrame, CullMode.None, false, false, data.TopologyOverride);
                geometry.GetOrCreate(data.Mesh, data.ResolveVertexType()).Draw(GraphicsDevice, state, (uint)count);
            }
            else
            {
                geometry.DrawMesh(GraphicsDevice, head.Data, (uint)count);
            }
        }

        GraphicsDevice.ColorBlendEquation = blend;
    }

    private void FillPalette(Skin skin)
    {
        // In double, so a mesh far out moved by less than float's step still fills the palette anew.
        var mesh = skin.Owner.Transform.GetWorldMatrix(ActiveCamera);
        if (ReferenceEquals(skin.Skeleton, paletteSkeleton) && mesh == paletteMesh)
        {
            return;
        }

        if (palette.Length < skin.Joints.Count)
        {
            palette = new Matrix4x4F[skin.Joints.Count];
        }

        var filled = skin.FillPalette(palette, ActiveCamera);
        paletteSkeleton = skin.Skeleton;
        paletteMesh = mesh;
        effect.Joints.SetValue(GraphicsDevice.UploadFrameData<Matrix4x4F>(palette.AsSpan(0, filled)));
        effect.JointCount.SetValue((uint)filled);
    }

    private void UploadInstances(ReadOnlySpan<GizmoInstance> batch)
    {
        effect.Instances.SetValue(GraphicsDevice.UploadFrameData(batch));
    }

    private void DrawRibbon(MeshData data, bool inFront, uint instances)
    {
        effect.ViewportSize.SetValue(new Vector2F(ActiveCamera.Width, ActiveCamera.Height));
        effect.LineWidth.SetValue(LinePixels);
        effect.BasicSdfLineInstancedPass.Apply();

        var state = inFront
            ? new RenderState(false, CullMode.None, false, false, null)
            : new RenderState(false, CullMode.None, data.DepthTestEnabled, data.DepthWriteEnabled, null);
        var blend = GraphicsDevice.ColorBlendEquation;
        GraphicsDevice.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        geometry.GetOrCreate(RibbonOf(data.Mesh), data.ResolveVertexType()).Draw(GraphicsDevice, state, instances);
        GraphicsDevice.ColorBlendEquation = blend;
    }

    private Mesh RibbonOf(Mesh lines)
    {
        if (!ribbons.TryGetValue(lines, out var ribbon))
        {
            ribbon = new Ribbon(lines.Points, lines.Indices, LineRibbon.Build(lines));
            ribbons[lines] = ribbon;
        }
        else if (!ReferenceEquals(ribbon.Points, lines.Points) || !ReferenceEquals(ribbon.Indices, lines.Indices))
        {
            // In place: a line that changes every frame holds one geometry, and not one for each frame of late.
            ribbon.Mesh.ReplaceWith(LineRibbon.Build(lines));
            ribbons[lines] = ribbon with { Points = lines.Points, Indices = lines.Indices };
        }

        return ribbon.Mesh;
    }

    private IEffectPass PassFor(Look look, bool flat, bool skinned)
    {
        if (skinned)
        {
            return look switch
            {
                Look.Mask or Look.Flat => effect.BasicSkinnedFlatInstancedPass,
                _ => flat ? effect.BasicSkinnedFlatInstancedPass : effect.BasicSkinnedLitInstancedPass
            };
        }

        return look switch
        {
            Look.Mask or Look.Flat => effect.BasicFlatInstancedPass,
            _ => flat ? effect.BasicFlatInstancedPass : effect.BasicLitInstancedPass
        };
    }

    private enum Look
    {
        Shaded,
        Flat,
        Mask
    }

    private readonly record struct Part(MeshData Data, Matrix4x4F World, Vector4F Color, bool Flat, bool Line, Skin Skin);

    private readonly record struct Ribbon(Vector3<double>[] Points, int[] Indices, Mesh Mesh);
}
