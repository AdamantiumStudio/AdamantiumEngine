using System.Diagnostics;
using Adamantium.Engine.Scenes;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Multiverse.Remote;
using NUnit.Framework;

namespace Adamantium.UniverseHost.Tests;

/// <summary>The universe host as the editor starts it: a process of its own, with no window, serving its viewer - the
/// test - which launches a scene with the game's code loaded by path.</summary>
[TestFixture]
public class UniverseHostTests
{
    private const string Scene = """
        <?xml version="1.0" encoding="utf-8"?>
        <Scene Version="1" Uid="70000000000000000000000000000000">
          <Lights>
            <Light Uid="70000000000000000000000000000001" Name="Sun" Position="0, -8, -6" Rotation="-0.9659259, 0, 0, 0.25881895" Type="Directional" Color="1, 1, 1" Intensity="1.5" Range="1" InnerSpotAngle="0" OuterSpotAngle="45" Shadows="false" ShadowMapResolution="0" />
          </Lights>
          <Cameras>
            <Camera Uid="70000000000000000000000000000002" Name="Eye" Position="0, 0, -46" />
          </Cameras>
          <Shapes>
            <Shape Uid="70000000000000000000000000000003" Name="Mover" Position="0, 0, -40" Type="Adamantium.ECS.Components.CubeShape" Color="1, 1, 1, 1" Size="6, 6, 6" Tessellation="1" />
          </Shapes>
        </Scene>
        """;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    // The sum of a pixel's three channels on the cube the sun lights; the ambient light alone gives about 60.
    private const int LitBrightness = 300;

    private string _folder;
    private Process _host;
    private Task<string> _errors;
    private WatchingViewer _viewer;
    private UniverseHostConnection _connection;

    [SetUp]
    public void StartHost()
    {
        _folder = Path.Combine(Path.GetTempPath(), "adamantium-universe-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Drift.ascene"), Scene.Replace("        ", ""));

        var pipeName = "adamantium-universe-host-" + Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Adamantium.UniverseHost.dll"));
        start.ArgumentList.Add(pipeName);
        _host = Process.Start(start);
        _errors = _host.StandardError.ReadToEndAsync();
        _ = _host.StandardOutput.ReadToEndAsync();
        _viewer = new WatchingViewer();
        using var connecting = new CancellationTokenSource(Patience);
        _connection = UniverseHostConnection.ConnectAsync(pipeName, _viewer, connecting.Token).GetAwaiter().GetResult();
    }

    [TearDown]
    public void StopHost()
    {
        _connection?.Dispose();
        if (_host is { HasExited: false })
        {
            _host.WaitForExit(Patience);
        }

        if (_host is { HasExited: false })
        {
            _host.Kill();
        }

        _host?.Dispose();
        Directory.Delete(_folder, true);
    }

    // Played for a while, the game's service moved the mover, the scene's camera - not the universe's own, which looks
    // the other way - drew it in the middle of the frame, and the host stops when told.
    [Test]
    public async Task AGameLaunched_MovesWhatItsCodeMoves_IsDrawn_AndStopsWhenTold()
    {
        await Launch("Drift.ascene", 160, 90);
        Assert.That(_viewer.Hellos.TryTake(out var hello, Patience), Is.True, "greeted");
        var moved = await WaitUntilMoverMoved();

        using var frame = Image.Load(new MemoryStream(await _connection.Host.CaptureFrameAsync(CancellationToken.None)));
        var pixels = frame.GetPixelBuffer(0, 0).GetPixels<byte>();
        var center = (frame.Description.Height / 2 * frame.Description.Width + frame.Description.Width / 2) * 4;
        await _connection.Host.StopAsync(CancellationToken.None);
        var told = _viewer.Ended.Wait(Patience);
        _connection.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(hello.ProcessId, Is.EqualTo(_host.Id));
            Assert.That(hello.DeviceUuid, Is.Not.EqualTo(Guid.Empty), "the GPU it draws on");
            Assert.That(moved, Is.GreaterThan(0), "the game's service moved it");
            Assert.That(pixels[center] + pixels[center + 1] + pixels[center + 2], Is.GreaterThan(LitBrightness), "the lit cube is drawn there");
            Assert.That(told, Is.True, "told the universe stopped");
            Assert.That(_host.WaitForExit(Patience), Is.True, "the host exits once the viewer let go");
            Assert.That(_host.ExitCode, Is.EqualTo(0), _errors.Result);
        });
    }

    // A scene with no camera is seen from where the viewer looked, given; else from the universe's own camera, which looks
    // the other way.
    [TestCase(true)]
    [TestCase(false)]
    public async Task ASceneWithNoCamera_IsSeenFromTheViewersView(bool viewGiven)
    {
        File.WriteAllText(Path.Combine(_folder, "NoEye.ascene"), WithoutCameras(Scene.Replace("        ", "")));
        var view = viewGiven ? new Adamantium.ECS.Components.CameraView { Position = new Mathematics.Vector3<double>(0, 0, -46) } : null;
        await Launch("NoEye.ascene", 160, 90, view: view);
        await WaitUntilMoverMoved();

        using var frame = Image.Load(new MemoryStream(await _connection.Host.CaptureFrameAsync(CancellationToken.None)));
        var pixels = frame.GetPixelBuffer(0, 0).GetPixels<byte>();
        var center = (frame.Description.Height / 2 * frame.Description.Width + frame.Description.Width / 2) * 4;

        Assert.That(pixels[center] + pixels[center + 1] + pixels[center + 2] > LitBrightness, Is.EqualTo(viewGiven),
            "the lit cube in the middle");
    }

    private static string WithoutCameras(string scene)
    {
        var start = scene.IndexOf("<Cameras>", StringComparison.Ordinal);
        var end = scene.IndexOf("</Cameras>", StringComparison.Ordinal) + "</Cameras>".Length;
        return scene.Remove(start, end - start);
    }

    // The viewer is handed the handles of surfaces of the size it shows, and of a new size when it asks.
    [Test]
    public async Task TheViewer_IsGivenSurfacesOfItsSize_AndNewOnesWhenItResizes()
    {
        Assume.That(OperatingSystem.IsWindows(), "GPU handles go to another process on Windows only, for now");
        await Launch("Drift.ascene", 160, 90, FrameSharing.GpuHandles);
        Assert.That(_viewer.Surfaces.TryTake(out var first, Patience), Is.True, "given a surface");
        Assert.Multiple(() =>
        {
            Assert.That(first.Width, Is.EqualTo(160u));
            Assert.That(first.Height, Is.EqualTo(90u));
            Assert.That(first.Buffers, Has.Length.EqualTo(3));
            Assert.That(first.Buffers.All(buffer => buffer.MemoryHandle != 0 && buffer.ProduceSemaphoreHandle != 0
                                                  && buffer.ConsumeSemaphoreHandle != 0), Is.True, "handles of this process");
        });
        first.CloseHandles();

        _connection.Host.Resize(new OutputSize(320, 180, 1), new OutputSize(320, 180, 1));
        _connection.Host.AskFrame(_viewer.LastFrame + 1);
        Assert.That(_viewer.Surfaces.TryTake(out var resized, Patience), Is.True, "given a surface of the new size");
        Assert.That(resized.Width, Is.EqualTo(320u));
        resized.CloseHandles();
        await _connection.Host.StopAsync(CancellationToken.None);
    }

    // Through memory shared with the viewer, as on a driver that shares no GPU memory between processes: the viewer reads
    // the lit cube in the middle of the newest frame, gives the slots back, and newer frames keep coming.
    [Test]
    public async Task ThroughSharedMemory_TheViewerReadsTheFrames_AndNewerOnesComeOnceItGivesThemBack()
    {
        await Launch("Drift.ascene", 160, 90, FrameSharing.HostMemory);
        Assert.That(_viewer.Surfaces.TryTake(out var surface, Patience), Is.True, "given a surface");
        Assert.That(surface.HandleType, Is.EqualTo(Adamantium.Graphics.Core.SharedHandleType.HostMemory));
        using var reader = new HostFrameReader(surface.ToDescriptor());

        var first = TakeLitFrame(reader, surface, out var brightness);
        reader.GiveBack(first);
        var later = TakeFrame(reader, surface, first, out _);
        reader.GiveBack(later);
        await _connection.Host.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(brightness, Is.GreaterThan(LitBrightness), "the lit cube is drawn in the middle");
            Assert.That(later, Is.GreaterThan(first), "a newer frame came once the slots were given back");
        });
    }

    // A viewer that left the view which imported its surfaces asks for new ones: they come at the same size, in another
    // ring, and its frames keep coming.
    [Test]
    public async Task ThroughSharedMemory_AViewerAskingForANewSurface_IsGivenOneOfTheSameSize_WhoseFramesKeepComing()
    {
        await Launch("Drift.ascene", 160, 90, FrameSharing.HostMemory);
        Assert.That(_viewer.Surfaces.TryTake(out var first, Patience), Is.True, "given a surface");
        using (var firstReader = new HostFrameReader(first.ToDescriptor()))
        {
            firstReader.GiveBack(TakeFrame(firstReader, first, 0, out _));
        }

        _connection.Host.AskNewSurface();
        _connection.Host.AskFrame(_viewer.LastFrame + 1);
        var asked = Stopwatch.StartNew();
        Assert.That(_viewer.Surfaces.TryTake(out var second, Patience), Is.True, "given a new surface");
        using var reader = new HostFrameReader(second.ToDescriptor());
        var frame = 0ul;
        while (frame < 3 && asked.Elapsed < Patience)
        {
            frame = TakeFrame(reader, second, frame, out _);
            reader.GiveBack(frame);
        }

        await _connection.Host.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(second.Width, Is.EqualTo(first.Width));
            Assert.That(second.Height, Is.EqualTo(first.Height));
            Assert.That(second.MemoryPath, Is.Not.EqualTo(first.MemoryPath), "another ring");
            Assert.That(frame, Is.GreaterThanOrEqualTo(3ul), "its frames keep coming as they are given back");
        });
    }

    [Test]
    public async Task ThroughGpuHandles_AViewerAskingForANewSurface_IsGivenOneOfTheSameSize()
    {
        Assume.That(OperatingSystem.IsWindows(), "GPU handles go to another process on Windows only, for now");
        await Launch("Drift.ascene", 160, 90, FrameSharing.GpuHandles);
        Assert.That(_viewer.Surfaces.TryTake(out var first, Patience), Is.True, "given a surface");
        first.CloseHandles();

        _connection.Host.AskNewSurface();
        _connection.Host.AskFrame(_viewer.LastFrame + 1);
        Assert.That(_viewer.Surfaces.TryTake(out var second, Patience), Is.True, "given a new surface");
        second.CloseHandles();
        await _connection.Host.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(second.Width, Is.EqualTo(first.Width));
            Assert.That(second.Height, Is.EqualTo(first.Height));
            Assert.That(second.Buffers.All(buffer => buffer.MemoryHandle != 0), Is.True, "handles of this process");
        });
    }

    // A game that looks around with the mouse - its LookService holds the pointer and shows a crosshair while the left
    // button is held - has the viewer told both, the pointer let go of where it was held.
    [Test]
    public async Task AGameHoldingThePointer_AndShowingItsCursor_HasTheViewerToldBoth()
    {
        await Launch("Drift.ascene", 160, 90);
        _connection.Host.Focus(true);
        _connection.Host.MovePointer(40, 30, true);
        await Task.Delay(200);

        _connection.Host.TakeMouseInput(new MouseInput { InputType = InputType.Down, Button = MouseButton.Left });
        var held = Take(2);
        _connection.Host.TakeMouseInput(new MouseInput { InputType = InputType.Up, Button = MouseButton.Left });
        var letGo = Take(2);
        await _connection.Host.StopAsync(CancellationToken.None);

        Assert.That(held.Concat(letGo), Is.EqualTo((string[])
            ["ShowCursor CrossHair", "HoldPointer True at 40,30", "HoldPointer False at 40,30", "ShowCursor Arrow"]));
    }

    // A scene or code the host cannot load fails the launch with the reason, and the host exits with 1.
    [Test]
    public void ALaunchThatCannotLoad_FailsWithTheReason()
    {
        var failure = Assert.ThrowsAsync<UniverseHostException>(() => Launch("Missing.ascene", 160, 90));
        _connection.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(failure.Message, Does.Contain("Missing.ascene"));
            Assert.That(_host.WaitForExit(Patience), Is.True, "the host exits");
            Assert.That(_host.ExitCode, Is.EqualTo(1));
        });
    }

    // The next cursor and pointer notices the viewer was told; fewer when they do not come in time.
    private List<string> Take(int count)
    {
        var taken = new List<string>();
        while (taken.Count < count && _viewer.Calls.TryTake(out var call, Patience))
        {
            taken.Add(call);
        }

        return taken;
    }

    private Task Launch(string scene, uint width, uint height, FrameSharing sharing = FrameSharing.Auto,
        Adamantium.ECS.Components.CameraView view = null) =>
        _connection.Host.LaunchAsync(new UniverseLaunch
        {
            ScenePath = Path.Combine(_folder, scene),
            View = view,
            CodeAssemblies = [Path.Combine(AppContext.BaseDirectory, "Adamantium.UniverseHost.TestGame.dll")],
            Width = width,
            Height = height,
            FrameSharing = sharing
        }, new CancellationTokenSource(Patience).Token);

    // The newest frame of the surface's size after the one given.
    private static ulong TakeFrame(HostFrameReader reader, RemoteSurface surface, ulong after, out int centerBrightness)
    {
        var waited = Stopwatch.StartNew();
        int slot;
        ulong frame;
        while (!reader.TryTakeNewest(after, surface.Width, surface.Height, out slot, out frame))
        {
            Assert.That(waited.Elapsed, Is.LessThan(Patience), "a frame comes");
            Thread.Sleep(5);
        }

        var pixels = reader.Pixels(slot, surface.Width, surface.Height);
        var center = ((int)surface.Height / 2 * (int)surface.Width + (int)surface.Width / 2) * 4;
        centerBrightness = pixels[center] + pixels[center + 1] + pixels[center + 2];
        return frame;
    }

    private static ulong TakeLitFrame(HostFrameReader reader, RemoteSurface surface, out int centerBrightness)
    {
        var waited = Stopwatch.StartNew();
        var after = 0ul;
        while (true)
        {
            after = TakeFrame(reader, surface, after, out centerBrightness);
            if (centerBrightness > LitBrightness || waited.Elapsed > Patience)
            {
                return after;
            }

            reader.GiveBack(after);
        }
    }

    private async Task<double> WaitUntilMoverMoved()
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var text = await _connection.Host.CaptureSceneAsync(CancellationToken.None);
            var scene = SceneFile.Read(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)));
            var x = scene.Shapes.Single(shape => shape.Name == "Mover").Position.X;
            if (x > 0.5 || waited.Elapsed > Patience)
            {
                return x;
            }

            await Task.Delay(50);
        }
    }
}
