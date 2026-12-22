using System.Runtime.InteropServices.JavaScript;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;

namespace Adamantium.Engine.WebGpuTests.Page;

/// <summary>Frames shown on a canvas of the page: what the page sees there is what was drawn.</summary>
internal sealed partial class CanvasChecks(IMainGraphicsDevice main)
{
    private const int Handle = 7;
    private const long MostGarbage = 600;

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

    private void ExpectShown(GraphicsPresenter presenter, Color color, string what)
    {
        Draw(presenter, color);
        var seen = ReadLastPixel();
        if (!seen.SequenceEqual([color.R, color.G, color.B, color.A]))
        {
            throw new InvalidOperationException($"{what}: {string.Join(", ", seen)} instead of {color}");
        }
    }

    private void Draw(GraphicsPresenter presenter, Color color)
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

        _device.EndDraw();
        _device.BlitImage(presenter.RenderTarget.ResolveTexture, presenter.GetCurrentImage());
        _device.Submit();
        _device.FrameEnded();
        presenter.Present();
    }

    [JSImport("globalThis.sizeCanvas")]
    private static partial void SizeCanvas(int width, int height);

    [JSImport("globalThis.readLastPixel")]
    private static partial int[] ReadLastPixel();
}
