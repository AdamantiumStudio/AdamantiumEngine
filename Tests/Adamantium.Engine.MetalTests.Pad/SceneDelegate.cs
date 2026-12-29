using Foundation;
using UIKit;

namespace Adamantium.Engine.MetalTests.Pad;

/// <summary>Opens the window with the triangle, and ends the drawing with the scene.</summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    private TriangleController _triangle;

    [Export("window")]
    public UIWindow Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        _triangle = new TriangleController();
        Window = new UIWindow((UIWindowScene)scene) { RootViewController = _triangle };
        Window.MakeKeyAndVisible();
    }

    [Export("sceneDidDisconnect:")]
    public async void DidDisconnect(UIScene scene) => await _triangle.CloseAsync();
}
