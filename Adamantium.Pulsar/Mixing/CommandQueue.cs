namespace Adamantium.Pulsar.Mixing;

/// <summary>Commands from one thread at a time to another, with no lock between and nothing allocated.</summary>
internal sealed class CommandQueue
{
    // More than a game asks for between two blocks; a full one makes the output wait for who empties it.
    private const int Capacity = 4096;

    private readonly Command[] _commands = new Command[Capacity];
    private uint _added;
    private uint _taken;

    public bool TryAdd(in Command command)
    {
        if (_added - Volatile.Read(ref _taken) == Capacity)
        {
            return false;
        }

        _commands[_added % Capacity] = command;
        Volatile.Write(ref _added, _added + 1);
        return true;
    }

    public bool TryTake(out Command command)
    {
        if (_taken == Volatile.Read(ref _added))
        {
            command = default;
            return false;
        }

        command = _commands[_taken % Capacity];
        // A sound removed - or what the game gave a bus - must not be held in memory by a command long done.
        ref var done = ref _commands[_taken % Capacity];
        done.Sound = null;
        done.Stream = null;
        done.Stretch = null;
        done.Played = null;
        done.Recorded = null;
        done.Processor = null;
        Volatile.Write(ref _taken, _taken + 1);
        return true;
    }
}
