extern alias engine;
using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

public partial class ForwardPlusLightingTests
{
    private const int BallCuts = 48;
    private const int Turns = 60;

    // The opaque surfaces leave their depth before they are shaded, and are shaded only where they are at that depth: a
    // place worked out a hair apart by the two would leave the ball in holes, black here, or show the glow of its inside.
    [Test]
    public void ABallFinelyCut_IsShadedWhole_AtEveryTurn([Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting,
        [Values(false, true)] bool skinned)
    {
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(2, -3, -4);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var ball = Ball("Ball", 1.5f, Vector3F.UnitY, lighting, skinned);
        Ball("Inside", 1.45f, Vector3F.UnitX, lighting, skinned);

        for (var turn = 0; turn < Turns; turn++)
        {
            ball.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(
                Vector3F.Normalize(new Vector3F(1f, 2f, 3f)), 0.37f * turn).As<double>();
            RunFrame();
            RunFrame();
            RunFrame();
            var pixels = Pixels(_output.ReadFrame(), $"forward-plus-ball-{lighting}-{skinned}.png");
            var center = PixelStart(_output.Camera, WorldPosition.Zero) / 4;
            var bad = 0;
            // Well inside the ball, over a hundred pixels across here.
            for (var y = -40; y <= 40; y++)
            {
                for (var x = -40; x <= 40; x++)
                {
                    var at = (center + y * (int)Size + x) * 4;
                    if (x * x + y * y <= 1600 && (pixels[at + 1] < 200 || pixels[at] > 90 || pixels[at + 2] > 90))
                    {
                        bad++;
                    }
                }
            }

            Assert.That(bad, Is.Zero, $"pixels not the ball's own green, at turn {turn}");
        }
    }

    private Entity Ball(string name, float radius, Vector3F glow, LightingModel lighting, bool skinned)
    {
        var points = new List<Vector3<double>>();
        var indices = new List<int>();
        for (var row = 0; row <= BallCuts; row++)
        {
            for (var column = 0; column <= BallCuts; column++)
            {
                var (sinDown, cosDown) = Math.SinCos(Math.PI * row / BallCuts);
                var (sinRound, cosRound) = Math.SinCos(2 * Math.PI * column / BallCuts);
                points.Add(new Vector3<double>(sinDown * cosRound, cosDown, sinDown * sinRound) * radius);
                if (row == BallCuts || column == BallCuts)
                {
                    continue;
                }

                var at = row * (BallCuts + 1) + column;
                indices.AddRange([at, at + 1, at + BallCuts + 1, at + BallCuts + 1, at + 1, at + BallCuts + 2]);
            }
        }

        var entity = new Entity(null, name);
        var mesh = new Mesh(PrimitiveType.TriangleList);
        mesh.SetPoints([.. points]).SetIndices([.. indices]);
        if (skinned)
        {
            var joints = new Vector4F[points.Count];
            var weights = new Vector4F[points.Count];
            Array.Fill(weights, Vector4F.UnitX);
            mesh.SetJointIndices(joints);
            mesh.SetJointWeights(weights);
            var skin = new Skin();
            skin.Joints.Add(new Entity(entity, "Joint"));
            skin.InverseBindMatrices.Add(Matrix4x4F.Identity);
            entity.AddComponent(skin);
        }

        entity.AddComponent(new MeshData { Mesh = mesh, RenderMode = skinned ? MeshRenderMode.Skinned : MeshRenderMode.Static });
        entity.AddComponent(new Material { Lighting = lighting, Emission = new Vector4F(glow, 0f) });
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return entity;
    }
}
