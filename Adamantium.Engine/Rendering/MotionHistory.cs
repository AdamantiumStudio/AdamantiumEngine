using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>Where a view's copies and its camera stood in the previous frame, to tell how far each point of the picture
/// has moved since.</summary>
internal sealed class MotionHistory
{
    // How far a copy goes in a frame at the least to be taken for one that moved: a part of its distance from the eye,
    // which its place is rounded by.
    private const float LeastMove = 2e-6f;

    // How a copy went: it moved by itself since the previous frame, or is drawn for the last time; stands now after it
    // moved in that one; or was not there then.
    private const float Moved = 1;
    private const float Stopped = 0.5f;
    private const float Appeared = -1;

    private readonly List<Matrix4x4F> _previousWorlds = [];
    private readonly List<float> _moves = [];
    private HashSet<Entity> _previousMoved = [];
    private HashSet<Entity> _currentMoved = [];
    private Dictionary<Entity, Matrix4x4F> _previous = [];
    private Dictionary<Entity, Matrix4x4F> _current = [];
    // Whether there was a previous frame, be it with no copies in it.
    private bool _hasPrevious;
    private WorldPosition _previousEye;
    private WorldPosition _currentEye;
    private Matrix4x4F _previousViewProjection;
    private Matrix4x4F _currentViewProjection;

    /// <summary>Whether any of the copies taken was there in the previous frame.</summary>
    public bool IsAnyKnown { get; private set; }

    /// <summary>Where the copies taken stood in the previous frame, in their order.</summary>
    public ReadOnlySpan<Matrix4x4F> PreviousWorlds => CollectionsMarshal.AsSpan(_previousWorlds);

    /// <summary>How each of the copies taken went, in their order: 1 moved or turned by itself since the previous
    /// frame, or will not be there in the next, 0.5 stands but did in that one, 0 stands, -1 was not there.</summary>
    public ReadOnlySpan<float> Moves => CollectionsMarshal.AsSpan(_moves);

    /// <summary>Whether any of the <paramref name="count"/> copies taken from <paramref name="first"/> on moved or
    /// turned by itself since the previous frame, or did in that one, was not there, or will not be in the next.
    /// </summary>
    public bool IsAnyMoved(int first, int count) =>
        CollectionsMarshal.AsSpan(_moves).Slice(first, count).ContainsAnyExcept(0f);

    /// <summary>How the camera saw the previous frame; as it sees this one where there was none.</summary>
    public Matrix4x4F PreviousViewProjection => _hasPrevious ? _previousViewProjection : _currentViewProjection;

    /// <summary>Takes the present places of <paramref name="copies"/>, each of the entity beside it in
    /// <paramref name="owners"/>, and finds their previous ones. <paramref name="back"/> takes a place from the
    /// present eye to where it was from the previous one, had it not moved by itself; null for a world that stands.
    /// </summary>
    public void Take(ReadOnlySpan<Entity> owners, ReadOnlySpan<MeshInstance> copies, Camera camera,
        Matrix4x4F? back = null)
    {
        _current.Clear();
        _previousWorlds.Clear();
        _moves.Clear();
        _currentMoved.Clear();
        _currentEye = camera.WorldPosition;
        _currentViewProjection = camera.ViewProjectionMatrix;
        IsAnyKnown = false;
        // Copies stand relative to the eye: a new one is taken for one that did not move.
        var eyeMoved = _hasPrevious ? (_currentEye - _previousEye).As<float>() : Vector3F.Zero;
        var leaving = owners.Length > 0 ? owners[0].Scene?.World.EntityManager : null;
        if (leaving is { IsAnyBeingRemoved: false })
        {
            leaving = null;
        }

        for (var index = 0; index < copies.Length; index++)
        {
            var world = copies[index].World;
            _current[owners[index]] = world;
            if (back is { } toPrevious)
            {
                world *= toPrevious;
            }
            else
            {
                world.TranslationVector += eyeMoved;
            }

            var move = _previousMoved.Contains(owners[index]) ? Stopped : 0;
            if (_previous.TryGetValue(owners[index], out var previousWorld))
            {
                IsAnyKnown = true;
                if (IsMoved(world, previousWorld))
                {
                    move = Moved;
                    _currentMoved.Add(owners[index]);
                }
                else if (leaving?.IsBeingRemoved(owners[index]) == true)
                {
                    // Gone from the next frame on: what it leaves shows nothing of it then, as after what went past.
                    move = Moved;
                }

                world = previousWorld;
            }
            else if (_hasPrevious)
            {
                move = Appeared;
            }

            _moves.Add(move);
            _previousWorlds.Add(world);
        }
    }

    /// <summary>Keeps the places taken as the previous ones of the next frame.</summary>
    public void Keep()
    {
        (_previous, _current) = (_current, _previous);
        _current.Clear();
        (_previousMoved, _currentMoved) = (_currentMoved, _previousMoved);
        _currentMoved.Clear();
        _hasPrevious = true;
        _previousEye = _currentEye;
        _previousViewProjection = _currentViewProjection;
    }

    /// <summary>Forgets where all of them were.</summary>
    public void Forget()
    {
        _previous.Clear();
        _current.Clear();
        _previousMoved.Clear();
        _currentMoved.Clear();
        _hasPrevious = false;
        IsAnyKnown = false;
    }

    private static bool IsMoved(in Matrix4x4F stayed, in Matrix4x4F previous)
    {
        var along = stayed.TranslationVector - previous.TranslationVector;
        return along.Length() > 1e-4f + LeastMove * stayed.TranslationVector.Length()
               || !IsNear(stayed.M11, previous.M11) || !IsNear(stayed.M12, previous.M12)
               || !IsNear(stayed.M13, previous.M13) || !IsNear(stayed.M21, previous.M21)
               || !IsNear(stayed.M22, previous.M22) || !IsNear(stayed.M23, previous.M23)
               || !IsNear(stayed.M31, previous.M31) || !IsNear(stayed.M32, previous.M32)
               || !IsNear(stayed.M33, previous.M33);
    }

    private static bool IsNear(float one, float other) => MathF.Abs(one - other) <= 1e-5f * (1 + MathF.Abs(one));
}
