namespace Adamantium.DarkMatter.Tests;

/// <summary>A hook that looks down from a body each step, by a ray and by a swept sphere, as a wheel looks for the
/// ground, and keeps what it met.</summary>
internal sealed class LookDownHook : IStepHook
{
    private static readonly Shapes.SphereCollisionShape Ball = new(0.25f);
    private readonly BodyId _body;

    public LookDownHook(BodyId body) => _body = body;

    public int Steps { get; private set; }
    public RayHit Ray { get; private set; }
    public bool RayMet { get; private set; }
    public ShapeHit Sweep { get; private set; }
    public bool SweepMet { get; private set; }
    public string Surface { get; private set; }

    public void OnStep(StepActions step)
    {
        Steps++;
        var from = step.PoseOf(_body);
        var filter = new QueryFilter { Except = _body };
        RayMet = step.RayCast(from.Position, new Vector3F(0, -1, 0), 10f, out var ray, filter);
        Ray = ray;
        SweepMet = step.CastShape(Ball, from, new Vector3F(0, -10, 0), out var sweep, filter);
        Sweep = sweep;
        Surface = RayMet ? step.SurfaceOf(ray.Body, ray.Part) : null;
    }
}
