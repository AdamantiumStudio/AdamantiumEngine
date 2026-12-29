using Serilog.Core;
using Serilog.Events;

namespace Adamantium.Engine.WebGpuTests.Page;

/// <summary>What the engine logged as an error: a call WebGPU refused among it.</summary>
internal sealed class ErrorLog : ILogEventSink
{
    private readonly List<string> _errors = [];

    public void Emit(LogEvent logEvent)
    {
        if (logEvent.Level >= LogEventLevel.Error)
        {
            _errors.Add($"{logEvent.RenderMessage()} {logEvent.Exception}");
        }
    }

    /// <summary>The errors since the last call, or an empty text.</summary>
    public string Take()
    {
        var text = string.Join('\n', _errors);
        _errors.Clear();
        return text;
    }
}
