using System;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core.Models;
using Adamantium.MVVM;
using Adamantium.Vulkan.Core;

namespace Adamantium.ECS.Components
{
    // [ViewModel]: this class already has a base (Component) that supplies SetProperty, so the MVVM generator turns the
    // [Bindable] fields below into INPC properties without a base-class change - no hand-written backing-field plumbing.
    [ViewModel]
    public sealed partial class MeshData : ActivatableComponent
    {
        [Bindable] private Mesh mesh;
        [Bindable] private MeshRenderMode renderMode;
        [Bindable] private bool isWireFrame;
        [Bindable] private bool depthTestEnabled = true;
        [Bindable] private bool depthWriteEnabled = true;
        [Bindable] private PrimitiveTopology? topologyOverride;
        // Where the mesh morphs into its coarser self: from MorphStart metres from the eye, all the way by MorphEnd.
        [Bindable] private float morphStart;
        [Bindable] private float morphEnd;
        // Whether the scene's drawing draws the mesh: off, it is still picked by, for what draws it its own way.
        [Bindable] private bool isDrawn = true;
        /// <summary>Which of the mesh's edges meet a coarser neighbour, as bits: a vertex marked as on one of them (the
        /// second half of its third texture coordinate) morphs all the way into the coarser level, however near the eye -
        /// so a morphing piece's edge lies on its coarser neighbour's wherever that neighbour is drawn.</summary>
        [Bindable] private int coarserEdges;
        /// <summary>Which of the mesh's edges meet finer neighbours, as bits: a vertex marked as on one of them stays where
        /// it is however far from the eye - the finer pieces' edges lie on it, moved all the way into this level
        /// (<see cref="CoarserEdges"/>).</summary>
        [Bindable] private int finerEdges;

        /// <summary>Whether the mesh morphs with the distance: each vertex carries, in its second and third texture
        /// coordinates (x and y, then x), how far it moves to where the mesh's coarser level of detail puts it, and moves
        /// that far bit by bit from <see cref="MorphStart"/> metres from the eye to <see cref="MorphEnd"/> - so a change
        /// to the coarser level is never seen. A ground drawn in pieces morphs.</summary>
        public bool Morphs => MorphEnd > MorphStart;

        // Generator hooks: keep the existing side-effect events (fired after the property actually changed).
        partial void OnMeshChanged(Mesh value) => MeshDataChanged?.Invoke(this, EventArgs.Empty);

        public event EventHandler MeshDataChanged;

        public override IComponent Clone()
        {
            var meshComponent = new MeshData
            {
                Mesh = Mesh.Clone(),
                RenderMode = RenderMode,
                IsWireFrame = IsWireFrame,
                DepthTestEnabled = DepthTestEnabled,
                DepthWriteEnabled = DepthWriteEnabled,
                TopologyOverride = TopologyOverride,
                MorphStart = MorphStart,
                MorphEnd = MorphEnd,
                CoarserEdges = CoarserEdges,
                FinerEdges = FinerEdges,
                IsDrawn = IsDrawn
            };
            return meshComponent;
        }
    }
}
