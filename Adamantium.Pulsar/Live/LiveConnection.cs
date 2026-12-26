using System.Net.Http.Headers;

namespace Adamantium.Pulsar.Live;

/// <summary>A station's stream over HTTP, asked for with its metadata (<c>Icy-MetaData: 1</c>): its sound, with the
/// metadata taken out where the station puts it in, and what the station says of itself in its headers. A page in a
/// browser reads only a station that lets pages of other sites (CORS), and hears its titles only where it lets them
/// ask for them.</summary>
internal sealed class LiveConnection : IDisposable
{
    // Once connected, as long as a station may say nothing before it is a drop.
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TitlesTimeout = TimeSpan.FromSeconds(3);
    private static readonly HttpRequestOptionsKey<IDictionary<string, object>> FetchOptions =
        new("WebAssemblyFetchOptions");
    private static readonly HttpRequestOptionsKey<bool> StreamsResponse = new("WebAssemblyEnableStreamingResponse");
    private static readonly HttpClient Client = CreateClient();

    private readonly HttpResponseMessage _response;

    private LiveConnection(HttpResponseMessage response, Stream sound, string station, int bitrate)
    {
        _response = response;
        Sound = sound;
        Station = station;
        Bitrate = bitrate;
    }

    /// <summary>The bytes of its sound, read only forward.</summary>
    public Stream Sound { get; }

    /// <summary>It says what plays now between the bytes of its sound.</summary>
    public bool SaysTitles => Sound is IcyStream;

    /// <summary>Its name, as its <c>icy-name</c> says; null where it says none.</summary>
    public string Station { get; }

    /// <summary>Bits a second, as its <c>icy-br</c> says; 0 where it says none.</summary>
    public int Bitrate { get; }

    /// <summary>Connects, and reads what the station says of itself.</summary>
    /// <param name="address">The station's stream, over http or https.</param>
    /// <param name="titleChanged">Told each new title the stream says, by whoever reads it; null where none are wanted.
    /// </param>
    /// <param name="cancellation">Ends the connecting.</param>
    /// <exception cref="HttpRequestException">It could not be reached, or answered that it would not send.</exception>
    /// <exception cref="StationRefusedException">It sends what is not played: AAC, a list of other addresses.</exception>
    /// <exception cref="OperationCanceledException">It was canceled, or took too long to answer.</exception>
    public static async Task<LiveConnection> OpenAsync(Uri address, Action<string> titleChanged,
        CancellationToken cancellation)
    {
        if (!OperatingSystem.IsBrowser())
        {
            return await AskAsync(address, true, titleChanged, ConnectTimeout, cancellation).ConfigureAwait(false);
        }

        var titled = titleChanged == null
            ? null
            : await TryAskTitlesAsync(address, titleChanged, cancellation).ConfigureAwait(false);
        return titled ?? await AskAsync(address, false, null, ConnectTimeout, cancellation).ConfigureAwait(false);
    }

    public void Dispose()
    {
        Sound.Dispose();
        _response.Dispose();
    }

    private static async Task<LiveConnection> TryAskTitlesAsync(Uri address, Action<string> titleChanged,
        CancellationToken cancellation)
    {
        try
        {
            var connection = await AskAsync(address, true, titleChanged, TitlesTimeout, cancellation)
                .ConfigureAwait(false);
            if (connection.SaysTitles)
            {
                return connection;
            }

            // It let the page ask, not see how far apart the titles come: they would be heard in its sound.
            connection.Dispose();
        }
        catch (Exception e) when (e is HttpRequestException ||
                                  e is OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            // It does not let a page ask for them.
        }

        return null;
    }

    private static async Task<LiveConnection> AskAsync(Uri address, bool asksTitles, Action<string> titleChanged,
        TimeSpan timeout, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (asksTitles)
        {
            request.Headers.Add("Icy-MetaData", "1");
        }

        if (OperatingSystem.IsBrowser())
        {
            // What has no end is not to be stored by the browser, nor waited for whole.
            request.Options.Set(FetchOptions, new Dictionary<string, object> { ["cache"] = "no-store" });
            request.Options.Set(StreamsResponse, true);
        }

        HttpResponseMessage response;
        using (var answer = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            answer.CancelAfter(timeout);
            response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, answer.Token)
                .ConfigureAwait(false);
        }

        try
        {
            response.EnsureSuccessStatusCode();
            CheckPlayable(response.Content.Headers.ContentType?.MediaType);
            Stream sound = new TimedReadStream(
                await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false), ReadTimeout);
            if (NumberOf(response, "icy-metaint") is > 0 and var interval)
            {
                sound = new IcyStream(sound, interval, titleChanged);
            }

            var station = TextOf(response, "icy-name");
            return new LiveConnection(response, sound, string.IsNullOrWhiteSpace(station) ? null : station.Trim(),
                Math.Max(0, NumberOf(response, "icy-br")) * 1000);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static HttpClient CreateClient() => OperatingSystem.IsBrowser()
        ? new HttpClient { Timeout = Timeout.InfiniteTimeSpan }
        : new HttpClient(new SocketsHttpHandler { ConnectTimeout = ConnectTimeout })
        {
            Timeout = Timeout.InfiniteTimeSpan,
            DefaultRequestHeaders = { UserAgent = { new ProductInfoHeaderValue("Adamantium.Pulsar", "1") } },
        };

    // What a station sends is said by its type; one that says none, or what any stream is, is found by its bytes.
    private static void CheckPlayable(string type)
    {
        switch (type?.ToLowerInvariant())
        {
            case "audio/aac" or "audio/aacp" or "audio/x-aac" or "audio/mp4":
                throw new StationRefusedException(AudioPlaybackProblem.Aac, "The station sends AAC, which is not played.");
            case "audio/x-mpegurl" or "audio/mpegurl" or "application/vnd.apple.mpegurl" or "audio/x-scpls" or
                "application/pls+xml":
                throw new StationRefusedException(AudioPlaybackProblem.Playlist,
                    "It is a list of addresses, not a station's stream.");
        }
    }

    private static string TextOf(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static int NumberOf(HttpResponseMessage response, string name) =>
        int.TryParse(TextOf(response, name)?.Split(',')[0], out var number) ? number : -1;
}
