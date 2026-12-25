using Foundation;
using Serilog;
using Serilog.Sinks.SystemConsole.Themes;
using UIKit;

namespace Adamantium.Engine.MetalTests.Pad;

/// <summary>The application itself: the engine's warnings go to the console, the window is the scene's.</summary>
[Register("ApplicationDelegate")]
public sealed class ApplicationDelegate : UIApplicationDelegate
{
    public override bool FinishedLaunching(UIApplication application, NSDictionary launchOptions)
    {
        // Without colors: iOS refuses to set them, and the text would be lost.
        Log.Logger = new LoggerConfiguration().MinimumLevel.Warning()
            .WriteTo.Console(theme: ConsoleTheme.None).CreateLogger();
        return true;
    }
}
