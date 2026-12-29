using Adamantium.Multiverse;
using Adamantium.Multiverse.Remote;
using Serilog;

namespace Adamantium.UniverseHost;

/// <summary>Draws the world where a debugger holds the game, on a thread of its own (<see cref="UniverseHostThreads.Drawing"/>),
/// as the viewer asks while the game stands: a stop reached, a size given, a surface asked for. The debugger lets it run
/// with the link while every other thread of the game is held, the universe's own among them. Let go on, the game is not
/// left waiting for it - a drawing may wait for a collection that cannot run until the game does - so it may end beside
/// the game's first step; the universe's drawing lock keeps it from ever drawing beside the game's own drawing.</summary>
internal sealed class BreakpointDrawing : IDisposable
{
    private readonly IUniverse _universe;
    private readonly RemoteUniverseOutput _output;
    private readonly Func<bool> _standing;
    private readonly AutoResetEvent _asked = new(false);
    private volatile bool _ended;
    private bool _atBreakpointOrStep;

    public BreakpointDrawing(IUniverse universe, RemoteUniverseOutput output, Func<bool> standing)
    {
        _universe = universe;
        _output = output;
        _standing = standing;
        new Thread(Run) { IsBackground = true, Name = UniverseHostThreads.Drawing }.Start();
    }

    /// <summary>Asks for a drawing; asks made before it starts come to one.</summary>
    public void Ask() => _asked.Set();

    /// <summary>Whether the game is held at a breakpoint or a step: what it moved so far is drawn where it is; else it is
    /// drawn as the last frame placed it (see <see cref="IUniverse.DrawAtBreakpoint"/>).</summary>
    public bool AtBreakpointOrStep
    {
        get => Volatile.Read(ref _atBreakpointOrStep);
        set => Volatile.Write(ref _atBreakpointOrStep, value);
    }

    public void Dispose()
    {
        _ended = true;
        _asked.Set();
    }

    private void Run()
    {
        while (true)
        {
            _asked.WaitOne();
            if (_ended)
            {
                return;
            }

            try
            {
                // Standing when it starts - not let go on meanwhile; a new size or ring reaches the viewer only with the
                // next frame, and no frame of the game's own comes.
                while (_standing() && _universe.DrawAtBreakpoint(AtBreakpointOrStep) && _output.HandsOverWithNextFrame)
                {
                }
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "Drawing the world at a breakpoint failed");
            }
        }
    }
}
