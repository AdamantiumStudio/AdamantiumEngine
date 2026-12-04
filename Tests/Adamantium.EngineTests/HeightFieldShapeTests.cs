using System;
using System.Collections.Generic;
using Adamantium.DarkMatter.Shapes;
using Adamantium.ECS.Components;
using Adamantium.ECS.Physics;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A height field collider's physics shape on a scaled entity: stretched along its own axes as they are turned,
/// mirrored where the scale mirrors them, refused where the turn on an uneven scale would skew the grid; and a copy of
/// the collider keeps the box round its heights.</summary>
[TestFixture]
public class HeightFieldShapeTests
{
    // Three columns a metre apart and two rows two metres apart, each column a metre higher (up is -Y).
    private static HeightFieldCollisionShape Ground() =>
        new(3, 2, [0, -1, -2, 0, -1, -2], 1, 2);

    private static HeightFieldCollisionShape ShapeOn(HeightFieldCollider collider, Vector3F scale)
    {
        Assert.That(ColliderShape.TryCreate(collider, scale, new CarriedShapeCache(), new List<CarriedShapeKey>(),
            out var shape), Is.True);
        return (HeightFieldCollisionShape)shape.Shape;
    }

    // Turned a quarter about Y, its own Z lies along the entity's X: an entity stretched twice along X stretches the rows.
    [Test]
    public void ATurnedField_IsStretchedAlongItsTurnedAxes()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Ground());
        collider.Rotation = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, MathF.PI / 2);

        var shape = ShapeOn(collider, new Vector3F(2, 1, 1));

        Assert.Multiple(() =>
        {
            Assert.That(shape.SpacingX, Is.EqualTo(1).Within(1e-4), "the columns lie along the entity's Z");
            Assert.That(shape.SpacingZ, Is.EqualTo(4).Within(1e-4), "the rows along its X, stretched twice");
        });
    }

    // Mirrored along X, the columns run the other way: the highest stands first.
    [Test]
    public void AMirroredField_HasItsColumnsTheOtherWayRound()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Ground());

        var shape = ShapeOn(collider, new Vector3F(-1, 1, 1));

        Assert.Multiple(() =>
        {
            Assert.That(shape.GetHeight(0, 0), Is.EqualTo(-2));
            Assert.That(shape.GetHeight(2, 1), Is.EqualTo(0));
            Assert.That(shape.SpacingX, Is.EqualTo(1).Within(1e-4));
        });
    }

    // Mirrored along X - where an entity's mirror is put - and turned off the axes, an evenly sized field still has its
    // shape: mirrored along its own X, turned the other way round.
    [Test]
    public void AMirroredTurnedField_KeepsItsShape()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Ground());
        collider.Rotation = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, MathF.PI / 6);

        var shape = ShapeOn(collider, new Vector3F(-2, 2, 2));

        Assert.Multiple(() =>
        {
            Assert.That(shape.GetHeight(0, 0), Is.EqualTo(-4), "the columns the other way round, twice as high");
            Assert.That(shape.SpacingX, Is.EqualTo(2).Within(1e-4));
            Assert.That(shape.SpacingZ, Is.EqualTo(4).Within(1e-4));
        });
    }

    // Mirrored along every axis and turned off the axes, it is mirrored along all its own: the columns the other way round,
    // the heights upside down.
    [Test]
    public void AFieldMirroredEveryWay_KeepsItsShape()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Ground());
        collider.Rotation = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, MathF.PI / 6);

        var shape = ShapeOn(collider, new Vector3F(-1, -1, -1));

        Assert.That(shape.GetHeight(0, 0), Is.EqualTo(2));
    }

    // Turned 30° on an entity stretched along X only, the grid would be skewed: no height field fits it.
    [Test]
    public void AFieldTurnedOnAnUnevenScale_IsRefused()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Ground());
        collider.Rotation = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, MathF.PI / 6);

        Assert.That(() => ColliderShape.TryCreate(collider, new Vector3F(2, 1, 1), new CarriedShapeCache(),
            new List<CarriedShapeKey>(), out _), Throws.ArgumentException.With.Message.Contains("skewed"));
    }

    // A copy takes the shape without SetShape: its box still reaches as high as the heights do.
    [Test]
    public void ACopy_KeepsTheBoxRoundItsHeights()
    {
        var collider = new HeightFieldCollider();
        collider.SetShape(Ground());

        // As an entity is copied: a new component, then the values.
        var copy = (HeightFieldCollider)collider.Clone();
        collider.CloneValues(copy);

        Assert.Multiple(() =>
        {
            Assert.That(copy.Shape, Is.SameAs(collider.Shape));
            Assert.That(copy.Bounds.Size.Y, Is.EqualTo(2).Within(1e-5), "from nought up to two metres");
        });
    }
}
