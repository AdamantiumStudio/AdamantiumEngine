using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using Adamantium.Engine.WebGpuTests.Scene;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.WebGpuTests.Page;

/// <summary>Frames shown on a canvas of the page: what the page sees there is what was drawn.</summary>
internal sealed partial class CanvasChecks(IMainGraphicsDevice main)
{
    private const int Handle = 7;
    private const long MostGarbage = 600;

    private static readonly Corner[] Whole = [new(-1, -1, 0.5f), new(3, -1, 0.5f), new(-1, 3, 0.5f)];

    private readonly IGraphicsDevice _device = main.CreateRenderDevice();

    public async Task ACanvas_ShowsEachFrame_AlsoOnceItHasAnotherSize()
    {
        SizeCanvas(64, 64);
        using var presenter = _device.CreatePresenter(
            PresentationParameters.SwapchainParameters(64, 64, Handle, MSAALevel.X4), "canvas");
        ExpectShown(presenter, new Color(255, 0, 0, 255), "the first frame");
        ExpectShown(presenter, new Color(0, 255, 0, 255), "the next one of the same turn");

        await Task.Delay(50);
        SizeCanvas(96, 32);
        presenter.Resize(96, 32);
        ExpectShown(presenter, new Color(0, 0, 255, 255), "another size");
    }

    public async Task ADrawOnACanvasJustResized_IsInItsFirstFrame()
    {
        SizeCanvas(64, 64);
        using var presenter = _device.CreatePresenter(
            PresentationParameters.SwapchainParameters(64, 64, Handle, MSAALevel.None), "canvas");
        using var effect = new SceneEffect(_device);
        using var corners = Buffer.Vertex.New(_device, Whole);
        do
        {
            await Task.Delay(5);
            Draw(presenter, default, () => Cover(effect, corners, 64, 64));
        }
        while (_device.IsFrameIncomplete);

        SizeCanvas(96, 32);
        presenter.Resize(96, 32);
        Draw(presenter, default, () => Cover(effect, corners, 96, 32, isBlended: true));

        Expect(!_device.IsFrameIncomplete, "nothing is left out");
        ExpectSeen(new Color(0, 255, 0, 255), "the draw");
    }

    public async Task ADrawOnACanvas_WaitsForItsShaders_WhileTheFrameBeforeStays()
    {
        SizeCanvas(64, 64);
        using var presenter = _device.CreatePresenter(
            PresentationParameters.SwapchainParameters(64, 64, Handle, MSAALevel.None), "canvas");
        using var effect = new SceneEffect(_device);
        using var corners = Buffer.Vertex.New(_device, Whole);
        var red = new Color(255, 0, 0, 255);
        ExpectShown(presenter, red, "nothing drawn over it");

        Draw(presenter, default, () => Cover(effect, corners, 64, 64));
        Expect(_device.IsFrameIncomplete, "the first draw waits for its shaders");
        Expect(_device.FrameWithheld && !_device.CanPresent, "a frame that lacks a draw is held back");
        ExpectSeen(red, "the frame before");

        var waiting = Stopwatch.StartNew();
        while (_device.IsFrameIncomplete)
        {
            Expect(waiting.Elapsed < TimeSpan.FromSeconds(20), "the shaders are made");
            await Task.Delay(5);
            Draw(presenter, default, () => Cover(effect, corners, 64, 64));
        }

        ExpectSeen(new Color(0, 255, 0, 255), "the draw, its shaders made");
    }

    public Task ACanvasSeenThrough_HasTheAlphaDrawn()
    {
        SizeCanvas(64, 64);
        var parameters = PresentationParameters.SwapchainParameters(64, 64, Handle, MSAALevel.None);
        parameters.TransparentComposition = true;
        using var presenter = _device.CreatePresenter(parameters, "canvas");

        ExpectShown(presenter, new Color(0, 0, 0, 128), "a shade over the page");
        return Task.CompletedTask;
    }

    public Task ACanvasThePageLacks_IsRefused()
    {
        try
        {
            using var presenter = _device.CreatePresenter(
                PresentationParameters.SwapchainParameters(64, 64, 8, MSAALevel.None));
        }
        catch (ArgumentException error) when (error.Message.Contains("data-adamantium-canvas=\"8\""))
        {
            return Task.CompletedTask;
        }

        throw new InvalidOperationException("Not refused.");
    }

    public Task AFrame_LeavesLittleGarbage()
    {
        const int frames = 200;
        SizeCanvas(64, 64);
        using var presenter = _device.CreatePresenter(
            PresentationParameters.SwapchainParameters(64, 64, Handle, MSAALevel.X4), "canvas");
        for (var i = 0; i < 10; i++) Draw(presenter, default);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < frames; i++) Draw(presenter, default);
        var left = (GC.GetAllocatedBytesForCurrentThread() - before) / frames;

        // What is left are the objects of WebGPU a frame needs: encoders, passes, views.
        return left <= MostGarbage
            ? Task.CompletedTask
            : throw new InvalidOperationException($"{left} bytes a frame, {MostGarbage} at most.");
    }

    private void Cover(SceneEffect effect, IBuffer corners, int width, int height, bool isBlended = false)
    {
        _device.SetViewports(new Viewport<float>(0, 0, width, height, 0, 1));
        _device.SetScissors(new Rectangle<int>(0, 0, width, height));
        _device.CullMode = CullMode.None;
        _device.ColorBlendEnabled = isBlended;
        _device.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        _device.VertexType = typeof(Corner);
        _device.PrimitiveTopology = PrimitiveType.TriangleList;
        effect.World.SetValue(_device.ToClipSpace(Matrix4x4<float>.Identity));
        effect.Tint.SetValue(new Vector4<float>(0, 1, 0, 1));
        effect.SceneColoredPass.Apply();
        _device.Draw(corners, 3);
    }

    private void ExpectShown(GraphicsPresenter presenter, Color color, string what)
    {
        Draw(presenter, color);
        ExpectSeen(color, what);
    }

    private static void Expect(bool isSo, string what)
    {
        if (!isSo)
        {
            throw new InvalidOperationException($"Not so: {what}.");
        }
    }

    private static void ExpectSeen(Color color, string what)
    {
        var seen = ReadLastPixel();
        if (!seen.SequenceEqual([color.R, color.G, color.B, color.A]))
        {
            throw new InvalidOperationException($"{what}: {string.Join(", ", seen)} instead of {color}");
        }
    }

    private void Draw(GraphicsPresenter presenter, Color color, Action draw = null)
    {
        _device.Presenter = presenter;
        _device.ClearColor = color;
        _device.SetRenderTargets(presenter.RenderTarget);
        _device.SetDepthBuffer(presenter.DepthBuffer);
        _device.MSAALevel = presenter.MSAALevel;
        if (!_device.BeginDraw())
        {
            throw new InvalidOperationException($"No frame: {_device.LastFrameError}");
        }

        draw?.Invoke();
        _device.EndDraw();
        if (_device.HasSwapchainImage)
        {
            _device.BlitImage(presenter.RenderTarget.ResolveTexture, presenter.GetCurrentImage());
        }

        _device.Submit();
        _device.FrameEnded();
        presenter.Present();
    }

    [JSImport("globalThis.sizeCanvas")]
    private static partial void SizeCanvas(int width, int height);

    [JSImport("globalThis.readLastPixel")]
    private static partial int[] ReadLastPixel();
}
