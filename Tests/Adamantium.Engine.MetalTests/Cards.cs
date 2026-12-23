using Adamantium.Graphics.Core;
using Adamantium.Metal;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

/// <summary>Opens the graphics card of this Mac, a new main device each time.</summary>
internal static class Cards
{
    /// <summary>The card through Metal; the tests that ask for it are ignored where there is no Metal 4.</summary>
    public static IMainGraphicsDevice OpenMetal() => OpenMetal(GraphicsSettings.CreateDefault());

    public static IMainGraphicsDevice OpenMetal(GraphicsSettings settings)
    {
        if (!OperatingSystem.IsMacOSVersionAtLeast(26))
        {
            Assert.Ignore("Metal 4 is of macOS 26 and later.");
        }

        // Asked of Metal, not of the back end: one that refuses a card it should take has to fail.
        using (var card = MetalNative.CreateSystemDefaultDevice())
        {
            if (card == null || !card.SupportsFamily(GPUFamily.Metal4))
            {
                Assert.Ignore("This Mac has no Metal 4.");
            }
        }

        return Open(GraphicsDeviceFactory.Create().WithMetalBackend(), settings);
    }

    /// <summary>The card through Vulkan, to compare with; the test that asks for it is ignored where there is none.</summary>
    public static IMainGraphicsDevice OpenVulkan()
    {
        try
        {
            return Open(GraphicsDeviceFactory.Create().WithVulkanBackend(), GraphicsSettings.CreateDefault());
        }
        catch (Exception missing) when (missing is ExtensionNotSupportedException or NotSupportedException
                                            or DllNotFoundException)
        {
            Assert.Ignore($"No Vulkan to compare with: {missing.Message}");
            throw;
        }
    }

    private static IMainGraphicsDevice Open(GraphicsDeviceFactoryBuilder builder, GraphicsSettings settings) =>
        builder.Build().CreateMainDevice(settings, "MetalTests", false);
}
