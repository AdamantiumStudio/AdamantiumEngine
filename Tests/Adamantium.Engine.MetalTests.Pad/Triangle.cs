using Adamantium.Engine.WebGpuTests.Scene;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.MetalTests.Pad;

/// <summary>A triangle turning in a layer, drawn by an effect of the engine's own.</summary>
internal sealed class Triangle : IDisposable
{
    private const float Radius = 0.7f;
    private const float TurnsPerSecond = 0.1f;

    private readonly IGraphicsDevice _device;
    private readonly GraphicsPresenter _presenter;
    private readonly SceneEffect _effect;
    private readonly Buffer _corners;

    public Triangle(IGraphicsDevice device, IntPtr layer, uint width, uint height)
    {
        _device = device;
        _presenter = device.CreatePresenter(
            PresentationParameters.SwapchainParameters(width, height, layer, MSAALevel.X4), "triangle");
        _effect = new SceneEffect(device);
        _corners = Buffer.Vertex.New(device, Enumerable.Range(0, 3).Select(MakeCorner).ToArray());
    }

    /// <summary>Draws and shows the triangle as it stands at <paramref name="seconds"/> in a layer of the size given;
    /// whether there was an image to show it in.</summary>
    public bool Draw(double seconds, uint width, uint height)
    {
        if (_presenter.NeedsRebuild && !_presenter.Resize(width, height))
        {
            throw new InvalidOperationException($"The layer cannot be drawn into at {width} x {height}.");
        }

        _device.Presenter = _presenter;
        _device.ClearColor = new Color(20, 30, 40, 255);
        _device.SetRenderTargets(_presenter.RenderTarget);
        _device.SetDepthBuffer(_presenter.DepthBuffer);
        _device.MSAALevel = _presenter.MSAALevel;
        _device.CullMode = CullMode.None;
        _device.ColorBlendEnabled = false;
        if (!_device.BeginDraw())
        {
            return _device.LastFrameError == null
                ? false
                : throw new InvalidOperationException(_device.LastFrameError);
        }

        _device.SetViewports(new Viewport<float>(0, 0, _presenter.Width, _presenter.Height, 0, 1));
        _device.SetScissors(new Rectangle<int>(0, 0, (int)_presenter.Width, (int)_presenter.Height));
        var turn = Matrix4x4.CreateRotationZ((float)(seconds * TurnsPerSecond % 1 * Math.Tau));
        var shape = Matrix4x4.CreateScale(Math.Min(1f, (float)_presenter.Height / _presenter.Width),
            Math.Min(1f, (float)_presenter.Width / _presenter.Height), 1f);
        _effect.World.SetValue(_device.ToClipSpace(turn * shape));
        _effect.Tint.SetValue(new Vector4<float>(1, 0.5f, 0, 1));
        _effect.SceneColoredPass.Apply();
        _device.VertexType = typeof(Corner);
        _device.PrimitiveTopology = PrimitiveType.TriangleList;
        _device.Draw(_corners, 3);
        _device.EndDraw();
        var hasImage = _device.HasSwapchainImage;
        if (hasImage)
        {
            _device.BlitImage(_presenter.RenderTarget.ResolveTexture, _presenter.GetCurrentImage());
        }

        _device.Submit();
        _device.FrameEnded();
        return hasImage && _presenter.Present() == PresenterState.Success;
    }

    public void Dispose()
    {
        _device.DeviceWaitIdle();
        _corners.Dispose();
        _effect.Dispose();
        _presenter.Dispose();
    }

    private static Corner MakeCorner(int index)
    {
        var (sine, cosine) = MathF.SinCos(MathF.Tau * index / 3);
        return new Corner(Radius * sine, -Radius * cosine, 0.5f);
    }
}
