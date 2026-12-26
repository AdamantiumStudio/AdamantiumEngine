using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Adamantium.Pulsar.Outputs;

/// <summary>The functions of webaudio.js, the page's half of <see cref="WebAudioOutput"/>.</summary>
[SupportedOSPlatform("browser")]
internal static partial class WebAudio
{
    private const string Module = "Adamantium.Pulsar";

    /// <summary>Loads the page's half, which this assembly carries.</summary>
    public static async Task LoadAsync()
    {
        using (await JSHost.ImportAsync(Module, AddressInAssembly()))
        {
        }
    }

    /// <summary>Opens the page's sound. <paramref name="stateChanged"/> hears whether it plays: not before the user pressed
    /// something on the page. <paramref name="played"/> hears how many frames were played from the beginning, and whether
    /// there were too few.</summary>
    [JSImport("open", Module)]
    public static partial Task<JSObject> OpenAsync(int sampleRate, int channels,
        [JSMarshalAs<JSType.Function<JSType.Boolean>>] Action<bool> stateChanged,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Boolean>>] Action<double, bool> played);

    /// <summary>Gives it 32-bit float samples, side by side, to play after those it has.</summary>
    [JSImport("give", Module)]
    public static partial void Give(JSObject player, [JSMarshalAs<JSType.MemoryView>] Span<byte> samples);

    [JSImport("close", Module)]
    public static partial void Close(JSObject player);

    private static string AddressInAssembly()
    {
        using var script = typeof(WebAudio).Assembly.GetManifestResourceStream("Adamantium.Pulsar.webaudio.js");
        using var copy = new MemoryStream();
        script.CopyTo(copy);
        return "data:text/javascript;base64," + Convert.ToBase64String(copy.GetBuffer(), 0, (int)copy.Length);
    }
}
