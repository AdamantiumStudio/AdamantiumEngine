using System.Reflection;
using System.Runtime.InteropServices.JavaScript;
using Adamantium.Graphics.Core;
using Adamantium.Multiverse;
using Serilog;

namespace Adamantium.Engine.WebGpuTests.Page;

/// <summary>Runs every check and reports each to the page's server: an empty text for one that passed.</summary>
internal static class Program
{
    private static readonly ErrorLog Errors = new();

    private static async Task Main()
    {
        Log.Logger = new LoggerConfiguration().MinimumLevel.Error().WriteTo.Sink(Errors).CreateLogger();
        using var location = JSHost.GlobalThis.GetPropertyAsJSObject("location");
        using var server = new HttpClient();
        server.BaseAddress = new Uri(location.GetPropertyAsString("origin") + "/");
        try
        {
            await RunAsync(Report);
        }
        catch (Exception error)
        {
            await Report("Page", error.ToString());
        }

        Task Report(string name, string text) => server.PostAsync($"report/{name}", new StringContent(text));
    }

    private static async Task RunAsync(Func<string, string, Task> report)
    {
        IGraphicsDeviceFactory factory;
        try
        {
            factory = await GraphicsDeviceFactory.Create().WithPlatformBackends().BuildAsync();
        }
        catch (NotSupportedException error)
        {
            await report("NoAdapter", error.Message);
            return;
        }

        foreach (var check in typeof(ResourceChecks).GetMethods(BindingFlags.Public | BindingFlags.Instance |
                                                                BindingFlags.DeclaredOnly))
        {
            await report(check.Name, await RunAsync(factory, check));
        }
    }

    private static async Task<string> RunAsync(IGraphicsDeviceFactory factory, MethodInfo check)
    {
        using var main = factory.CreateMainDevice(GraphicsSettings.CreateDefault(), "Page", false);
        var checks = Activator.CreateInstance(check.DeclaringType!, main);
        try
        {
            await (Task)check.Invoke(checks, null)!;

            // An error of WebGPU comes to the page before what was asked for after it.
            using var last = Adamantium.Graphics.Buffer.New(main.ResourceLoaderDevice, [1u],
                BufferUsageFlags.StorageBuffer);
            await last.GetDataAsync<uint>();
            return Errors.Take();
        }
        catch (Exception error)
        {
            var real = error is TargetInvocationException { InnerException: { } inner } ? inner : error;
            return real + Errors.Take();
        }
    }
}
