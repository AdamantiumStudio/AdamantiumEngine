using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

internal sealed partial class MetalGraphicsDevice
{
    private readonly MetalPass _nextPass = new();
    private readonly List<SetAsideRendering> _setAside = [];
    private IRenderTarget[] _targets = [];
    private IDepthStencilBuffer _depth;
    private IDepthStencilBuffer _depthResolvedFrom;
    private IDepthStencilBuffer _depthResolvedInto;
    private bool _isDepthResolved;
    private ITexture _levelTexture;
    private uint _level;
    private int _setAsideDepth;
    private bool _resumePending;
    private RenderCommandEncoder _pass;
    private MetalTargetLayout _targetLayout;
    private Size<uint> _passSize;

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

    /// <summary>Nothing to do: every rendering waits for the ones before it.</summary>
    public void PreserveDepthBetweenPasses()
    {
    }

    private static MetalLoadAction GetLoad(LoadAction load) =>
        load == LoadAction.Load ? MetalLoadAction.Load : MetalLoadAction.Clear;

    private static ClearColor GetClearColor(Color color)
    {
        var value = color.ToVector4();
        return new ClearColor { Red = value.X, Green = value.Y, Blue = value.Z, Alpha = value.W };
    }

    private void OpenTargets(LoadAction colorLoad, Color clearColor, LoadAction depthLoad, float clearDepth,
        uint clearStencil)
    {
        CheckInFrame();
        EndPass();
        if (_targets.Length == 0)
        {
            throw new InvalidOperationException("A rendering needs a color target.");
        }

        Span<MetalPixelFormat> formats = stackalloc MetalPixelFormat[_targets.Length];
        try
        {
            for (var i = 0; i < _targets.Length; i++)
            {
                var target = _targets[i];
                formats[i] = target.Metal.Image.PixelFormat;
                _nextPass.SetColor(i, target.Metal.Image, GetLoad(colorLoad), GetClearColor(clearColor));
                if (target.MSAALevel != MSAALevel.None)
                {
                    _nextPass.ResolveColor(i, target.ResolveTexture.Metal.Image);
                }
            }

            AttachDepth(depthLoad, clearDepth, clearStencil);
        }
        catch
        {
            // A target that is gone: those taken before it are not the next rendering's.
            _nextPass.LetGo();
            throw;
        }

        Open(formats, (uint)_targets[0].MSAALevel, new Size<uint>(_targets[0].Width, _targets[0].Height));
    }

    /// <summary>Refuses a rendering outside a frame, before it takes any target.</summary>
    private void CheckInFrame()
    {
        if (_aside != null || _recorded == null)
        {
            throw new InvalidOperationException("A rendering is begun in a frame, not outside one or in work aside.");
        }
    }

    private void OpenLevel(LoadAction load, Color clearColor)
    {
        CheckInFrame();
        EndPass();
        _nextPass.SetColor(0, _levelTexture.Metal.Image, GetLoad(load), GetClearColor(clearColor), _level);
        var layers = _levelTexture.Description.ArrayLayers;
        Open([_levelTexture.Metal.Image.PixelFormat], 1, new Size<uint>(
            Math.Max(1u, _levelTexture.Width >> (int)_level), Math.Max(1u, _levelTexture.Height >> (int)_level)),
            layers > 1 ? layers : 0);
    }

    private void AttachDepth(LoadAction load, float clearDepth, uint clearStencil)
    {
        if (_depth == null)
        {
            return;
        }

        _nextPass.SetDepth(_depth.Metal.Image, GetLoad(load), clearDepth);
        if (_depthResolvedInto != null && ReferenceEquals(_depth, _depthResolvedFrom))
        {
            _nextPass.ResolveDepth(_depthResolvedInto.Metal.Image);
            _isDepthResolved = true;
        }

        if (_depth.SurfaceFormat.HasStencilFormat())
        {
            _nextPass.SetStencil(_depth.Metal.Image, GetLoad(load), clearStencil);
        }
    }

    private void Open(ReadOnlySpan<MetalPixelFormat> formats, uint samples, Size<uint> size, uint layers = 0)
    {
        _pass = _nextPass.Open(Commands, size.Width, size.Height, layers);
        _pass.SetArgumentTable(_vertexArguments.Table, RenderStages.Vertex);
        _pass.SetArgumentTable(_taskArguments.Table, RenderStages.Object);
        _pass.SetArgumentTable(_meshArguments.Table, RenderStages.Mesh);
        _pass.SetArgumentTable(_pixelArguments.Table, RenderStages.Fragment);
        _targetLayout = MainDevice.KnownStates.GetTargets(formats, samples);
        _passSize = size;
        _resumePending = false;
        ForgetPassState();
        _verticesWait = false;
        if (_verticesAwaitPixels)
        {
            HaveVerticesWait();
        }

        if (_drawingAwaitsGeometry)
        {
            _pass.BarrierAfterQueueStages(MetalCommands.Geometry, MetalCommands.Drawing, VisibilityOptions.Device);
        }
    }

    private void EndPass()
    {
        if (_pass != null)
        {
            _recorded.Commands.CloseEncoder();
            _pass = null;
        }
    }

    private void LeaveRenderingForTransfers()
    {
        if (_pass != null)
        {
            EndPass();
            _resumePending = true;
        }
    }

    private void StopResolvingDepth()
    {
        _depthResolvedFrom = null;
        _depthResolvedInto = null;
        _isDepthResolved = false;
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
        if (!CurrentViewports.SequenceEqual(setAside.Viewports))
        {
            Refill(ref _viewports, setAside.Viewports);
        }

        if (!CurrentScissors.SequenceEqual(setAside.Scissors))
        {
            Refill(ref _scissors, setAside.Scissors);
        }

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
        StopResolvingDepth();
    }
}
