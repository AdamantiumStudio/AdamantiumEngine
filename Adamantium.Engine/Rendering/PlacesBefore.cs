using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>Where a view's copies and its camera stood in the frame kept last, to tell where each point of a picture
/// was in the one before.</summary>
internal sealed class PlacesBefore
{
    private readonly List<Matrix4x4F> _worlds = [];
    private Dictionary<Entity, Matrix4x4F> _before = [];
    private Dictionary<Entity, Matrix4x4F> _taken = [];
    private WorldPosition _eye;
    private WorldPosition _takenEye;
    private Matrix4x4F _viewProjection;
    private Matrix4x4F _takenViewProjection;

    /// <summary>Whether any of the copies taken was there in the frame before.</summary>
    public bool IsAnyKnown { get; private set; }

    /// <summary>Where the copies taken stood in the frame before, in their order.</summary>
    public ReadOnlySpan<Matrix4x4F> Worlds => CollectionsMarshal.AsSpan(_worlds);

    /// <summary>How the camera saw it.</summary>
    public Matrix4x4F ViewProjection => _before.Count > 0 ? _viewProjection : _takenViewProjection;

    /// <summary>Takes the present places of <paramref name="copies"/>, each of the entity beside it in
    /// <paramref name="owners"/>, and finds those before.</summary>
    public void Take(ReadOnlySpan<Entity> owners, ReadOnlySpan<MeshInstance> copies, Camera camera)
    {
        _taken.Clear();
        _worlds.Clear();
        _takenEye = camera.WorldPosition;
        _takenViewProjection = camera.ViewProjectionMatrix;
        IsAnyKnown = false;
        // Copies stand relative to the eye: one that was not there before is taken for one that did not move.
        var eyeMoved = _before.Count > 0 ? (_takenEye - _eye).As<float>() : Vector3F.Zero;
        for (var index = 0; index < copies.Length; index++)
        {
            var world = copies[index].World;
            _taken[owners[index]] = world;
            if (_before.TryGetValue(owners[index], out var before))
            {
                IsAnyKnown = true;
                world = before;
            }
            else
            {
                world.TranslationVector += eyeMoved;
            }

            _worlds.Add(world);
        }
    }

    /// <summary>Keeps the places taken as those before the next frame's.</summary>
    public void Keep()
    {
        (_before, _taken) = (_taken, _before);
        _taken.Clear();
        _eye = _takenEye;
        _viewProjection = _takenViewProjection;
    }

    public void Forget()
    {
        _before.Clear();
        _taken.Clear();
        IsAnyKnown = false;
    }
}
