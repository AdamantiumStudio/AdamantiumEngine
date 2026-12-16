using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Templates;
using Adamantium.Engine.Tools;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>The orientation cube is drawn over the scene's controls, so it answers for the pointer there first: the tools
/// cover the cube's corner of the output, nothing else, and only on a camera it turns.</summary>
[TestFixture]
public class OrientationCubeTopLayerTests
{
    private TestOutput _output;
    private Camera _camera;
    private ToolsService _tools;

    [SetUp]
    public void ShowTheCube()
    {
        var universe = new TestUniverse();
        _output = new TestOutput();
        universe.Add(_output);
        universe.Satellites.Add(new Observatory(universe, universe.EntityWorld));
        var eye = new CameraTemplate().BuildEntity(null, "Eye", WorldPosition.Zero, Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        universe.EntityWorld.EntityManager.AddEntity(eye);
        _camera = eye.GetComponent<Camera>();
        _output.Camera = _camera;
        universe.EntityWorld.ForceUpdate();
        universe.Settle();
        _tools = new ToolsService(universe.EntityWorld);
        _tools.Initialize();
        _tools.AttachProcessor(new OrientationCube());
        _tools.Update(new AppTime());
    }

    [Test]
    public void TheCubesCorner_IsCovered_TheMiddleIsNot()
    {
        // The cube stands 120 points in from the top right corner.
        var cube = new Vector2F(_camera.Width - 120 * _camera.PixelsPerPoint, 120 * _camera.PixelsPerPoint);
        var middle = new Vector2F(_camera.Width / 2f, _camera.Height / 2f);

        Assert.Multiple(() =>
        {
            Assert.That(_tools.Covers(_output, cube, ModifierKeys.None), Is.True);
            Assert.That(_tools.Covers(_output, middle, ModifierKeys.None), Is.False);
        });
    }

    // An output switched to a camera the cube has not been placed for yet: it stands nowhere there until its next update,
    // so it covers nothing - not a cube at the screen's origin.
    [Test]
    public void OnACameraNotPlacedForYet_TheCubeCoversNothing()
    {
        var other = new CameraTemplate().BuildEntity(null, "Other", WorldPosition.Zero, Vector3<double>.ForwardLH,
            -Vector3<double>.Up, 800, 600, 0.1f, 1000f);
        _output.Camera = other.GetComponent<Camera>();

        var covered = false;
        for (var x = 0; x <= 200 && !covered; x += 10)
        {
            for (var y = 0; y <= 200 && !covered; y += 10)
            {
                covered = _tools.Covers(_output, new Vector2F(x, y), ModifierKeys.None);
            }
        }

        Assert.That(covered, Is.False);
    }

    // A locked camera is only looked through: the cube does not turn it, so it takes no press from the controls there.
    [Test]
    public void OnALockedCamera_TheCubeCoversNothing()
    {
        _camera.IsLocked = true;
        var cube = new Vector2F(_camera.Width - 120 * _camera.PixelsPerPoint, 120 * _camera.PixelsPerPoint);

        Assert.That(_tools.Covers(_output, cube, ModifierKeys.None), Is.False);
    }
}
