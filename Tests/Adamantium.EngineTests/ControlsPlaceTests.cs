using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Templates;
using Adamantium.Engine.Tools;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A plate's place: saved in its model's edits and stood under its part as the model is made; chosen in an
/// editor's view as an entity - by a click, by a frame - while its controls are pressed with Alt held.</summary>
[TestFixture]
public class ControlsPlaceTests
{
    private static readonly QuaternionF Turn = Quaternion.CreateFromAxisAngle(Vector3F.UnitY, 0.5f);

    [Test]
    public void AModelsEdits_KeepWhereItsPlatesStand()
    {
        var place = new ControlsPlaceEdits { Position = new Vector3F(1, -2, 3), Rotation = Turn };
        var edits = new ModelEdits();
        edits.Parts["Wheel"] = new PartEdits { ControlsPlaces = new() { ["Game.SpeedPlate"] = place } };
        edits.Parts["Body"] = new PartEdits { Collider = ColliderKind.Box };

        var back = ModelEditsSerializer.Deserialize(ModelEditsSerializer.Serialize(edits));

        Assert.Multiple(() =>
        {
            Assert.That(back.Parts["Wheel"].ControlsPlaces["Game.SpeedPlate"], Is.EqualTo(place));
            Assert.That(back.Parts["Body"].ControlsPlaces, Is.Null);
        });
    }

    [Test]
    public void APlateStood_FindsItsPlace_OrMakesIt_AndMovesItThere()
    {
        var part = new Entity(null, "Wheel");
        var first = ControlsPlace.Stand(part, "Game.SpeedPlate",
            new ControlsPlaceEdits { Position = new Vector3F(0, -1, 0) });
        var again = ControlsPlace.Stand(part, "Game.SpeedPlate",
            new ControlsPlaceEdits { Position = new Vector3F(2, 0, 0), Rotation = Turn });
        var other = ControlsPlace.Stand(part, "Game.NamePlate", new ControlsPlaceEdits());

        Assert.Multiple(() =>
        {
            Assert.That(again, Is.SameAs(first), "one place for each plate");
            Assert.That(other, Is.Not.SameAs(first));
            Assert.That(part.Dependencies, Has.Count.EqualTo(2));
            Assert.That(first.Owner, Is.SameAs(part));
            Assert.That(first.GetComponent<ControlsPlace>().Key, Is.EqualTo("Game.SpeedPlate"));
            Assert.That(first.Name, Is.EqualTo("SpeedPlate"), "named by the plate, without its namespace");
            Assert.That(ControlsPlace.MakeUnder(part, "Game.Plates+Inner").Name, Is.EqualTo("Inner"));
            Assert.That(first.GetComponent<ControlsPlace>().IsSaved, Is.True, "stood where the edits keep it");
            Assert.That(ControlsPlace.MakeUnder(part, "Game.Made").GetComponent<ControlsPlace>().IsSaved, Is.False);
            Assert.That(ControlsPlace.Find(part, "Game.SpeedPlate"), Is.SameAs(first));
            Assert.That(ControlsPlace.Find(part, "Game.Missing"), Is.Null);
            Assert.That(ControlsPlace.EditsOf(first),
                Is.EqualTo(new ControlsPlaceEdits { Position = new Vector3F(2, 0, 0), Rotation = Turn }));
        });
    }

    [Test]
    public void AClickOnAPlate_ChoosesItsEntity_BeforeTheSceneUnderIt()
    {
        var tools = Tools(out var camera, out var plate, out _);

        Assert.Multiple(() =>
        {
            Assert.That(tools.GetClickTarget(PickRay.FromCamera(camera, new Vector2F(110, 110))), Is.SameAs(plate));
            Assert.That(tools.GetClickTarget(PickRay.FromCamera(camera, new Vector2F(300, 300))), Is.Null);
        });
    }

    [Test]
    public void AFrame_TakesThePlatesInsideIt_AndACrossingOneThoseItTouches()
    {
        var tools = Tools(out var camera, out var plate, out _);
        var around = new List<Entity>();
        var touching = new List<Entity>();
        var crossing = new List<Entity>();

        tools.ChooseIn(camera, new ScreenFrame(new Vector2F(50, 50), new Vector2F(200, 200)), around);
        tools.ChooseIn(camera, new ScreenFrame(new Vector2F(150, 150), new Vector2F(200, 200)), touching);
        tools.ChooseIn(camera, new ScreenFrame(new Vector2F(200, 200), new Vector2F(150, 150)), crossing);

        Assert.Multiple(() =>
        {
            Assert.That(around, Is.EqualTo(new[] { plate }));
            Assert.That(touching, Is.Empty, "a frame drawn right takes only what is all inside it");
            Assert.That(crossing, Is.EqualTo(new[] { plate }));
        });
    }

    [Test]
    public void OverAPlate_AToolThatTransformsTakesThePress_TheSelectToolLeavesItToTheControls()
    {
        var tools = Tools(out _, out _, out var output);
        var over = new Vector2F(110, 110);

        tools.Tool = new SelectTool();
        var pressed = !tools.Covers(output, over);
        var changed = new List<bool>();
        foreach (PointerTool tool in new PointerTool[] { new MoveTool(), new RotationTool(), new ScaleTool(), new PivotTool() })
        {
            tools.Tool = tool;
            changed.Add(tools.Covers(output, over));
        }

        var beside = tools.Covers(output, new Vector2F(300, 300));

        Assert.Multiple(() =>
        {
            Assert.That(pressed, Is.True, "with the select tool the plate's controls are pressed");
            Assert.That(changed, Is.All.True, "a tool that changes takes the plate to change it");
            Assert.That(beside, Is.False);
        });
    }

    // A view whose plate stands for an entity over the pixels from 100 to 160.
    private static ToolsService Tools(out Camera camera, out Entity plate, out TestOutput output)
    {
        var universe = new TestUniverse();
        output = new TestOutput();
        universe.Add(output);
        universe.Satellites.Add(new Observatory(universe, universe.EntityWorld));
        var eye = new CameraTemplate().BuildEntity(null, "Eye", WorldPosition.Zero, Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        universe.EntityWorld.EntityManager.AddEntity(eye);
        camera = eye.GetComponent<Camera>();
        output.Camera = camera;
        plate = new Entity(null, "Game.SpeedPlate");
        universe.Satellites.Add<IControlsPicking>(new PlatesUnderPixels(plate, new Vector2F(100), new Vector2F(160)));
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        var tools = new ToolsService(universe.EntityWorld);
        tools.Initialize();
        tools.Update(new AppTime());
        return tools;
    }
}
