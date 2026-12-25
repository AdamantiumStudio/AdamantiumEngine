using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    private readonly List<SetAsideRendering> _setAside = [];
    private readonly GpuRenderPassDescriptor _opened = new() { ColorAttachments = default };
    private readonly GpuRenderPassDepthStencilAttachment _openedDepth = new() { View = default };
    private GpuRenderPassColorAttachment?[] _openedColors = new GpuRenderPassColorAttachment?[1];
    private IRenderTarget[] _targets = [];
    private IDepthStencilBuffer _depth;
    private ITexture _levelTexture;
    private uint _level;
    private int _setAsideDepth;
    private bool _resumePending;
    private GpuRenderPassEncoder _pass;
    private WebGpuTargetLayout _targetLayout;
    private Size<uint> _passSize;
    private bool _drawsOnCanvas;

    public bool HasDepthAttachment => _depth != null;

    public IRenderTarget CurrentRenderTarget { get; private set; }

    public IDepthStencilBuffer CurrentDepthStencilBuffer { get; private set; }

    public void SetRenderTargets(params IRenderTarget[] renderTargets)
    {
        _targets = renderTargets;
        CurrentRenderTarget = renderTargets.Length > 0 ? renderTargets[0] : null;
    }

    public void SetDepthBuffer(IDepthStencilBuffer depthBuffer)
    {
        _depth = depthBuffer;
        CurrentDepthStencilBuffer = depthBuffer ?? CurrentDepthStencilBuffer;
    }

    public void BeginRendering(bool continueRendering = false, float depth = 0f, uint stencil = 0,
        bool keepDepth = false)
    {
        var load = continueRendering ? LoadAction.Load : LoadAction.Clear;
        OpenTargets(load, ClearColor, keepDepth ? LoadAction.Load : load, depth, stencil);
    }

    public void BeginRendering(in RenderingDescription description)
    {
        description.Check();
        if (description.Texture is { Description.ArrayLayers: > 1 } layered)
        {
            throw new NotSupportedException(
                $"WebGPU draws into one layer at a time; {layered.Name} has {layered.Description.ArrayLayers}.");
        }

        var setAside = SetAside();
        try
        {
            if (description.Texture != null)
            {
                _levelTexture = description.Texture;
                _level = description.Level;
                SetDepthBuffer(null);
                MSAALevel = MSAALevel.None;
                OpenLevel(description.ColorLoad, description.ClearColor);
            }
            else
            {
                SetRenderTargets(setAside.HoldColors(description.Colors));
                SetDepthBuffer(description.Depth);
                MSAALevel = _targets[0].MSAALevel;
                OpenTargets(description.ColorLoad, description.ClearColor, description.DepthLoad,
                    description.ClearDepth, description.ClearStencil);
            }

            TargetOrigin = description.TargetOrigin;
        }
        catch
        {
            EndPass();
            _setAsideDepth--;
            GiveBack(setAside);
            throw;
        }
    }

    public void EndRendering()
    {
        if (_setAsideDepth == 0)
        {
            throw new InvalidOperationException("No rendering begun from a description is open.");
        }

        var setAside = _setAside[--_setAsideDepth];
        EndPass();
        if (_levelTexture != null)
        {
            _levelTexture.Layout = TextureLayout.ShaderRead;
        }

        foreach (var color in setAside.Colors)
        {
            TransitionToShaderRead(color);
        }

        GiveBack(setAside);
    }

    public void SuspendRendering()
    {
        _resumePending = false;
        EndPass();
    }

    public void ResumeRendering()
    {
        if (_levelTexture != null)
        {
            OpenLevel(LoadAction.Load, default);
        }
        else
        {
            BeginRendering(continueRendering: true);
        }
    }

    public void TransitionToRenderTarget(IRenderTarget target)
    {
        target.Layout = TextureLayout.ColorTarget;
        target.ResolveTexture.Layout = TextureLayout.ColorTarget;
    }

    public void TransitionToShaderRead(IRenderTarget target, bool everySample = false)
    {
        target.ResolveTexture.Layout = TextureLayout.ShaderRead;
        if (everySample)
        {
            target.Layout = TextureLayout.ShaderRead;
        }
    }

    public void TransitionToBlend(IRenderTarget target) => target.Layout = TextureLayout.ColorTarget;

    /// <summary>Nothing to do: WebGPU sees to it that a pass reads what the one before wrote.</summary>
    public void PreserveDepthBetweenPasses()
    {
    }

    private static GpuColor ColorOf(Color color)
    {
        var value = color.ToVector4();
        return new GpuColor(value.X, value.Y, value.Z, value.W);
    }

    private static GpuLoadOp LoadOf(LoadAction load) => load == LoadAction.Load ? GpuLoadOp.Load : GpuLoadOp.Clear;

    private void OpenTargets(LoadAction colorLoad, Color clearColor, LoadAction depthLoad, float clearDepth,
        uint clearStencil)
    {
        EndPass();
        if (_targets.Length == 0)
        {
            throw new InvalidOperationException("A rendering needs a color target.");
        }

        if (_openedColors.Length < _targets.Length)
        {
            _openedColors = new GpuRenderPassColorAttachment?[_targets.Length];
        }

        Span<GpuTextureFormat> formats = stackalloc GpuTextureFormat[_targets.Length];
        for (var i = 0; i < _targets.Length; i++)
        {
            var target = _targets[i];
            if (target.Width != _targets[0].Width || target.Height != _targets[0].Height)
            {
                throw new NotSupportedException("WebGPU draws into several targets only of one size.");
            }

            formats[i] = target.SurfaceFormat.WebGpuFormat(MainDevice.GraphicsAdapter);
            _openedColors[i] = new GpuRenderPassColorAttachment
            {
                View = target.WebGpu.View, LoadOp = LoadOf(colorLoad), StoreOp = GpuStoreOp.Store,
                ClearValue = ColorOf(clearColor),
                ResolveTarget = target.MSAALevel == MSAALevel.None ? null : target.ResolveTexture.WebGpu.View
            };
        }

        Open(formats, DepthOf(depthLoad, clearDepth, clearStencil), (uint)_targets[0].MSAALevel,
            new Size<uint>(_targets[0].Width, _targets[0].Height));
        _drawsOnCanvas = Presenter is WebGpuCanvasPresenter && ReferenceEquals(_targets[0], Presenter.RenderTarget);
    }

    private void OpenLevel(LoadAction load, Color clearColor)
    {
        EndPass();
        Span<GpuTextureFormat> formats = [_levelTexture.SurfaceFormat.WebGpuFormat(MainDevice.GraphicsAdapter)];
        _openedColors[0] = new GpuRenderPassColorAttachment
        {
            View = _levelTexture.WebGpu.LevelOf(_level), LoadOp = LoadOf(load), StoreOp = GpuStoreOp.Store,
            ClearValue = ColorOf(clearColor)
        };
        Open(formats, null, 1, new Size<uint>(Math.Max(1u, _levelTexture.Width >> (int)_level),
            Math.Max(1u, _levelTexture.Height >> (int)_level)));
        _drawsOnCanvas = false;
    }

    private GpuRenderPassDepthStencilAttachment DepthOf(LoadAction load, float clearDepth, uint clearStencil)
    {
        if (_depth == null)
        {
            return null;
        }

        var hasStencil = _depth.SurfaceFormat.HasStencilFormat();
        _openedDepth.View = _depth.WebGpu.DepthFor(_targets[0].Width, _targets[0].Height, load == LoadAction.Load,
            MainDevice.Frames);
        _openedDepth.DepthLoadOp = LoadOf(load);
        _openedDepth.DepthStoreOp = GpuStoreOp.Store;
        _openedDepth.DepthClearValue = clearDepth;
        _openedDepth.StencilLoadOp = hasStencil ? LoadOf(load) : null;
        _openedDepth.StencilStoreOp = hasStencil ? GpuStoreOp.Store : null;
        _openedDepth.StencilClearValue = hasStencil ? clearStencil : 0;
        return _openedDepth;
    }

    private void Open(ReadOnlySpan<GpuTextureFormat> formats, GpuRenderPassDepthStencilAttachment depth, uint samples,
        Size<uint> size)
    {
        _opened.ColorAttachments = _openedColors.AsMemory(0, formats.Length);
        _opened.DepthStencilAttachment = depth;
        _pass = FrameEncoder().BeginRenderPass(_opened);
        _targetLayout = MainDevice.KnownStates.TargetsOf(formats,
            depth == null ? null : _depth.SurfaceFormat.WebGpuFormat(MainDevice.GraphicsAdapter), samples);
        _passSize = size;
        _resumePending = false;
        ForgetPassState();
    }

    private void EndPass()
    {
        _pass?.End();
        _pass = null;
    }

    private void LeaveRenderingForTransfers()
    {
        if (_pass == null)
        {
            return;
        }

        EndPass();
        _resumePending = true;
    }

    private SetAsideRendering SetAside()
    {
        if (_setAsideDepth == _setAside.Count)
        {
            _setAside.Add(new SetAsideRendering());
        }

        var setAside = _setAside[_setAsideDepth++];
        setAside.Targets = _targets;
        setAside.Depth = _depth;
        setAside.Samples = MSAALevel;
        setAside.PassWasOpen = _pass != null || _resumePending;
        setAside.LevelTexture = _levelTexture;
        setAside.Level = _level;
        setAside.Origin = TargetOrigin;
        setAside.SaveClip(CurrentViewports, CurrentScissors);
        _levelTexture = null;
        SuspendRendering();
        return setAside;
    }

    private void GiveBack(SetAsideRendering setAside)
    {
        SetRenderTargets(setAside.Targets ?? []);
        SetDepthBuffer(setAside.Depth);
        MSAALevel = setAside.Samples;
        TargetOrigin = setAside.Origin;
        _viewports = [.. setAside.Viewports];
        _scissors = [.. setAside.Scissors];
        _levelTexture = setAside.LevelTexture;
        _level = setAside.Level;
        _resumePending = setAside.PassWasOpen;
        setAside.LetGo();
    }

    private void LetGoOfSetAside()
    {
        while (_setAsideDepth > 1)
        {
            _setAside[--_setAsideDepth].LetGo();
        }

        if (_setAsideDepth == 1)
        {
            _setAsideDepth = 0;
            GiveBack(_setAside[0]);
            _resumePending = false;
        }

        _levelTexture = null;
    }
}
