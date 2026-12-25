using CoreAnimation;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Adamantium.Engine.MetalTests.Pad;

/// <summary>A view whose layer Metal draws into, as many pixels large as it covers on the display.</summary>
[Register("MetalView")]
public sealed class MetalView : UIView
{
    [Export("layerClass")]
    public static Class LayerClass() => new(typeof(CAMetalLayer));

    public CAMetalLayer MetalLayer => (CAMetalLayer)Layer;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var scale = Window?.Screen.NativeScale ?? 1;
        MetalLayer.ContentsScale = scale;
        MetalLayer.DrawableSize = new CGSize(Math.Round(Bounds.Width * scale), Math.Round(Bounds.Height * scale));
    }
}
