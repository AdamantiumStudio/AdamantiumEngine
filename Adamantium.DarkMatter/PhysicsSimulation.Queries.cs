using System;
using System.Collections.Generic;
using Adamantium.DarkMatter.Shapes;
using Adamantium.DarkMatter.Simulation;

namespace Adamantium.DarkMatter;

// Queries: answered at once, of the bodies where the last step read left them - the snapshot's copies while its own
// thread steps, the world itself while nothing else does.
public sealed partial class PhysicsSimulation
{
    private readonly List<BodyHandle> _overlapped = [];
    private WorldRayHit[] _rayHits = [];

    /// <summary>Where a ray from <paramref name="origin"/> along <paramref name="direction"/> first meets a body within
    /// <paramref name="maxDistance"/> meters; a ray starting inside a body meets it at once.</summary>
    public bool RayCast(WorldPosition origin, Vector3F direction, float maxDistance, out RayHit hit,
        in QueryFilter filter = default)
    {
        ThrowIfDisposed();
        hit = default;
        var except = ExceptOf(filter);
        var isMet = false;
        foreach (var frame in _frames)
        {
            var reach = isMet ? hit.Distance : maxDistance;
            if (frame.IsRemoved || !QueryWorld.RayCast(frame.FromWorld(origin), frame.FromWorld(direction), reach,
                    out var met, except, filter.Layers.Bits, filter.MeetsTriggers, frame.Index))
                continue;

            isMet = true;
            hit = ToRayHit(frame, met);
        }

        return isMet;
    }

    /// <summary>Writes into <paramref name="hits"/> every body the ray meets, or each part of it if the filter asks, nearest first - the nearest as many as fit - and gives how many it wrote.</summary>
    public int RayCast(WorldPosition origin, Vector3F direction, float maxDistance, Span<RayHit> hits,
        in QueryFilter filter = default)
    {
        ThrowIfDisposed();
        if (_rayHits.Length < hits.Length)
            _rayHits = new WorldRayHit[hits.Length];

        var met = _rayHits.AsSpan(0, hits.Length);
        var except = ExceptOf(filter);
        var count = 0;
        foreach (var frame in _frames)
        {
            if (frame.IsRemoved)
                continue;

            var metInFrame = QueryWorld.RayCast(frame.FromWorld(origin), frame.FromWorld(direction), maxDistance, met,
                except, filter.Layers.Bits, filter.MeetsTriggers, filter.MeetsEachPart, frame.Index);
            for (var index = 0; index < metInFrame; index++)
            {
                count = InsertByDistance(hits, count, ToRayHit(frame, met[index]));
            }
        }

        return count;
    }

    private RayHit ToRayHit(SimulatedFrame frame, in WorldRayHit hit) => new(IdOf(hit.Body), hit.Part,
        frame.ToWorld(hit.Position), frame.ToWorld(hit.Normal), hit.Distance);

    private static int InsertByDistance(Span<RayHit> hits, int count, in RayHit hit)
    {
        var at = count;
        while (at > 0 && hits[at - 1].Distance > hit.Distance)
        {
            at--;
        }

        if (at == hits.Length)
            return count;

        var others = Math.Min(count, hits.Length - 1);
        hits[at..others].CopyTo(hits[(at + 1)..]);
        hits[at] = hit;
        return others + 1;
    }

    /// <summary>The first body <paramref name="shape"/> meets moved by <paramref name="translation"/> without turning,
    /// and where it stops, within a millimeter of it; meshes and fields cannot be cast.</summary>
    public bool CastShape(CollisionShape shape, in Pose pose, Vector3F translation, out ShapeHit hit,
        in QueryFilter filter = default)
    {
        ThrowIfDisposed();
        hit = default;
        var except = ExceptOf(filter);
        var isMet = false;
        foreach (var frame in _frames)
        {
            if (frame.IsRemoved || !QueryWorld.CastShape(shape, frame.FromWorld(pose), frame.FromWorld(translation),
                    out var met, except, filter.Layers.Bits, filter.MeetsTriggers, frame.Index)
                || isMet && met.Distance >= hit.Distance)
                continue;

            isMet = true;
            hit = new ShapeHit(IdOf(met.Body), met.Part, frame.ToWorld(met.Position), frame.ToWorld(met.Normal),
                met.Distance);
        }

        return isMet;
    }

    /// <summary>Writes into <paramref name="bodies"/> the bodies that share a point with <paramref name="shape"/>
    /// standing at <paramref name="pose"/> - as many as fit - and gives how many it wrote.</summary>
    public int Overlap(CollisionShape shape, in Pose pose, Span<BodyId> bodies, in QueryFilter filter = default)
    {
        ThrowIfDisposed();
        _overlapped.Clear();
        var except = ExceptOf(filter);
        foreach (var frame in _frames)
        {
            if (!frame.IsRemoved)
                QueryWorld.Overlap(shape, frame.FromWorld(pose), _overlapped, except, filter.Layers.Bits,
                    filter.MeetsTriggers, frame.Index);
        }

        var count = Math.Min(bodies.Length, _overlapped.Count);
        for (var index = 0; index < count; index++)
        {
            bodies[index] = IdOf(_overlapped[index]);
        }

        return count;
    }

    private PhysicsWorld QueryWorld => _snapshot?.World ?? _stepper.World;

    /// <summary>The surface of <paramref name="body"/>'s part at <paramref name="part"/> among its parts - a hit's, what
    /// a wheel stands on - as queries meet it: of the part's own material, or the body's
    /// (<see cref="PhysicsMaterial.Surface"/>); null for none, or for a body or part queries do not meet.</summary>
    public string SurfaceOf(BodyId body, int part)
    {
        if (!TryFind(body, out var record) || record.Status != PhysicsStatus.Active)
            return null;

        var handle = _snapshot != null ? _snapshot.HandleOf(body.Index) : _stepper.HandleOf(body.Index);
        return handle.IsValid ? QueryWorld.SurfaceOf(handle, part) : null;
    }

    // The query world's handle of the body passed by; none for one not in it.
    private BodyHandle ExceptOf(in QueryFilter filter)
    {
        if (filter.Except.IsNone || !TryFind(filter.Except, out _))
            return default;

        return _snapshot != null ? _snapshot.HandleOf(filter.Except.Index) : _stepper.HandleOf(filter.Except.Index);
    }

    private BodyId IdOf(BodyHandle handle) => _snapshot != null ? _snapshot.IdOf(handle) : _stepper.IdOf(handle);
}
