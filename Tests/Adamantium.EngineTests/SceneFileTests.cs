using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core.Models;
using CameraProjectionType = Adamantium.ECS.Components.CameraProjectionType;
using CameraType = Adamantium.Graphics.Core.CameraType;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A scene file read back is the scene written: every section, the ids that tie entries together, the values
/// of components whose code is not loaded; a file of a later version is refused.</summary>
[TestFixture]
public class SceneFileTests
{
    private static readonly UInt128 Hangar = UInt128.Parse("7f3a0000000000000000000000000002", NumberStyles.HexNumber);
    private static readonly UInt128 Robot = new(0x1234_5678_9abc_def0, 0x0fed_cba9_8765_4321);

    private static SceneFile Sample()
    {
        var scene = new SceneFile();
        scene.Models.Add(new SceneModel
        {
            Uid = Robot, Name = "Robot", Asset = "Models/Robot/robot.glb",
            Position = new WorldPosition(4, 0, -2.5), Rotation = new Quaternion<double>(0, 0.7071, 0, 0.7071),
            Scale = new Vector3F(2, 2, 2)
        });
        scene.Models.Add(new SceneModel { Uid = Hangar, Name = "Hangar", Asset = "Models/Hangar/hangar.fbx" });
        scene.Lights.Add(new SceneLight
        {
            Uid = 10, Name = "Hangar lamp", Type = LightType.Spot, Parent = Hangar,
            Position = new WorldPosition(0, 6, 0), Color = new Vector3F(1, 0.9f, 0.8f), Intensity = 3, Range = 15,
            InnerSpotAngle = 20, OuterSpotAngle = 35, Shadows = true, SourceRadius = 0.2f, SourceAngle = 2
        });
        scene.Cameras.Add(new SceneCamera
        {
            Uid = 20, Name = "Map", Projection = CameraProjectionType.Ortho, OrthoScale = new Vector2F(40, 30),
            Near = 1, Far = 500, Type = CameraType.ThirdPersonLocked, Parent = Robot, Distance = 7.5,
            ReturnsOnItsOwn = false
        });
        scene.Markers.Add(new SceneMarker { Uid = 40, Name = "Props", Kind = SceneMarkerKind.Group });
        var floor = new SceneShape
        {
            Uid = 50, Name = "Floor", Type = "Adamantium.ECS.Components.CubeShape", Color = new Vector4F(0.2f, 0.4f, 0.6f, 1),
            Scale = new Vector3F(20, 1, 20)
        };
        floor.Values.Add(new SceneValue("Size", "1, 0.1, 1"));
        scene.Shapes.Add(floor);
        scene.SpawnPoints.Add(new SceneSpawnPoint
            { Uid = 30, Name = "Player start", Position = new WorldPosition(0, 0, 5) });
        var patrol = new SceneComponent { On = Robot, Type = "Game.Patrol" };
        patrol.Values.Add(new SceneValue("Speed", "2"));
        patrol.Values.Add(new SceneValue("Route", "A, B, C"));
        scene.Components.Add(patrol);
        return scene;
    }

    private static SceneFile WriteAndRead(SceneFile scene)
    {
        using var stream = new MemoryStream();
        scene.Write(stream);
        stream.Position = 0;
        return SceneFile.Read(stream);
    }

    private static string Text(SceneFile scene)
    {
        using var stream = new MemoryStream();
        scene.Write(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The environment is read back as written.
    [Test]
    public void TheEnvironment_IsReadBack()
    {
        var scene = new SceneFile
        {
            Environment = new SceneEnvironmentEntry
            {
                Time = 1 / 3d, HighDynamicRange = true, Exposure = 0.5f, HasTracedReflections = true,
                AmbientColor = new Vector3F(1, 0.5f, 0.25f), AmbientIntensity = 0.3f,
                BackgroundColor = new Vector3F(0.1f, 0.2f, 0.3f), HasOwnGravity = true,
                Gravity = new Vector3F(0, 1.62f, 0)
            }
        };

        Assert.That(WriteAndRead(scene).Environment, Is.EqualTo(scene.Environment));
    }

    // The HUD the scene starts with is read back as written; a scene with none writes none.
    [Test]
    public void TheScenesHud_IsReadBack_AndOneWithNoneWritesNone()
    {
        var scene = new SceneFile { Hud = "Drive.GameHud" };

        Assert.Multiple(() =>
        {
            Assert.That(WriteAndRead(scene).Hud, Is.EqualTo("Drive.GameHud"));
            Assert.That(WriteAndRead(new SceneFile()).Hud, Is.Null);
        });
    }

    // A see-through shape keeps how its alpha counts; an opaque one, the default, writes nothing of it.
    [Test]
    public void AShapesAlphaMode_IsReadBack_AndAnOpaqueOneWritesNone()
    {
        var scene = Sample();
        var glass = new SceneShape
        {
            Uid = 51, Name = "Glass", Type = "Adamantium.ECS.Components.SphereShape",
            Color = new Vector4F(0.6f, 0.8f, 1, 0.3f), AlphaMode = AlphaMode.Blend
        };
        scene.Shapes.Add(glass);
        scene.Shapes.Add(new SceneShape
        {
            Uid = 52, Name = "Masked", Type = "Adamantium.ECS.Components.CubeShape", AlphaMode = AlphaMode.Mask,
            AlphaCutoff = 0.8f, Faces = MaterialFaces.Front
        });

        var back = WriteAndRead(scene);

        Assert.Multiple(() =>
        {
            Assert.That(back.Shapes[2].Faces, Is.EqualTo(MaterialFaces.Front));
            Assert.That(back.Shapes[1].Faces, Is.EqualTo(MaterialFaces.Both), "both, the default, not written");
            Assert.That(Text(Sample()), Does.Not.Contain("Faces"));
            Assert.That((back.Shapes[2].AlphaMode, back.Shapes[2].AlphaCutoff), Is.EqualTo((AlphaMode.Mask, 0.8f)));
            Assert.That(back.Shapes[1].AlphaCutoff, Is.EqualTo(0.5f), "the default cutoff, not written");
            Assert.That(back.Shapes[1].AlphaMode, Is.EqualTo(AlphaMode.Blend));
            Assert.That(back.Shapes[1].Color, Is.EqualTo(new Vector4F(0.6f, 0.8f, 1, 0.3f)));
            Assert.That(back.Shapes[1].Values, Is.Empty, "AlphaMode is the entry's own, not a parameter of the shape");
            Assert.That(back.Shapes[0].AlphaMode, Is.EqualTo(AlphaMode.Opaque));
            Assert.That(Text(scene), Does.Contain("AlphaMode=\"Blend\""));
            Assert.That(Text(Sample()), Does.Not.Contain("AlphaMode"));
            Assert.That(Text(Sample()), Does.Not.Contain("AlphaCutoff"));
        });
    }

    // A shape lit physically is written with its metalness and roughness and read back; Blinn-Phong, fully rough and
    // not metallic, the defaults, write nothing - files from before read as they were drawn.
    [Test]
    public void AShapesLighting_IsReadBack_AndTheDefaultsWriteNone()
    {
        var scene = Sample();
        scene.Shapes.Add(new SceneShape
        {
            Uid = 51, Name = "Mirror", Type = "Adamantium.ECS.Components.SphereShape", Lighting = LightingModel.PBR,
            Metalness = 1, Roughness = 0.1f
        });

        var back = WriteAndRead(scene);

        Assert.Multiple(() =>
        {
            Assert.That((back.Shapes[1].Lighting, back.Shapes[1].Metalness, back.Shapes[1].Roughness),
                Is.EqualTo((LightingModel.PBR, 1f, 0.1f)));
            Assert.That(back.Shapes[1].Values, Is.Empty, "the entry's own, not parameters of the shape");
            Assert.That((back.Shapes[0].Lighting, back.Shapes[0].Metalness, back.Shapes[0].Roughness),
                Is.EqualTo((LightingModel.BlinnPhong, 0f, 1f)));
            Assert.That(Text(Sample()),
                Does.Not.Contain("Lighting").And.Not.Contain("Metalness").And.Not.Contain("Roughness"));
        });
    }

    // A disabled entry is written so and read back; an enabled one, the default, writes nothing of it.
    [Test]
    public void ACameraSeeingInfinitelyFar_IsReadBack()
    {
        var scene = new SceneFile();
        scene.Cameras.Add(new SceneCamera { Uid = 7, Name = "Eye" });

        Assert.That(WriteAndRead(scene).Cameras[0].Far, Is.EqualTo(float.PositiveInfinity));
    }

    [Test]
    public void ALightSwitchedOff_IsReadBack_ItsEntityLeftOn()
    {
        var scene = Sample();
        scene.Lights[0].IsLightEnabled = false;

        var lamp = WriteAndRead(scene).Lights[0];

        Assert.That((lamp.IsLightEnabled, lamp.IsEnabled), Is.EqualTo((false, true)));
        Assert.That(WriteAndRead(Sample()).Lights[0].IsLightEnabled, Is.True);
    }

    [Test]
    public void ADisabledEntry_IsReadBack_AndAnEnabledOneWritesNone()
    {
        var scene = Sample();
        scene.Shapes[0].IsEnabled = false;
        scene.Cameras[0].IsEnabled = false;

        var back = WriteAndRead(scene);

        Assert.Multiple(() =>
        {
            Assert.That(back.Shapes[0].IsEnabled, Is.False);
            Assert.That(back.Cameras[0].IsEnabled, Is.False);
            Assert.That(back.Models[0].IsEnabled, Is.True);
            Assert.That(Text(scene), Does.Contain("Enabled=\"false\""));
            Assert.That(Text(Sample()), Does.Not.Contain("Enabled"));
        });
    }

    // A body writes only what is not a new body's own, a collider its kind by name; an entry without them writes neither.
    [Test]
    public void ABodyAndACollider_AreReadBack_WritingOnlyWhatIsNotByDefault()
    {
        var scene = Sample();
        scene.Shapes[0].Body = new SceneBody
        {
            Kind = Adamantium.DarkMatter.BodyKind.Dynamic, Mass = 2.5f, MaterialPath = "Materials/Ice.aphysmat",
            CenterOfMass = new Vector3F(0, 0.5f, -1)
        };
        scene.Shapes[0].Collider = new SceneCollider
        {
            Kind = ColliderKind.Sphere, Traits = new ColliderTraits { IsTrigger = true, Layer = "Zones" }
        };
        scene.Markers[0].Body = new SceneBody { Kind = Adamantium.DarkMatter.BodyKind.Static };
        scene.Markers[0].Collider = new SceneCollider { Kind = ColliderKind.None };

        var back = WriteAndRead(scene);
        var text = Text(scene);

        Assert.Multiple(() =>
        {
            Assert.That(back.Shapes[0].Body.Mass, Is.EqualTo(2.5f));
            Assert.That(back.Shapes[0].Body.MaterialPath, Is.EqualTo("Materials/Ice.aphysmat"));
            Assert.That(back.Shapes[0].Body.CenterOfMass, Is.EqualTo(new Vector3F(0, 0.5f, -1)));
            Assert.That(back.Markers[0].Body.CenterOfMass, Is.Null, "not written, its colliders' middle");
            Assert.That(back.Shapes[0].Collider.Traits, Is.EqualTo(new ColliderTraits { IsTrigger = true, Layer = "Zones" }));
            Assert.That(back.Shapes[0].Body.Density, Is.EqualTo(new RigidBody().Density), "not written, read as a new body's");
            Assert.That(back.Shapes[0].Collider.Kind, Is.EqualTo(ColliderKind.Sphere));
            Assert.That(back.Markers[0].Body.Kind, Is.EqualTo(Adamantium.DarkMatter.BodyKind.Static));
            Assert.That(back.Markers[0].Collider.Kind, Is.EqualTo(ColliderKind.None));
            Assert.That(back.Models[0].Body, Is.Null);
            Assert.That(back.Models[0].Collider, Is.Null);
            Assert.That(text, Does.Contain("<Body Mass=\"2.5\" CenterOfMass=\"0, 0.5, -1\" Material=\"Materials/Ice.aphysmat\" />"),
                "Dynamic and the rest by default");
            Assert.That(text, Does.Contain("<Collider Kind=\"Sphere\" Trigger=\"true\" Layer=\"Zones\" />"));
            Assert.That(text, Does.Contain("<Collider Kind=\"None\" />"));
            Assert.That(Text(Sample()), Does.Not.Contain("<Body").And.Not.Contain("<Collider"));
            Assert.That(back.Shapes[0].Collider.Shape, Is.Null, "fitted as its template makes it");
        });
    }

    // A layer renamed: every entry's body and collider on it is on the new one, the others as they were.
    [Test]
    public void ALayerRenamed_IsRenamedInEveryBodyAndColliderOnIt()
    {
        var scene = Sample();
        scene.Shapes[0].Body = new SceneBody { Layer = "Ghosts" };
        scene.Shapes[0].Collider = new SceneCollider { Kind = ColliderKind.Box, Traits = new ColliderTraits { Layer = "Ghosts" } };
        scene.Markers[0].Body = new SceneBody { Layer = "Debris" };

        var namedBefore = scene.NamesLayer("Ghosts");
        scene.RenameLayer("Ghosts", "Spirits");

        Assert.Multiple(() =>
        {
            Assert.That(namedBefore, Is.True);
            Assert.That(scene.NamesLayer("Ghosts"), Is.False);
            Assert.That(scene.Shapes[0].Body.Layer, Is.EqualTo("Spirits"));
            Assert.That(scene.Shapes[0].Collider.Traits.Layer, Is.EqualTo("Spirits"));
            Assert.That(scene.Markers[0].Body.Layer, Is.EqualTo("Debris"));
        });
    }

    // An entry's joints are written each as an element of attributes, each only when it is not a new joint's own.
    [Test]
    public void Joints_AreReadBack_WritingOnlyWhatIsNotByDefault()
    {
        var scene = Sample();
        scene.Shapes[0].Joints =
        [
            new SceneJoint
            {
                Kind = Adamantium.DarkMatter.JointKind.Hinge, Connected = Robot, Anchor = new Vector3F(-0.5f, 0, 0),
                UsesLimits = true, LowerLimit = -45
            },
            new SceneJoint { Kind = Adamantium.DarkMatter.JointKind.Fixed }
        ];

        var text = Text(scene);
        var joints = WriteAndRead(scene).Shapes[0].Joints;
        var back = joints[0];

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain("<Joint ").And.Contain("Kind=\"Hinge\"").And.Contain("UsesLimits=\"true\"")
                .And.Contain("LowerLimit=\"-45\""));
            Assert.That(text, Does.Not.Contain("SpringDampingRatio").And.Not.Contain("Axis="), "defaults left out");
            Assert.That(joints, Has.Count.EqualTo(2));
            Assert.That(joints[^1].Kind, Is.EqualTo(Adamantium.DarkMatter.JointKind.Fixed));
            Assert.That(back.Kind, Is.EqualTo(Adamantium.DarkMatter.JointKind.Hinge));
            Assert.That(back.Connected, Is.EqualTo(Robot));
            Assert.That(back.Anchor, Is.EqualTo(new Vector3F(-0.5f, 0, 0)));
            Assert.That(back.LowerLimit, Is.EqualTo(-45));
            Assert.That(back.ToEdits()?.UsesLimits, Is.True);
        });
    }

    [Test]
    public void AColliderSizedByHand_IsReadBack_WritingOnlyWhatIsNotByDefault()
    {
        var sized = new ColliderShapeEdits
        {
            IsFitted = false, Position = new Vector3F(0, -1, 0), Size = new Vector3F(3, 1, 2), Axis = ColliderAxis.X
        };
        var scene = Sample();
        scene.Shapes[0].Collider = new SceneCollider { Kind = ColliderKind.Box, Shape = sized };
        scene.Markers[0].Collider = new SceneCollider { Kind = ColliderKind.Sphere, Shape = new ColliderShapeEdits { Scale = new Vector3F(2) } };

        var back = WriteAndRead(scene);
        var text = Text(scene);

        Assert.Multiple(() =>
        {
            Assert.That(back.Shapes[0].Collider.Shape, Is.EqualTo(sized));
            Assert.That(back.Markers[0].Collider.Shape, Is.EqualTo(new ColliderShapeEdits { Scale = new Vector3F(2) }));
            Assert.That(text, Does.Contain("<Collider Kind=\"Box\" Fitted=\"false\" Position=\"0, -1, 0\" Size=\"3, 1, 2\" Axis=\"X\" />"));
            Assert.That(text, Does.Contain("<Collider Kind=\"Sphere\" Scale=\"2, 2, 2\" />"));
        });
    }

    // A kind this engine does not know leaves that entry's body or collider out, not the whole scene.
    [Test]
    public void AKindNotKnown_LeavesOnlyThatOut()
    {
        var text = Text(Sample()).Replace("Name=\"Floor\"", "Name=\"Floor\"><Body Kind=\"Floating\" /><Collider Kind=\"Torus\" /></Shape><Shape Uid=\"99\" Name=\"Spare\"");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var back = SceneFile.Read(stream);

        Assert.Multiple(() =>
        {
            var floor = back.Shapes.First(shape => shape.Name == "Floor");
            Assert.That(floor.Body?.Kind, Is.Null);
            Assert.That(floor.Body?.ToEdits(), Is.Null);
            Assert.That(floor.Collider?.Kind, Is.Null);
            Assert.That(Text(back), Does.Contain("Kind=\"Floating\"").And.Contain("Kind=\"Torus\""), "written back as read");
        });
    }

    // The scene keeps its own id across saving; a new scene's file has none until its scene is saved.
    [Test]
    public void TheScenesId_IsReadBack_AndAFileWithoutOneHasNone()
    {
        var scene = Sample();
        scene.Uid = Robot;

        Assert.Multiple(() =>
        {
            Assert.That(WriteAndRead(scene).Uid, Is.EqualTo(Robot));
            Assert.That(Text(scene),
                Does.Contain($"<Scene Version=\"{SceneFile.FormatVersion}\" Uid=\"123456789abcdef00fedcba987654321\""));
            Assert.That(WriteAndRead(new SceneFile()).Uid, Is.Null);
            Assert.That(Text(new SceneFile()), Does.Not.Contain("Uid="));
        });
    }

    // The editor's section comes back as it was written, whatever is in it; a file without one has none.
    [Test]
    public void TheEditorsSection_IsReadBackAsWritten_AndAFileWithoutOneHasNone()
    {
        var document = new System.Xml.XmlDocument();
        document.LoadXml("<Editor><View Name=\"Top\" Position=\"0, -30, 0\" /><Selected Uid=\"1\" /></Editor>");
        var scene = Sample();
        scene.Editor = document.DocumentElement;

        var back = WriteAndRead(scene);

        Assert.Multiple(() =>
        {
            Assert.That(back.Editor?.OuterXml, Is.EqualTo(document.DocumentElement.OuterXml));
            Assert.That(Text(back), Is.EqualTo(Text(scene)), "saved again, the file is the same");
            Assert.That(back.Models, Has.Count.EqualTo(scene.Models.Count), "the scene itself unchanged");
            Assert.That(WriteAndRead(Sample()).Editor, Is.Null);
            Assert.That(Text(Sample()), Does.Not.Contain("<Editor"));
        });
    }

    [Test]
    public void AScene_ReadBack_IsTheSceneWritten()
    {
        var read = WriteAndRead(Sample());

        Assert.Multiple(() =>
        {
            var robot = read.Models[0];
            Assert.That(robot.Uid, Is.EqualTo(Robot));
            Assert.That(robot.Name, Is.EqualTo("Robot"));
            Assert.That(robot.Asset, Is.EqualTo("Models/Robot/robot.glb"));
            Assert.That(robot.Position, Is.EqualTo(new WorldPosition(4, 0, -2.5)));
            Assert.That(robot.Rotation, Is.EqualTo(new Quaternion<double>(0, 0.7071, 0, 0.7071)));
            Assert.That(robot.Scale, Is.EqualTo(new Vector3F(2, 2, 2)));
            Assert.That(robot.Parent, Is.Null);

            var hangar = read.Models[1];
            Assert.That(hangar.Rotation, Is.EqualTo(Quaternion<double>.Identity));
            Assert.That(hangar.Scale, Is.EqualTo(Vector3F.One));

            var lamp = read.Lights[0];
            Assert.That(lamp.Parent, Is.EqualTo(Hangar));
            Assert.That(lamp.Type, Is.EqualTo(LightType.Spot));
            Assert.That(lamp.Color, Is.EqualTo(new Vector3F(1, 0.9f, 0.8f)));
            Assert.That((lamp.Intensity, lamp.Range, lamp.InnerSpotAngle, lamp.OuterSpotAngle),
                Is.EqualTo((3f, 15f, 20f, 35f)));
            Assert.That((lamp.Shadows, lamp.SourceRadius, lamp.SourceAngle), Is.EqualTo((true, 0.2f, 2f)));

            var map = read.Cameras[0];
            Assert.That(map.Projection, Is.EqualTo(CameraProjectionType.Ortho));
            Assert.That(map.OrthoScale, Is.EqualTo(new Vector2F(40, 30)));
            Assert.That((map.Near, map.Far), Is.EqualTo((1f, 500f)));
            Assert.That((map.Type, map.Parent), Is.EqualTo((CameraType.ThirdPersonLocked, (UInt128?)Robot)));
            Assert.That(map.Distance, Is.EqualTo(7.5));
            Assert.That(map.ReturnsOnItsOwn, Is.False);

            Assert.That((read.Markers[0].Uid, read.Markers[0].Kind), Is.EqualTo(((UInt128)40, SceneMarkerKind.Group)));
            var floor = read.Shapes[0];
            Assert.That(floor.Type, Is.EqualTo("Adamantium.ECS.Components.CubeShape"));
            Assert.That(floor.Color, Is.EqualTo(new Vector4F(0.2f, 0.4f, 0.6f, 1)));
            Assert.That(floor.Scale, Is.EqualTo(new Vector3F(20, 1, 20)));
            Assert.That(floor.Values, Is.EqualTo(new[] { new SceneValue("Size", "1, 0.1, 1") }));

            Assert.That(read.SpawnPoints[0].Position, Is.EqualTo(new WorldPosition(0, 0, 5)));

            var patrol = read.Components[0];
            Assert.That(patrol.On, Is.EqualTo(Robot));
            Assert.That(patrol.Type, Is.EqualTo("Game.Patrol"));
            Assert.That(patrol.Values,
                Is.EqualTo(new[] { new SceneValue("Speed", "2"), new SceneValue("Route", "A, B, C") }));
        });
    }

    [Test]
    public void AComponentWhoseCodeIsNotLoaded_IsWrittenBackAsItWasRead()
    {
        const string text = """
            <Scene Version="1">
              <GameComponents>
                <GameComponent On="00000000000000000000000000000001" Type="SomeMod.Unknown" Glow="0, 1, 0" Mode="Pulse" />
              </GameComponents>
            </Scene>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var again = WriteAndRead(SceneFile.Read(stream));

        Assert.That(again.Components[0].Values,
            Is.EqualTo(new[] { new SceneValue("Glow", "0, 1, 0"), new SceneValue("Mode", "Pulse") }));
    }

    [Test]
    public void TheFormerGameComponentsSection_IsReadAsComponents_AndWrittenAsThem()
    {
        const string text = """
            <Scene Version="1">
              <GameComponents>
                <GameComponent On="00000000000000000000000000000001" Type="Game.Patrol" Speed="2" />
              </GameComponents>
              <Components>
                <Component On="00000000000000000000000000000002" Type="Game.Guard" />
              </Components>
            </Scene>
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        var read = SceneFile.Read(stream);
        var written = Text(read);

        Assert.Multiple(() =>
        {
            Assert.That(read.Components.Select(entry => entry.Type), Is.EquivalentTo(new[] { "Game.Patrol", "Game.Guard" }));
            Assert.That(written, Does.Contain("<Components>").And.Contain("Type=\"Game.Patrol\""));
            Assert.That(written, Does.Not.Contain("GameComponent"));
            Assert.That(written, Does.Contain($"Version=\"{SceneFile.FormatVersion}\""));
        });
    }

    [Test]
    public void TheFile_IsWrittenInTheInvariantCulture_WhateverTheCurrentOne()
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        try
        {
            var text = Text(Sample());

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("Position=\"4, 0, -2.5\""));
                Assert.That(WriteAndRead(Sample()).Models[0].Position, Is.EqualTo(new WorldPosition(4, 0, -2.5)));
            });
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }

    // An astronomical unit out and a nanometer on: past a double's digits, written and read back exactly.
    [Test]
    public void APositionFarOut_IsWrittenAndReadBack_ToTheNanometer()
    {
        var scene = new SceneFile();
        var far = WorldPosition.FromNanometers(
            Int128.Parse("149597870700000000001"), -1, Int128.Parse("1000000000000000000000000000000"));
        scene.Markers.Add(new SceneMarker { Uid = 1, Name = "Far", Position = far });

        var text = Text(scene);

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Contain(
                "Position=\"149597870700.000000001, -0.000000001, 1000000000000000000000\""));
            Assert.That(WriteAndRead(scene).Markers[0].Position, Is.EqualTo(far));
        });
    }

    [Test]
    public void WhatIsAsItIsByDefault_AndEmptySections_AreLeftOut()
    {
        var scene = new SceneFile();
        scene.Models.Add(new SceneModel { Uid = Hangar, Name = "Hangar", Asset = "Models/Hangar/hangar.fbx" });

        var text = Text(scene);

        Assert.Multiple(() =>
        {
            Assert.That(text, Does.Not.Contain("Rotation=").And.Not.Contain("Scale=").And.Not.Contain("Parent="));
            Assert.That(text, Does.Not.Contain("<Lights").And.Not.Contain("<Components").And.Not.Contain("<GameComponents"));
            Assert.That(text, Does.Not.Contain("xmlns"));
        });
    }

    [Test]
    public void AFileOfALaterVersion_IsRefused()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<Scene Version=\"{SceneFile.FormatVersion + 1}\" />"));

        var refusal = Assert.Throws<InvalidDataException>(() => SceneFile.Read(stream));
        Assert.That(refusal.Message, Does.Contain("version"));
    }

    [Test]
    public void SomethingElse_IsRefusedAsNoSceneFile()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("<Project Sdk=\"Microsoft.NET.Sdk\" />"));

        Assert.Throws<InvalidDataException>(() => SceneFile.Read(stream));
    }

    [Test]
    public void WritingToAPath_LeavesTheSceneAndNoWorkingFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SceneFileTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(folder, "Level1" + SceneFile.FileExtension);

            Sample().Write(path);

            Assert.Multiple(() =>
            {
                Assert.That(SceneFile.Read(path).Models, Has.Count.EqualTo(2));
                Assert.That(Directory.GetFiles(folder), Has.Length.EqualTo(1));
            });
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
