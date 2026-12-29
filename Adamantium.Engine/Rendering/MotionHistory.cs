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
    private readonly List<Matrix4x4F> _previousWorlds = [];
    private Dictionary<Entity, Matrix4x4F> _previous = [];
    private Dictionary<Entity, Matrix4x4F> _current = [];
    private WorldPosition _previousEye;
    private WorldPosition _currentEye;
    private Matrix4x4F _previousViewProjection;
    private Matrix4x4F _currentViewProjection;

    /// <summary>Whether any of the copies taken was there in the previous frame.</summary>
    public bool IsAnyKnown { get; private set; }

    /// <summary>Where the copies taken stood in the previous frame, in their order.</summary>
    public ReadOnlySpan<Matrix4x4F> PreviousWorlds => CollectionsMarshal.AsSpan(_previousWorlds);

    /// <summary>How the camera saw the previous frame; as it sees this one where there was none.</summary>
    public Matrix4x4F PreviousViewProjection => _previous.Count > 0 ? _previousViewProjection : _currentViewProjection;

    /// <summary>Takes the present places of <paramref name="copies"/>, each of the entity beside it in
    /// <paramref name="owners"/>, and finds their previous ones.</summary>
    public void Take(ReadOnlySpan<Entity> owners, ReadOnlySpan<MeshInstance> copies, Camera camera)
    {
        _current.Clear();
        _previousWorlds.Clear();
        _currentEye = camera.WorldPosition;
        _currentViewProjection = camera.ViewProjectionMatrix;
        IsAnyKnown = false;
        // Copies stand relative to the eye: a new one is taken for one that did not move.
        var eyeMoved = _previous.Count > 0 ? (_currentEye - _previousEye).As<float>() : Vector3F.Zero;
        for (var index = 0; index < copies.Length; index++)
        {
            var world = copies[index].World;
            _current[owners[index]] = world;
            if (_previous.TryGetValue(owners[index], out var previousWorld))
            {
                IsAnyKnown = true;
                world = previousWorld;
            }
            else
            {
                world.TranslationVector += eyeMoved;
            }

            _previousWorlds.Add(world);
        }
    }

    /// <summary>Keeps the places taken as the previous ones of the next frame.</summary>
    public void Keep()
    {
        (_previous, _current) = (_current, _previous);
        _current.Clear();
        _previousEye = _currentEye;
        _previousViewProjection = _currentViewProjection;
    }

    public void Forget()
    {
        _previous.Clear();
        _current.Clear();
        IsAnyKnown = false;
    }
}
