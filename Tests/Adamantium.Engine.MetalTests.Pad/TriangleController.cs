using System.Diagnostics;
using Adamantium.Engine.WebGpuTests.Scene;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using UIKit;

namespace Adamantium.Engine.MetalTests.Pad;

/// <summary>Draws the pictures of the tests, then the triangle at every frame of the display; says in the log and over
/// the triangle how it goes.</summary>
[Register("TriangleController")]
public sealed class TriangleController : UIViewController
{
    private const int FramesPerReport = 120;

    private readonly Stopwatch _sinceOpened = Stopwatch.StartNew();
    private readonly MetalView _view = new();
    private readonly UILabel _report = new()
    {
        TextColor = UIColor.White, Font = UIFont.GetMonospacedSystemFont(17, UIFontWeight.Regular), Lines = 0
    };

    private readonly CancellationTokenSource _closing = new();

    private Task _opening;
    private IMainGraphicsDevice _main;
    private IGraphicsDevice _device;
    private Triangle _triangle;
    private CADisplayLink _display;
    private string _start = "";
    private string _pictures = "";
    private int _frames;
    private double _reported;
    private TimeSpan _drawing;
    private TimeSpan _work;

    public override void LoadView()
    {
        View = _view;
        _view.AddSubview(_report);
    }

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        var margins = _view.SafeAreaInsets;
        _report.Frame = new CGRect(margins.Left + 24, margins.Top + 24, _view.Bounds.Width - 48, 140);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        _opening ??= OpenAsync();
    }

    /// <summary>Ends the drawing and lets go of the card, once the picture being drawn is.</summary>
    public async Task CloseAsync()
    {
        _closing.Cancel();
        if (_opening != null)
        {
            await _opening;
        }

        _display?.Invalidate();
        _triangle?.Dispose();
        _main?.Dispose();
    }

    private async Task OpenAsync()
    {
        try
        {
            var windowShown = RunningProcess.MeasureAge();
            _main = GraphicsDeviceFactory.Create().WithPlatformBackends().Build()
                .CreateMainDevice(GraphicsSettings.CreateDefault(), "Pad", false);
            _start = $"window {windowShown.TotalMilliseconds:0} ms, " +
                     $"card {RunningProcess.MeasureAge().TotalMilliseconds:0} ms after the start";
            Say(_start);
            await DrawPicturesAsync();
            if (_closing.IsCancellationRequested) return;

            _device = _main.CreateRenderDevice();
            var size = _view.MetalLayer.DrawableSize;
            _triangle = new Triangle(_device, _view.MetalLayer.Handle, (uint)size.Width, (uint)size.Height);
            _display = CADisplayLink.Create(DrawFrame);
            var most = _view.Window.Screen.MaximumFramesPerSecond;
            _display.PreferredFrameRateRange = new CAFrameRateRange { Minimum = 60, Maximum = most, Preferred = most };
            _display.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
            _reported = _sinceOpened.Elapsed.TotalSeconds;
        }
        catch (Exception error)
        {
            Say(error.ToString());
        }
    }

    private async Task DrawPicturesAsync()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var names = Pictures.Names.ToArray();
        var drawn = 0;
        foreach (var name in names)
        {
            if (_closing.IsCancellationRequested) return;

            var device = _main.CreateRenderDevice();
            try
            {
                File.WriteAllBytes(Path.Combine(folder, name + ".bgra"), await Pictures.DrawAsync(device, name));
                drawn++;
            }
            catch (Exception error)
            {
                Say($"{name}: {error}");
            }
            finally
            {
                _main.RemoveDevice(device);
            }
        }

        _pictures = $"pictures: {drawn} of {names.Length}";
        Say(_pictures);
    }

    private void DrawFrame()
    {
        try
        {
            var size = _view.MetalLayer.DrawableSize;
            var began = _sinceOpened.Elapsed;
            var worked = RunningProcess.MeasureWorkOfThread();
            var isShown = _triangle.Draw(began.TotalSeconds, (uint)size.Width, (uint)size.Height);
            _work += RunningProcess.MeasureWorkOfThread() - worked;
            _drawing += _sinceOpened.Elapsed - began;
            if (isShown && ++_frames % FramesPerReport == 0)
            {
                Report(size);
            }
        }
        catch (Exception error)
        {
            _display.Invalidate();
            Say(error.ToString());
        }
    }

    private void Report(CGSize size)
    {
        var now = _sinceOpened.Elapsed.TotalSeconds;
        Say($"{_main.GraphicsAdapter.Name}, {size.Width:0} x {size.Height:0}\n" +
            $"{FramesPerReport / (now - _reported):0.0} frames a second\n" +
            $"processor {_work.TotalMilliseconds / FramesPerReport:0.00} ms, " +
            $"with the wait for the display {_drawing.TotalMilliseconds / FramesPerReport:0.00} ms\n" +
            $"card {_device.LastGpuFrameMs:0.00} ms\n" +
            $"{_pictures}\n{_start}");
        _reported = now;
        _drawing = TimeSpan.Zero;
        _work = TimeSpan.Zero;
    }

    private void Say(string text)
    {
        Console.WriteLine(text);
        _report.Text = text;
    }
}
