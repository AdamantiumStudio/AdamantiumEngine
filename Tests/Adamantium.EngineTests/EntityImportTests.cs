using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Engine.Templates;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.EngineTests;

[TestFixture]
public class EntityImportTests
{
    [Test]
    public void NodeTransforms_AreApplied()
    {
        var scene = NewScene();
        var node = scene.CreateMesh(scene.Models, "node", "Node");
        node.Position = new Vector3F(0, 0, 100);
        node.Meshes.Add(Box(1));

        var model = Import(scene, WorldPosition.Zero);

        Assert.That(Find(model, node).Transform.Position, Is.EqualTo(new WorldPosition(0, 0, 100)));
    }

    [Test]
    public void Units_ScaleTheModelOnce()
    {
        var scene = NewScene();
        scene.Units.Value = 0.01f;
        var group = scene.CreateMesh(scene.Models, "group", "Group");
        var inner = scene.CreateMesh(group, "inner", "Inner");
        var part = scene.CreateMesh(inner, "part", "Part");
        part.Meshes.Add(Box(1));

        var model = Import(scene, WorldPosition.Zero);

        Assert.That(ScaleAlongTheChain(Find(model, part)), Is.EqualTo(0.01f).Within(1e-6f));
    }

    [Test]
    public void PartsOfANode_DoNotRepeatItsTransform()
    {
        var scene = NewScene();
        var node = scene.CreateMesh(scene.Models, "node", "Node");
        node.Position = new Vector3F(0, 0, 100);
        node.Meshes.Add(Box(1));
        node.Meshes.Add(Box(1));

        var model = Import(scene, WorldPosition.Zero);

        var parts = Find(model, node).Dependencies;
        Assert.That(parts.Count, Is.EqualTo(2));
        Assert.That(parts.All(p => p.Transform.Position == WorldPosition.Zero), Is.True);
    }

    // A part's id comes from the model root's and the part's path: made again, the same; in another copy, another.
    [Test]
    public void APartsId_IsTheSameEachTimeTheModelIsMade_AndAnotherCopysDiffers()
    {
        var scene = NewScene();
        var node = scene.CreateMesh(scene.Models, "node", "Wheel");
        node.Meshes.Add(Box(1));
        node.Meshes.Add(Box(1));
        scene.CreateMesh(scene.Models, "node2", "Wheel").Meshes.Add(Box(1));
        var uid = (UInt128)0x5EED;

        var first = new EntityImportTemplate(scene, null, WorldPosition.Zero).Build(new Entity(null, "Car", uid));
        var again = new EntityImportTemplate(scene, null, WorldPosition.Zero).Build(new Entity(null, "Car", uid));
        var other = new EntityImportTemplate(scene, null, WorldPosition.Zero).Build(new Entity(null, "Car", uid + 1));

        var ids = new List<UInt128>();
        first.TraverseInDepth(part => ids.Add(part.Uid));
        var idsAgain = new List<UInt128>();
        again.TraverseInDepth(part => idsAgain.Add(part.Uid));
        var idsOther = new List<UInt128>();
        other.TraverseInDepth(part => idsOther.Add(part.Uid));
        var wheel = first.Dependencies.Last(part => part.Name == "Wheel");

        Assert.Multiple(() =>
        {
            Assert.That(idsAgain, Is.EqualTo(ids));
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Count), "every part its own");
            Assert.That(idsOther.Skip(1).Intersect(ids), Is.Empty);
            Assert.That(wheel.Uid, Is.EqualTo(ModelPartPath.UidOf(uid, ModelPartPath.Of(first, wheel))));
        });
    }

    // Exported again with one more wheel after the others, the model's parts are made in the file's order: the wheels it
    // had keep their ids.
    [Test]
    public void APartAddedAfterItsNamesakes_LeavesTheirIds()
    {
        var uid = (UInt128)0xCA7;
        var before = Wheels(2, uid);
        var after = Wheels(3, uid);

        Assert.Multiple(() =>
        {
            Assert.That(after.Take(2), Is.EqualTo(before));
            Assert.That(after[2], Is.Not.AnyOf(before[0], before[1]));
        });
    }

    private static List<UInt128> Wheels(int count, UInt128 uid)
    {
        var scene = NewScene();
        for (var i = 0; i < count; i++)
        {
            scene.CreateMesh(scene.Models, "wheel" + i, "Wheel").Meshes.Add(Box(1));
        }

        var model = new EntityImportTemplate(scene, null, WorldPosition.Zero).Build(new Entity(null, "Car", uid));
        return model.Dependencies.Where(part => part.Name == "Wheel").Select(part => part.Uid).ToList();
    }

    [Test]
    public void AnEmptyNode_DoesNotStopTheImport()
    {
        var scene = NewScene();
        scene.CreateMesh(scene.Models, "part", "Part").Meshes.Add(Box(1));
        scene.CreateMesh(scene.Models, "empty", "Empty");

        Assert.That(Import(scene, WorldPosition.Zero), Is.Not.Null);
    }

    // As the file has it: the model's own origin lands where it is placed, and its position reads that; the geometry
    // stays where its author put it about the origin - here five units off, 500 centimeters - not moved to its center.
    [Test]
    public void TheModelsOrigin_LandsWhereItIsPlaced_AsTheFileHasIt()
    {
        var scene = NewScene();
        scene.Units.Value = 0.01f;
        scene.CreateMesh(scene.Models, "part", "Part").Meshes.Add(Box(1, 500));

        var model = Import(scene, new WorldPosition(0, 0, 5));

        Assert.Multiple(() =>
        {
            Assert.That(model.Transform.Position, Is.EqualTo(new WorldPosition(0, 0, 5)));
            Assert.That((model.GetCenterAbsolute().OffsetFrom(WorldPosition.Zero) - new Vector3F(0, 0, 5)).Length(), Is.EqualTo(5f).Within(1e-3f));
        });
    }

    [Test]
    public void ARootMovedInItsFile_IsPlacedFromThere_AndTurnsAboutItsOrigin()
    {
        var scene = NewScene();
        scene.Models.Position = new Vector3F(1, 2, 3);
        scene.CreateMesh(scene.Models, "part", "Part").Meshes.Add(Box(1, 500));

        var model = Import(scene, new WorldPosition(0, 0, 5));
        model.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(70)).As<double>();

        Assert.Multiple(() =>
        {
            Assert.That(model.Transform.Position, Is.EqualTo(new WorldPosition(1, 2, 8)));
            var origin = model.Transform.GetWorldMatrixF(WorldPosition.Zero).TranslationVector;
            Assert.That((origin - new Vector3F(1, 2, 8)).Length(), Is.LessThan(1e-4f),
                "the origin holds still as the model turns");
        });
    }

    [Test]
    public void EveryPart_TurnsAboutItsOwnCenter()
    {
        var scene = NewScene();
        var part = scene.CreateMesh(scene.Models, "part", "Part");
        part.Meshes.Add(Box(1, 500));
        scene.CreateMesh(scene.Models, "other", "Other").Meshes.Add(Box(1));
        var model = Import(scene, WorldPosition.Zero);
        var entity = Find(model, part);
        var before = entity.GetCenterAbsolute().OffsetFrom(WorldPosition.Zero);

        entity.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(40)).As<double>();

        Assert.That((entity.GetCenterAbsolute().OffsetFrom(WorldPosition.Zero) - before).Length(), Is.LessThan(1e-3f));
    }

    [Test]
    public void ModelRoot_GetsNoColliderOfItsOwnYetMeasuresAllItsParts()
    {
        var scene = NewScene();
        var left = scene.CreateMesh(scene.Models, "left", "Left");
        left.Position = new Vector3F(-3, 0, 0);
        left.Meshes.Add(Box(1));
        var right = scene.CreateMesh(scene.Models, "right", "Right");
        right.Position = new Vector3F(3, 0, 0);
        right.Meshes.Add(Box(1));

        var model = Import(scene, new WorldPosition(0, 0, 5));

        Assert.Multiple(() =>
        {
            Assert.That(model.GetComponent<Collider>(), Is.Null, "a collider is the physics' and picking's, not a size");
            Assert.That(Find(model, left).GetComponent<Collider>(), Is.Not.Null);
            Assert.That(model.GetDiameter(), Is.EqualTo(8).Within(1e-4), "from the left part's far side to the right's");
            Assert.That((model.GetCenterAbsolute().OffsetFrom(WorldPosition.Zero) - new Vector3F(0, 0, 5)).Length(), Is.LessThan(1e-4f));
        });
    }

    [Test]
    public void EditsOfTheModel_GiveItsPartsTheirCollidersAndBodies()
    {
        var scene = NewScene();
        scene.CreateMesh(scene.Models, "ball", "Ball").Meshes.Add(Box(1));
        scene.CreateMesh(scene.Models, "ghost", "Ghost").Meshes.Add(Box(1));
        scene.CreateMesh(scene.Models, "crate", "Crate").Meshes.Add(Box(1));
        scene.Edits = new ModelEdits();
        scene.Edits.Parts[""] = new PartEdits
        {
            Body = new BodyEdits { Mass = 900, MaterialPath = "Materials/Rubber.aphysmat", Layer = "Debris" }
        };
        scene.Edits.Parts["Ball"] = new PartEdits
        {
            Collider = ColliderKind.Sphere, ColliderTraits = new ColliderTraits { IsTrigger = true, Layer = "Ghosts" }
        };
        scene.Edits.Parts["Ghost"] = new PartEdits { Collider = ColliderKind.None };
        scene.Edits.Parts["Gone"] = new PartEdits { Collider = ColliderKind.Capsule };

        var model = Import(scene, WorldPosition.Zero);

        Assert.Multiple(() =>
        {
            var body = model.GetComponent<RigidBody>();
            Assert.That(body, Is.Not.Null);
            Assert.That(body.Mass, Is.EqualTo(900));
            Assert.That(body.MaterialPath, Is.EqualTo("Materials/Rubber.aphysmat"));
            Assert.That(body.Layer, Is.EqualTo("Debris"));
            var ball = model.Dependencies.First(part => part.Name == "Ball");
            Assert.That(ball.GetComponents<Collider>(), Has.Length.EqualTo(1));
            Assert.That(ball.GetComponent<Collider>(), Is.InstanceOf<SphereCollider>());
            Assert.That(ball.GetComponent<Collider>().IsTrigger, Is.True);
            Assert.That(ball.GetComponent<Collider>().Layer, Is.EqualTo("Ghosts"));
            Assert.That(ball.GetComponent<Collider>().Bounds.Radius, Is.GreaterThan(0), "fitted to its mesh");
            Assert.That(model.Dependencies.First(part => part.Name == "Ghost").GetComponent<Collider>(), Is.Null);
            Assert.That(model.Dependencies.First(part => part.Name == "Crate").GetComponent<Collider>(),
                Is.InstanceOf<BoxCollider>(), "a part without edits keeps the import's box");
        });
    }

    [Test]
    public void EditsOfTheModel_StandItsPlatesUnderTheirParts()
    {
        var scene = NewScene();
        scene.CreateMesh(scene.Models, "ball", "Ball").Meshes.Add(Box(1));
        var edits = new ControlsPlaceEdits
        {
            Position = new Vector3F(0, -2, 0), Rotation = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, 0.5f)
        };
        scene.Edits = new ModelEdits();
        scene.Edits.Parts["Ball"] = new PartEdits { ControlsPlaces = new() { ["Game.SpeedPlate"] = edits } };

        var model = Import(scene, WorldPosition.Zero);

        var place = ControlsPlace.Find(model.Dependencies.First(part => part.Name == "Ball"), "Game.SpeedPlate");
        Assert.Multiple(() =>
        {
            Assert.That(place, Is.Not.Null);
            Assert.That(ControlsPlace.EditsOf(place), Is.EqualTo(edits));
            Assert.That(ModelPartPath.Find(model, "Ball"), Is.SameAs(place.Owner), "the part keeps its path");
        });
    }

    [Test]
    public void EditsAskingForACylinderOrAHull_GiveThePartThatCollider()
    {
        var scene = NewScene();
        scene.CreateMesh(scene.Models, "wheel", "Wheel").Meshes.Add(Box(1));
        scene.CreateMesh(scene.Models, "rock", "Rock").Meshes.Add(Box(1));
        scene.Edits = new ModelEdits();
        scene.Edits.Parts["Wheel"] = new PartEdits { Collider = ColliderKind.Cylinder };
        scene.Edits.Parts["Rock"] = new PartEdits { Collider = ColliderKind.ConvexHull };

        var model = Import(scene, WorldPosition.Zero);

        Assert.Multiple(() =>
        {
            var wheel = model.Dependencies.First(part => part.Name == "Wheel").GetComponent<Collider>();
            Assert.That(wheel, Is.InstanceOf<CylinderCollider>());
            Assert.That(((CylinderCollider)wheel).Radius, Is.GreaterThan(0), "fitted to its mesh");
            var rock = model.Dependencies.First(part => part.Name == "Rock").GetComponent<Collider>();
            Assert.That(rock, Is.InstanceOf<ConvexHullCollider>());
            Assert.That(((ConvexHullCollider)rock).Hull, Is.Not.Null);
        });
    }

    // Sizes saved for a part give its collider them, the import's box or the kind asked for; a hull keeps its mesh's hull.
    [Test]
    public void EditsSizingACollider_GiveThePartsColliderThoseSizes()
    {
        var scene = NewScene();
        scene.CreateMesh(scene.Models, "crate", "Crate").Meshes.Add(Box(1));
        scene.CreateMesh(scene.Models, "wheel", "Wheel").Meshes.Add(Box(1));
        scene.CreateMesh(scene.Models, "rock", "Rock").Meshes.Add(Box(1));
        scene.Edits = new ModelEdits();
        scene.Edits.Parts["Crate"] = new PartEdits
        {
            ColliderShape = new ColliderShapeEdits { IsFitted = false, Size = new Vector3F(3), Position = new Vector3F(0, -1, 0) }
        };
        scene.Edits.Parts["Wheel"] = new PartEdits
        {
            Collider = ColliderKind.Cylinder,
            ColliderShape = new ColliderShapeEdits { IsFitted = false, Radius = 2, Height = 0.5f, Axis = ColliderAxis.X }
        };
        scene.Edits.Parts["Rock"] = new PartEdits
        {
            Collider = ColliderKind.ConvexHull, ColliderShape = new ColliderShapeEdits { IsFitted = false, Position = new Vector3F(1, 0, 0) }
        };

        var model = Import(scene, WorldPosition.Zero);

        Assert.Multiple(() =>
        {
            var crate = (BoxCollider)model.Dependencies.First(part => part.Name == "Crate").GetComponent<Collider>();
            Assert.That(crate.Size, Is.EqualTo(new Vector3F(3)));
            Assert.That(crate.Position, Is.EqualTo(new Vector3F(0, -1, 0)));
            Assert.That(crate.IsFitted, Is.False);
            var wheel = (CylinderCollider)model.Dependencies.First(part => part.Name == "Wheel").GetComponent<Collider>();
            Assert.That(wheel.Radius, Is.EqualTo(2f));
            Assert.That(wheel.Height, Is.EqualTo(0.5f));
            Assert.That(wheel.Axis, Is.EqualTo(ColliderAxis.X));
            var rock = (ConvexHullCollider)model.Dependencies.First(part => part.Name == "Rock").GetComponent<Collider>();
            Assert.That(rock.Hull, Is.Not.Null, "the mesh's hull, placed by hand");
            Assert.That(rock.Position, Is.EqualTo(new Vector3F(1, 0, 0)));
        });
    }

    [Test]
    public void ABodyEditThisEngineCannotRead_IsLeftOut()
    {
        var scene = NewScene();
        scene.CreateMesh(scene.Models, "crate", "Crate").Meshes.Add(Box(1));
        scene.Edits = new ModelEdits();
        scene.Edits.Parts["Crate"] = new PartEdits { Body = new BodyEdits { Kind = (Adamantium.DarkMatter.BodyKind)7 } };
        scene.Edits.Parts[""] = new PartEdits { Body = new BodyEdits { Mass = float.NaN } };

        var model = Import(scene, WorldPosition.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(model, Is.Not.Null);
            Assert.That(model.GetComponent<RigidBody>(), Is.Null);
            Assert.That(model.Dependencies.First(part => part.Name == "Crate").GetComponent<RigidBody>(), Is.Null);
        });
    }

    [Test]
    public void NodePlacement_IsPreserved()
    {
        var scene = NewScene();
        var turned = scene.CreateMesh(scene.Models, "turned", "Turned");
        turned.Position = new Vector3F(10, 0, 0);
        turned.Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(90));
        turned.Meshes.Add(Box(1, 0, 5));
        var still = scene.CreateMesh(scene.Models, "still", "Still");
        still.Meshes.Add(Box(1));

        var model = Import(scene, WorldPosition.Zero);

        var expected = Vector3F.TransformCoordinate(new Vector3F(0, 0, 5),
            Matrix4x4.CreateFromQuaternion<float>(turned.Rotation) * Matrix4x4.CreateTranslation<float>(turned.Position));
        var apart = (Find(model, turned).GetCenterAbsolute() - Find(model, still).GetCenterAbsolute()).As<float>();
        Assert.That((apart - expected).Length(), Is.LessThan(1e-3f));
    }

    [Test]
    public void SpecularColor_IsCarried()
    {
        var scene = NewScene();
        var specular = new Vector4F(0.25f, 0.5f, 0.75f, 1);
        scene.Materials.Add("shiny", new SceneData.Material { ID = "shiny", SpecularColor = specular });
        var box = Box(1);
        box.MaterialID = "shiny";
        var part = scene.CreateMesh(scene.Models, "part", "Part");
        part.Meshes.Add(box);

        var model = Import(scene, WorldPosition.Zero);

        Assert.That(Find(model, part).GetComponent<Material>().SpecularColor, Is.EqualTo(specular));
    }

    [Test]
    public void ADiffuseGivenAsATexture_LeavesTheMaterialItsOpaqueGray()
    {
        var scene = NewScene();
        scene.Images.Add("paint", new SceneData.Image("paint", "no such paint.png"));
        scene.Materials.Add("painted", new SceneData.Material { ID = "painted", DiffuseMap = "paint" });
        var box = Box(1);
        box.MaterialID = "painted";
        var part = scene.CreateMesh(scene.Models, "part", "Part");
        part.Meshes.Add(box);

        var model = Import(scene, WorldPosition.Zero);

        Assert.That(Find(model, part).GetComponent<Material>().DiffuseColor, Is.EqualTo(Material.DefaultDiffuseColor));
    }

    [Test]
    public void APbrMaterial_IsCarried_AndAnImageInsideIsNamedByItsModel()
    {
        var scene = NewScene();
        scene.Source = "Models/Robot/robot.glb";
        scene.Images.Add("image0", new SceneData.Image { ID = "image0", Data = [1, 2, 3], MimeType = "image/png" });
        scene.Materials.Add("metal", new SceneData.Material
        {
            ID = "metal",
            DiffuseColor = new Vector4F(1, 1, 1, 1),
            DiffuseMap = "image0",
            MetallicFactor = 0.9f,
            RoughnessFactor = 0.2f,
            NormalMap = "image0",
            NormalScale = 0.5f,
            AlphaMode = AlphaMode.Mask,
            AlphaCutoff = 0.4f,
            Faces = MaterialFaces.Front
        });
        var box = Box(1);
        box.MaterialID = "metal";
        var part = scene.CreateMesh(scene.Models, "part", "Part");
        part.Meshes.Add(box);

        var material = Find(Import(scene, WorldPosition.Zero), part).GetComponent<Material>();

        Assert.Multiple(() =>
        {
            Assert.That(material.Lighting, Is.EqualTo(LightingModel.PBR), "a metal is lit physically");
            Assert.That(material.MetallicFactor, Is.EqualTo(0.9f));
            Assert.That(material.RoughnessFactor, Is.EqualTo(0.2f));
            Assert.That(material.NormalScale, Is.EqualTo(0.5f));
            Assert.That(material.AlphaMode, Is.EqualTo(AlphaMode.Mask));
            Assert.That(material.AlphaCutoff, Is.EqualTo(0.4f));
            Assert.That(material.Faces, Is.EqualTo(MaterialFaces.Front));
            Assert.That(material.TexturePath, Does.StartWith("Models/Robot/robot.glb#image0:"));
            Assert.That(material.NormalMapPath, Is.EqualTo(material.TexturePath));
        });
    }

    // The asset service keeps what it loaded by name: the model saved again with another picture inside must not get
    // the old picture's texture.
    [Test]
    public void AnImageInside_SavedAgainOtherwise_IsNamedOtherwise()
    {
        string PathFor(byte[] picture)
        {
            var scene = NewScene();
            scene.Source = "Models/Robot/robot.glb";
            scene.Images.Add("image0", new SceneData.Image { ID = "image0", Data = picture });
            scene.Materials.Add("skin", new SceneData.Material { ID = "skin", DiffuseMap = "image0" });
            var box = Box(1);
            box.MaterialID = "skin";
            var part = scene.CreateMesh(scene.Models, "part", "Part");
            part.Meshes.Add(box);
            return Find(Import(scene, WorldPosition.Zero), part).GetComponent<Material>().TexturePath;
        }

        Assert.Multiple(() =>
        {
            Assert.That(PathFor([1, 2, 3]), Is.EqualTo(PathFor([1, 2, 3])));
            Assert.That(PathFor([1, 2, 3]), Is.Not.EqualTo(PathFor([1, 2, 4])));
        });
    }

    [Test]
    public void AMaterialPointingAtAnImageThereIsNot_StillImports()
    {
        var scene = NewScene();
        scene.Materials.Add("lost", new SceneData.Material { ID = "lost", DiffuseMap = "nowhere" });
        var box = Box(1);
        box.MaterialID = "lost";
        var part = scene.CreateMesh(scene.Models, "part", "Part");
        part.Meshes.Add(box);

        var material = Find(Import(scene, WorldPosition.Zero), part).GetComponent<Material>();

        Assert.That(material.TexturePath, Is.Null);
    }

    [Test]
    public void ADiffuseColor_IsCarried()
    {
        var scene = NewScene();
        var diffuse = new Vector4F(0.5f, 0.25f, 0, 1);
        scene.Materials.Add("red", new SceneData.Material { ID = "red", DiffuseColor = diffuse });
        var box = Box(1);
        box.MaterialID = "red";
        var part = scene.CreateMesh(scene.Models, "part", "Part");
        part.Meshes.Add(box);

        var model = Import(scene, WorldPosition.Zero);

        Assert.That(Find(model, part).GetComponent<Material>().DiffuseColor, Is.EqualTo(diffuse));
    }

    private static SceneData NewScene()
    {
        var scene = new SceneData();
        scene.Models = scene.CreateMesh(null, "", "Model");
        return scene;
    }

    private static Entity Import(SceneData scene, WorldPosition at)
    {
        return new EntityImportTemplate(scene, null, at).Build(new Entity());
    }

    private static Mesh Box(double half, double offsetY = 0, double offsetZ = 0)
    {
        return new Mesh(PrimitiveType.TriangleList).SetPoints(
        [
            new Vector3<double>(-half, offsetY - half, offsetZ - half), new Vector3<double>(half, offsetY + half, offsetZ + half)
        ]);
    }

    private static Entity Find(Entity root, SceneData.Model node)
    {
        Entity found = null;
        root.TraverseInDepth(current =>
        {
            if (current.Name == node.Name)
            {
                found = current;
            }
        });
        return found;
    }

    private static float ScaleAlongTheChain(Entity entity)
    {
        var scale = 1f;
        for (var at = entity; at != null; at = at.Owner)
        {
            scale *= at.Transform.Scale.X;
        }

        return scale;
    }
}
