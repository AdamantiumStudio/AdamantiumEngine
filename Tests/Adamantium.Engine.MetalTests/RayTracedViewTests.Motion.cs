using System.Diagnostics;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Templates;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;
using CameraProjectionType = Adamantium.ECS.Components.CameraProjectionType;
using Vector2F = Adamantium.Mathematics.Vector2<float>;
using Vector3F = Adamantium.Mathematics.Vector3<float>;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

// What is seen while something moves: cleared by a denoiser that is told where everything was.
public partial class RayTracedViewTests
{
    private const uint RaysAcross = Size / 2;

    // To a hundredth of a pixel, for each thing that moves and for all of them at once.
    [Test]
    public void EachPoint_TellsWhereItWas([Values] bool eyeMoves, [Values] bool wallMoves, [Values] bool jointMoves,
        [Values(0, 3e9)] double farAway)
    {
        // The wall is held by the joint alone, so that every point of it goes one way.
        var wall = AddCapsule(Glowing(1, 1, 1), out var joint);
        wall.GetComponent<MeshData>().Mesh = FlatWall();
        var place = new WorldPosition(farAway, 0, -farAway);
        wall.Transform.Position = place;
        var eye = place + new Vector3<double>(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        var before = Projected(place);

        eye += eyeMoves ? new Vector3<double>(0.05, -0.03, 0) : Vector3<double>.Zero;
        var moved = wallMoves ? new Vector3<double>(-0.02, 0.04, 0) : Vector3<double>.Zero;
        var bent = jointMoves ? new Vector3<double>(0.03, 0.03, 0) : Vector3<double>.Zero;
        wall.Transform.Position = place + moved;
        joint.Transform.Position = WorldPosition.Zero + bent;
        // Something else that changes, for the frame to be drawn anew where nothing moves.
        Light(0.01f);
        LookAhead(eye);
        RunFrame();

        var expected = before - Projected(place + moved + bent);
        var told = ReadPixel<Half>("Motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
        Assert.That((float)told[0], Is.EqualTo(expected.X).Within(0.01), "across");
        Assert.That((float)told[1], Is.EqualTo(expected.Y).Within(0.01), "down");
        Assert.That(expected.Length() > 0.1, Is.EqualTo(eyeMoves || wallMoves || jointMoves));
    }

    // A flat mirror shows a thing as far behind itself as that stands before it.
    [Test]
    public void WhatIsSeenInAMirror_TellsWhereItsImageWas([Values] bool eyeMoves, [Values] bool thingMoves)
    {
        AddBox(new Vector3<double>(20, 20, 0.2), new WorldPosition(0, 0, 0.1), Mirror());
        var thing = AddBox(new Vector3<double>(40, 40, 0.2), new WorldPosition(0, 0, -9.9), Glowing(1, 1, 1));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        // Straight ahead, on the side of the thing the mirror shows.
        var before = Projected(new WorldPosition(0, 0, 9.8));

        eye += eyeMoves ? new Vector3<double>(0.05, -0.03, 0) : Vector3<double>.Zero;
        var moved = thingMoves ? new Vector3<double>(-0.04, 0.02, 0) : Vector3<double>.Zero;
        thing.Transform.Position += moved;
        Light(0.01f);
        LookAhead(eye);
        RunFrame();

        var expected = before - Projected(new WorldPosition(0, 0, 9.8) + moved);
        var told = ReadPixel<Half>("Motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
        Assert.That((float)told[0], Is.EqualTo(expected.X).Within(0.02), "across");
        Assert.That((float)told[1], Is.EqualTo(expected.Y).Within(0.02), "down");
        Assert.That(expected.Length() > 0.1, Is.EqualTo(eyeMoves || thingMoves));

        // Its edges, though, go with the mirror itself.
        var ofMirror = Vector2F.Zero - Projected(WorldPosition.Zero);
        var own = ReadPixel<Half>("Own motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
        Assert.That((float)own[0], Is.EqualTo(ofMirror.X).Within(0.02), "the mirror, across");
        Assert.That((float)own[1], Is.EqualTo(ofMirror.Y).Within(0.02), "the mirror, down");
    }

    // The image turns twice as far as the mirror, round where that turns.
    [Test]
    public void AMirrorThatTurns_TellsWhereItsImageWas([Values] bool byJoint)
    {
        const double angle = 0.02;
        const double off = 9.8;
        var wall = AddCapsule(Mirror(), out var joint);
        wall.GetComponent<MeshData>().Mesh = FlatWall();
        var turned = byJoint ? joint : wall;
        AddBox(new Vector3<double>(40, 40, 0.2), new WorldPosition(0, 0, -off - 0.1), Glowing(1, 1, 1));
        TurnAcross(turned, angle);
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        TurnAcross(turned, 0);
        RunFrame();

        var before = new WorldPosition(off * Math.Sin(2 * angle), 0, off * Math.Cos(2 * angle));
        var told = ReadPixel<Half>("Motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
        Assert.That((float)told[0], Is.EqualTo(Projected(before).X).Within(0.05));
    }

    // Turning, what is round shows the same all over.
    [Test]
    public void WhatIsRoundAndTurns_TellsItsImageStands([Values] bool isBall)
    {
        var size = new Vector3<double>(2);
        ProceduralShape shape = isBall
            ? new SphereShape { Tessellation = 96, Size = size }
            : new CylinderShape { Tessellation = 96, Size = size };
        var round = Add(shape, Mirror());
        AddBox(new Vector3<double>(40, 40, 0.2), new WorldPosition(0, 0, -9.9), Glowing(1, 1, 1));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        TurnAcross(round, 0.05);
        RunFrame();

        var told = ReadAll<Half>("Motion of rays");
        var own = ReadAll<Half>("Own motion of rays");
        // To where it is met at about 45 degrees.
        const int reach = (int)RaysAcross / 9;
        foreach (var row in new[] { -reach, 0, reach })
        {
            foreach (var column in new[] { -reach, 0, reach })
            {
                var at = ((RaysAcross / 2 + row) * RaysAcross + RaysAcross / 2 + column) * 2;
                Assert.That((float)told[at], Is.Zero.Within(0.1), $"{column}, {row}, across");
                Assert.That((float)told[at + 1], Is.Zero.Within(0.1), $"{column}, {row}, down");
                Assert.That(Math.Abs((float)own[at]), Is.GreaterThan(0.7), "what it is made of goes by");
            }
        }
    }

    // Farther in a frame than it stands off the mirror.
    [Test]
    public void WhatSlidesOverAMirror_TellsWhereItsImageWas()
    {
        AddBox(new Vector3<double>(20, 20, 0.2), new WorldPosition(0, 0, 0.1), Mirror());
        var thing = AddBox(new Vector3<double>(1, 10, 1), new WorldPosition(1.7, 0, -0.5), Glowing(1, 1, 1));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        var slid = new Vector3<double>(0, 0.3, 0);
        thing.Transform.Position += slid;
        RunFrame();

        // The mirror shows the side of it at 1.2, the nearer to that the lower.
        var image = new WorldPosition(1.2, 0, 0.1);
        var expected = Projected(image - slid) - Projected(image);
        var foot = (uint)(RaysAcross / 2 + Projected(new WorldPosition(1.2, 0, 0)).X);
        for (var column = foot - 3; column < foot; column++)
        {
            var told = ReadPixel<Half>("Motion of rays", column, RaysAcross / 2, 2);
            Assert.That((float)told[0], Is.Zero.Within(0.05), $"{column}, across");
            Assert.That((float)told[1], Is.EqualTo(expected.Y).Within(0.4), $"{column}, down");
        }
    }

    // One all but flat brings the light together behind the eye, which sees what a flat one shows, larger.
    [Test]
    public void ASlightlyHollowMirror_TellsWhereItsImageWas()
    {
        const double radius = 100;
        var hollow = Mirror();
        hollow.Faces = MaterialFaces.Both;
        Add(new SphereShape { Tessellation = 128, Size = new Vector3<double>(2 * radius) }, hollow);
        var image = new WorldPosition(0, 0, radius - 2 * radius / 3);
        var eye = new WorldPosition(0, 0, radius - 4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        var before = Projected(image);
        LookAhead(eye + new Vector3<double>(0.05, 0, 0));
        RunFrame();

        var told = ReadPixel<Half>("Motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
        Assert.That((float)told[0], Is.EqualTo((before - Projected(image)).X).Within(0.02));
    }

    // The image a hollow mirror makes of what stands beyond its focus is before it, not behind.
    [Test]
    public void AHollowMirror_TellsWhereItsImageWas()
    {
        var hollow = Mirror();
        hollow.Faces = MaterialFaces.Both;
        Add(new SphereShape { Tessellation = 96, Size = new Vector3<double>(8) }, hollow);
        // The far side of it, seen in the near one: 8 from it, and its image at 8 / (2 * 8 / 4 - 1).
        var image = new WorldPosition(0, 0, 4 - 8 / 3.0);
        var eye = new WorldPosition(0, 0, -1);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        var before = Projected(image);
        LookAhead(eye + new Vector3<double>(0.05, 0, 0));
        RunFrame();

        var told = ReadPixel<Half>("Motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
        Assert.That((float)told[0], Is.EqualTo((before - Projected(image)).X).Within(0.15));
    }

    private static void TurnAcross(Entity entity, double angle)
    {
        entity.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(new Vector3F(0, 1, 0), (float)angle)
            .As<double>();
    }

    // What a mirror shows goes twice as far as the mirror does.
    [Test]
    public void AMirrorThatComesNearer_TellsWhereItsImageWas()
    {
        var mirror = AddBox(new Vector3<double>(20, 20, 0.2), new WorldPosition(0, 0, 0.1), Mirror());
        AddBox(new Vector3<double>(40, 40, 0.2), new WorldPosition(0, 0, -9.9), Glowing(1, 1, 1));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        mirror.Transform.Position -= new Vector3<double>(0, 0, 0.5);
        RunFrame();

        // The image was 13.8 from the eye and is 12.8: farther from the view's middle by as much.
        const uint column = RaysAcross / 4;
        var told = ReadPixel<Half>("Motion of rays", column, RaysAcross / 2, 2);
        Assert.That((float)told[0], Is.EqualTo((RaysAcross / 2f - column) / 13.8f).Within(0.08));
    }

    // It lies infinitely far in a mirror too.
    [Test]
    public void TheSkyInAMirror_GoesWithTheEye()
    {
        AddBox(new Vector3<double>(20, 20, 0.2), new WorldPosition(0, 0, 0.1), Mirror());
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        LookAhead(eye + new Vector3<double>(0.5, 0, 0));
        RunFrame();

        var told = ReadPixel<Half>("Motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
        Assert.That((float)told[0], Is.Zero.Within(0.01), "across");
        Assert.That((float)told[1], Is.Zero.Within(0.01), "down");
    }

    // A polished ball shows red and white boards as sharp as it does at rest.
    [Test]
    public void ABall_ShowsWhatIsRoundIt_ClearInMotion()
    {
        for (var board = -4; board <= 4; board++)
        {
            AddBox(new Vector3<double>(1, 6, 0.2), new WorldPosition(board, 0, -6),
                board % 2 == 0 ? Glowing(1, 0, 0) : Glowing(0.7f, 0.7f, 0.7f));
        }

        var polished = Mirror();
        polished.RoughnessFactor = 0.1f;
        Add(new SphereShape { Tessellation = 96, Size = new Vector3<double>(2) }, polished);
        StartMoving(new WorldPosition(0, 0, -3));
        for (var frame = 0; frame < 30; frame++)
        {
            LookAhead(new WorldPosition(0.02 * frame, 0, -3));
            RunFrame();
        }

        var moving = ReadPicture("rays-ball.png");
        _processor.Display = Engine.EntityServices.ViewDisplay.Shaded;
        RunFrame();
        _processor.Display = Engine.EntityServices.ViewDisplay.RayTraced;
        for (var frame = 0; frame < 512; frame++)
        {
            RunFrame();
        }

        var error = ErrorOf(moving, ReadPicture("rays-ball-exact.png"));
        TestContext.Out.WriteLine($"{error:F4} off the exact");
        // 0.06 where the denoiser is not told of the boards, or that they do not go with the ball.
        Assert.That(error, Is.LessThan(0.05));
    }

    // What clears a scene takes a dim one for as bright as any other.
    [Test]
    public void TheDimmerAScene_TheBrighterItIsLookedAt()
    {
        var glowing = Glowing(0.8f, 0.8f, 0.8f);
        AddBox(new Vector3<double>(20, 20, 0.2), new WorldPosition(0, 0, 0), glowing);
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        var bright = (float)ReadAll<Half>("Exposure of rays").Single();
        glowing.Emission = new Vector4F(0.05f, 0.05f, 0.05f, 1);
        StartMoving(eye);
        var dim = (float)ReadAll<Half>("Exposure of rays").Single();
        Assert.That(dim / bright, Is.EqualTo(16).Within(0.2));

        glowing.Emission = new Vector4F(1e-6f, 1e-6f, 1e-6f, 1);
        StartMoving(eye);
        Assert.That(Half.IsFinite(ReadAll<Half>("Exposure of rays").Single()), "all but no light");

        glowing.Emission = new Vector4F(0, 0, 0, 1);
        StartMoving(eye);
        Assert.That((float)ReadAll<Half>("Exposure of rays").Single(), Is.EqualTo(1), "no light at all");
    }

    [Test]
    public void ARoom_IsCleanerInMotion_ThanItsRays_AndHasNoHoles()
    {
        MakeRoom();
        StartMoving(EyeInRoom(0));
        byte[] moving = [];
        for (var frame = 0; frame < 40; frame++)
        {
            moving = Draw(EyeInRoom(frame), WorldPosition.Zero, "rays-moving.png", 1);
            // Under the horizon nothing is black.
            var underHorizon = moving[(moving.Length / 2)..];
            Assert.That(PixelsLike(underHorizon, color => color is { R: < 10 }, 0, 1), Is.Zero, $"holes, {frame}");
        }

        var eye = EyeInRoom(39);
        _processor.Display = Engine.EntityServices.ViewDisplay.Shaded;
        RunFrame();
        _processor.Display = Engine.EntityServices.ViewDisplay.RayTraced;
        var raw = Draw(eye, WorldPosition.Zero, "rays-moving-raw.png", 1);
        var exact = Draw(eye, WorldPosition.Zero, "rays-moving-exact.png", 1024);

        var error = ErrorOf(moving, exact);
        TestContext.Out.WriteLine($"{ErrorOf(raw, exact):F4} with a path a pixel, {error:F4} cleared");
        // What is left is mostly the edges: a ray for four pixels draws them softer.
        Assert.That(error, Is.LessThan(ErrorOf(raw, exact) / 2));
    }

    // As exact as with no picture of motion before it, and with no jump on the way there.
    [Test]
    public void APictureAtRest_ComesToTheExactOne_Smoothly()
    {
        MakeRoom();
        StartMoving(EyeInRoom(0));
        byte[] last = [];
        for (var frame = 0; frame < 20; frame++)
        {
            last = Draw(EyeInRoom(frame), WorldPosition.Zero, frames: 1);
        }

        var eye = EyeInRoom(19);
        for (var frame = 0; frame < 24; frame++)
        {
            // Not aimed anew: that is a motion too.
            RunFrame();
            var next = ReadPicture("rays-settling.png");
            Assert.That(ErrorOf(last, next), Is.LessThan(0.02), $"frame {frame} after the one before");
            Assert.That(MeanOf(next), Is.EqualTo(MeanOf(last)).Within(1), $"as bright, {frame}");
            last = next;
        }

        var settled = Draw(eye, WorldPosition.Zero, "rays-settled.png", 1024);
        _processor.Display = Engine.EntityServices.ViewDisplay.Shaded;
        RunFrame();
        _processor.Display = Engine.EntityServices.ViewDisplay.RayTraced;
        var exact = Draw(eye, WorldPosition.Zero, "rays-settled-exact.png", 1024);
        Assert.That(ErrorOf(settled, exact), Is.LessThan(0.008));
    }

    // Neither the light nor what covers the background stays where it was.
    [Test]
    public void WhatWentAway_LeavesNoTrail()
    {
        _universe.EntityWorld.MainScene.Environment.BackgroundColor = new Vector3F(0, 0, 1);
        var box = AddBox(new Vector3<double>(1, 1, 0.1), new WorldPosition(-1, 0, 0), Glowing(1, 0, 0));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        byte[] picture = [];
        for (var frame = 0; frame < 30; frame++)
        {
            box.Transform.Position = new WorldPosition(-1 + frame / 15.0, 0, 0);
            picture = Draw(eye, WorldPosition.Zero, "rays-trail.png", 1);
        }

        _processor.Display = Engine.EntityServices.ViewDisplay.Shaded;
        var usual = Draw(eye, WorldPosition.Zero, "rays-trail-usual.png");
        // Its edge is as wide as a pixel of the rays.
        Assert.That(PixelsApart(picture, usual, 40), Is.LessThan(700));
        Assert.That(PixelsLike(picture, color => color is { R: > 10 }, 0, 0.5), Is.Zero, "where it was");
    }

    // A grid lies right on a floor: were its depth off by a part of a pixel, the grid would flicker.
    [Test]
    public void TheDepthInMotion_IsThatAtRest()
    {
        MakeRoom();
        StartMoving(EyeInRoom(0));
        for (var frame = 1; frame < 6; frame++)
        {
            var (moving, atRest) = ReadDepths(EyeInRoom(frame));

            // Nothing but the floor is seen that low on the right.
            var onFloor = Enumerable.Range(0, moving.Length).Where(at => at / Size > 340 && at % Size > 170);
            Assert.That(onFloor.Count(at => Math.Abs(moving[at] - atRest[at]) > 1e-6 * atRest[at]), Is.Zero,
                $"the floor, {frame}");
            // The rest are at the edges and on the ball, each triangle of which is a slope of its own.
            var apart = moving.Where((depth, at) => Math.Abs(depth - atRest[at]) > 1e-3 * atRest[at]).Count();
            Assert.That(apart, Is.LessThan(moving.Length * 0.02), $"frame {frame}");
        }
    }

    // Nor does what lies right on the floor show where a wall stands on it.
    [Test]
    public void TheDepthInMotion_IsNoFarther_WhereAWallStandsOnAFloor()
    {
        AddBox(new Vector3<double>(40, 0.1, 40), new WorldPosition(0, 1, 0), Glowing(1, 1, 1));
        AddBox(new Vector3<double>(40, 40, 0.1), new WorldPosition(0, 0, 3), Glowing(1, 0, 0));
        StartMoving(EyeInRoom(0));
        for (var frame = 1; frame < 20; frame++)
        {
            var (moving, atRest) = ReadDepths(EyeInRoom(frame));

            // There are no rays beyond the view to tell of the pixels of its outermost ones.
            var within = Enumerable.Range(0, moving.Length).Where(at => at % Size is > 1 and < Size - 2);
            Assert.That(within.Count(at => moving[at] < atRest[at] * (1 - 3e-6)), Is.Zero, $"frame {frame}");
        }
    }

    // Of the frame the eye comes there in, and of the one after it, where nothing moves.
    private (float[] Moving, float[] AtRest) ReadDepths(WorldPosition eye)
    {
        Draw(eye, WorldPosition.Zero, frames: 1);
        var moving = ReadAll<float>("Depth of paths");
        RunFrame();
        return (moving, ReadAll<float>("Depth of paths"));
    }

    // White before white: an edge darker or brighter than either would be seen.
    [Test]
    public void AnEdge_IsNeitherDarkerNorBrighter_ThanWhatMeetsThere()
    {
        _universe.EntityWorld.MainScene.Environment.BackgroundColor = Vector3F.One;
        var box = AddBox(new Vector3<double>(1.4, 1.4, 0.1), new WorldPosition(0, 0, 0), Glowing(1, 1, 1));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        byte[] picture = [];
        for (var frame = 0; frame < 30; frame++)
        {
            box.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(new Vector3F(0, 0, 1), frame * 0.02f)
                .As<double>();
            picture = Draw(eye, WorldPosition.Zero, "rays-edge.png", 1);
        }

        var white = new byte[picture.Length];
        white.AsSpan().Fill(255);
        Assert.That(PixelsApart(picture, white, 25), Is.LessThan(5));
    }

    [Test]
    public void AnotherScene_ShowsNothingOfTheOneBefore()
    {
        var red = AddBox(new Vector3<double>(3, 3, 0.1), new WorldPosition(0, 0, 0), Glowing(1, 0, 0));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);

        _universe.EntityWorld.EntityManager.RemoveEntity(red);
        AddBox(new Vector3<double>(3, 3, 0.1), new WorldPosition(0, 0, 0), Glowing(0, 1, 0));
        RunFrame();
        var picture = Draw(eye + new Vector3<double>(0.01, 0, 0), WorldPosition.Zero, "rays-another.png", 1);

        Assert.That(PixelsLike(picture, color => color is { R: > 8 }, 0, 1), Is.Zero);
        Assert.That(PixelsLike(picture, IsGreen, 0, 1), Is.GreaterThan(10000));
    }

    // A pane whose alpha is 1 hides what is behind it, meshes that move there and what is drawn after them, at rest as
    // in motion.
    [Test]
    public void APaneOfWholeAlpha_IsAllThatIsSeen()
    {
        AddBox(new Vector3<double>(2, 2, 0.1), new WorldPosition(0, 0, 0), new Material
        {
            AlphaMode = AlphaMode.Blend, DiffuseColor = new Vector4F(0, 0, 0, 1), Emission = new Vector4F(1, 0, 0, 1)
        });
        var mover = AddBox(new Vector3<double>(1, 1, 0.1), new WorldPosition(0, 0, 1), Glowing(0, 1, 0));
        // The usual passes draw it after.
        AddBox(new Vector3<double>(0.4, 0.4, 0.1), new WorldPosition(0, 0, 2), Glowing(0, 1, 0))
            .GetComponent<MeshData>().TopologyOverride = PrimitiveType.TriangleList;
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        LookAhead(eye);
        RunFrame();
        for (var frame = 1; frame < 10; frame++)
        {
            mover.Transform.Position = new WorldPosition(0.04 * frame, 0, 1);
            RunFrame();
            Assert.That(PixelsLike(ReadPicture("rays-pane.png"), color => color is { G: > 10 }, 0, 1), Is.Zero,
                $"in motion, {frame}");
            var told = ReadPixel<Half>("Motion of rays", RaysAcross / 2, RaysAcross / 2, 2);
            Assert.That(Half.Abs(told[0]), Is.LessThan((Half)0.01), $"of the pane, that stands, {frame}");
        }

        RunFrame();
        Assert.That(PixelsLike(ReadPicture("rays-pane-rest.png"), color => color is { G: > 10 }, 0, 1), Is.Zero,
            "at rest");
    }

    // Three panes may hide all together, but what is drawn after between the first two is seen through the first.
    [Test]
    public void WhatStandsBetweenPanes_IsSeen_AtRestAsInMotion([Values(0.5f, 0.9f, 0.95f)] float alpha)
    {
        foreach (var depth in new[] { 0.0, 1.0, 1.5 })
        {
            AddBox(new Vector3<double>(4, 4, 0.01), new WorldPosition(0, 0, depth), new Material
            {
                AlphaMode = AlphaMode.Blend, DiffuseColor = new Vector4F(0, 0, 0, alpha), Faces = MaterialFaces.Front
            });
        }

        // The usual passes draw it after.
        AddBox(new Vector3<double>(1, 1, 0.1), new WorldPosition(0, 0, 0.5), Glowing(0, 1, 0))
            .GetComponent<MeshData>().TopologyOverride = PrimitiveType.TriangleList;
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        Assert.That(PixelsLike(ReadPicture("rays-panes.png"), IsGreen, 0, 1), Is.GreaterThan(3000), "in motion");
        RunFrame();
        Assert.That(PixelsLike(ReadPicture("rays-panes-rest.png"), IsGreen, 0, 1), Is.GreaterThan(3000), "at rest");
    }

    // What lies infinitely far has no place on a flat view, and so nowhere to come from.
    [Test]
    public void AFlatView_IsClearInMotion()
    {
        _output.Camera.ProjectionType = CameraProjectionType.Ortho;
        _output.Camera.OrthoScale = new Vector2F(Size / 4f);
        AddBox(new Vector3<double>(1.5, 1.5, 0.1), new WorldPosition(0, 0, 0), Glowing(1, 0, 0));
        var eye = new WorldPosition(0, 0, -4);
        StartMoving(eye);
        byte[] picture = [];
        for (var frame = 1; frame < 10; frame++)
        {
            LookAhead(eye + new Vector3<double>(0.01 * frame, 0, 0));
            RunFrame();
            Assert.That(ReadAll<Half>("Motion of rays").All(Half.IsFinite), $"frame {frame}");
            picture = ReadPicture("rays-flat.png");
        }

        _processor.Display = Engine.EntityServices.ViewDisplay.Shaded;
        RunFrame();
        Assert.That(PixelsLike(picture, IsRed, 0, 1), Is.GreaterThan(10000));
        Assert.That(PixelsApart(picture, ReadPicture("rays-flat-usual.png"), 40), Is.LessThan(700));
    }

    // Noisy, as with no denoiser, and clear once there is memory.
    [Test]
    public void AMovingScene_IsDrawn_WhereThereIsNoMemoryToClearIt()
    {
        AddBox(new Vector3<double>(1.5, 1.5, 0.1), new WorldPosition(0, 0, 0), Glowing(1, 0, 0));
        var eye = new WorldPosition(0, 0, -4);
        var card = _output.GraphicsDevice.MainDevice;
        // All that the frame needs otherwise is there.
        Draw(eye, WorldPosition.Zero, frames: 4);
        // Some of its targets are made, and the next is refused.
        MoveUntil(() =>
        {
            card.RefuseMemory(1, 3);
            return FindTextures("Light of rays").Any();
        }, eye);
        card.RefuseMemory(0);
        Assert.That(IsCleared(), Is.False);
        Assert.That(PixelsLike(ReadPicture("rays-no-memory.png"), IsRed, 0, 1), Is.GreaterThan(10000));

        StartMoving(eye);
        Assert.That(PixelsLike(ReadPicture("rays-memory.png"), IsRed, 0, 1), Is.GreaterThan(10000));
    }

    // Until the denoiser, made aside, clears what is seen, and then for it to have a history.
    private void StartMoving(WorldPosition eye)
    {
        MoveUntil(IsCleared, eye);
        var frames = 0;
        MoveUntil(() => frames++ == 4, eye);
    }

    // Moves the eye a little to and fro, asked before each frame whether that is enough.
    private void MoveUntil(Func<bool> isEnough, WorldPosition eye)
    {
        if (!_output.GraphicsDevice.MainDevice.GraphicsAdapter.SupportsDenoising)
        {
            Assert.Ignore("This graphics card has no denoiser");
        }

        var waited = Stopwatch.StartNew();
        for (var frame = 0; !isEnough(); frame++)
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(30), "the denoiser is not made");
            LookAhead(eye + new Vector3<double>(0.001 * (frame % 2), 0, 0));
            RunFrame();
            Thread.Sleep(5);
        }
    }

    private void LookAhead(WorldPosition eye)
    {
        _output.Camera.Owner.Transform.Position = eye;
        _output.Camera.SetFreeLookAt(eye + new Vector3<double>(0, 0, 4));
    }

    private bool IsCleared() => FindTextures("Clean picture of rays").Any();

    private IEnumerable<ITexture> FindTextures(string name)
    {
        List<GraphicsResource> resources = [];
        _output.GraphicsDevice.CollectResources(resources);
        return resources.Where(resource => resource.Name == name && !resource.IsRetired).OfType<ITexture>();
    }

    private T[] ReadPixel<T>(string texture, uint column, uint row, int channels) where T : unmanaged
    {
        var first = (int)(row * RaysAcross + column) * channels;
        return ReadAll<T>(texture)[first..(first + channels)];
    }

    private T[] ReadAll<T>(string texture) where T : unmanaged
    {
        using var image = FindTextures(texture).Single().ToImage();
        return image.GetPixelBuffer(0, 0).GetPixels<T>();
    }

    // Where a place is on the view, in pixels of the rays.
    private Vector2F Projected(WorldPosition place)
    {
        var camera = _output.Camera;
        var seen = Vector4F.Transform(new Vector4F((place - camera.WorldPosition).As<float>(), 1),
            camera.ViewProjectionMatrix);
        return new Vector2F(seen.X / seen.W, seen.Y / seen.W) * (0.5f * RaysAcross);
    }

    // Gives the sun that shines in it.
    private Light MakeRoom()
    {
        Light(0.3f);
        var sun = AddSun().GetComponent<Light>();
        sun.IsWithShadows = true;
        AddBox(new Vector3<double>(8, 0.1, 8), new WorldPosition(0, 1, 0),
            new Material { DiffuseColor = new Vector4F(0.8f, 0.8f, 0.8f, 1) });
        AddBox(new Vector3<double>(1, 1.4, 1), new WorldPosition(-1, 0.25, 0.5),
            new Material { DiffuseColor = new Vector4F(0.8f, 0.2f, 0.1f, 1), Lighting = LightingModel.PBR });
        var ball = Add(new SphereShape { Tessellation = 48 },
            new Material { Lighting = LightingModel.PBR, MetallicFactor = 1, RoughnessFactor = 0.3f });
        ball.Transform.Position = new WorldPosition(0.8, 0.4, 0);
        return sun;
    }

    private static WorldPosition EyeInRoom(int frame) => new(-1.5 + 0.03 * frame, -1.6, -3.5);

    private static Mesh FlatWall()
    {
        var mesh = new Mesh()
            .SetPoints([
                new Vector3<double>(-1, -1, 0), new Vector3<double>(1, -1, 0), new Vector3<double>(1, 1, 0),
                new Vector3<double>(-1, 1, 0)
            ])
            .SetIndices([0, 1, 2, 0, 2, 3]);
        mesh.SetJointIndices(Array.ConvertAll(mesh.Points, _ => new Vector4F(0, 1, 0, 0)));
        mesh.SetJointWeights(Array.ConvertAll(mesh.Points, _ => new Vector4F(0, 1, 0, 0)));
        return mesh;
    }

    // The root of the mean square, as a share of white.
    private static double ErrorOf(byte[] picture, byte[] exact)
    {
        var sum = 0.0;
        for (var at = 0; at < picture.Length; at++)
        {
            sum += at % 4 == 3 ? 0 : Math.Pow((picture[at] - exact[at]) / 255.0, 2);
        }

        return Math.Sqrt(sum / (picture.Length / 4 * 3));
    }

    private static double MeanOf(byte[] picture) => picture.Average(value => value);
}
