using Adamantium.Mathematics;

namespace Adamantium.ECS.Components;

public class TransformMetaData
{
    public TransformMetaData()
    {
        Enabled = true;
        Scale = Vector3F.One;
        World = WorldPose.Identity;
        WorldMatrixF = Matrix4x4F.Identity;
    }

    public CameraBase Camera { get; set; }

    // The inputs the cached world matrix below was last computed from. TransformService recomputes only when one of
    // these (or the owner transform's IsWorldDirty) changed, so a static entity under a rotating camera is skipped
    // (the world matrix depends on camera POSITION, not its rotation - rotation lives in the per-frame view matrix).
    public bool Computed { get; set; }
    public WorldPosition LastCameraPosition { get; set; }

    public Vector3F RelativePosition { get; set; }

    // The camera-INDEPENDENT world pose, used to compose this node's children: its origin exact however far out.
    // WorldMatrixF below is this against the camera's position, made float.
    public WorldPose World { get; set; }

    public Matrix4x4<double> RelativeWorld { get; set; }

    public Matrix4x4F WorldMatrixF { get; set; }

    public QuaternionF Rotation { get; set; }

    public Vector3F Scale { get; set; }

    public Vector3F Pivot { get; set; }

    public bool Enabled { get; set; }

    public bool IsSelected { get; set; }

    public static TransformMetaData New()
    {
        return new TransformMetaData();
    }
}