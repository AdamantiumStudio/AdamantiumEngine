namespace Adamantium.Pulsar.Encoders;

/// <summary>Which block each granule is coded in, every channel alike: short where a sound starts sharply within what
/// its short windows cover - the last third of the granule before and the first two of its own - a start block before
/// a short one, a stop block after, long otherwise. A sound starts sharply where a sixth of a granule's subband energy
/// above the lowest subbands is ten times the most of the three sixths before. A granule is decided once the next one's
/// subband samples are known, so the coder runs a granule behind.</summary>
internal sealed class Mp3BlockSwitching
{
    private const int Subbands = 32;
    private const int Slots = 18;
    private const int Segments = 3;
    private const int Lowest = 2;
    private const float Ratio = 10;
    private const float Floor = 1e-5f;

    private readonly float[] _energy = new float[Segments];
    private readonly float[] _recent = new float[Segments];
    private readonly bool[] _held = new bool[Segments];
    private readonly bool[] _newest = new bool[Segments];
    private bool _beforeHeld;
    private int _previousType;

    /// <summary>A channel's subband samples of the newest granule, time by time.</summary>
    public void Add(ReadOnlySpan<float> subbands)
    {
        for (var slot = 0; slot < Slots; slot++)
        {
            var energy = 0f;
            for (var subband = Lowest; subband < Subbands; subband++)
            {
                var sample = subbands[slot * Subbands + subband];
                energy += sample * sample;
            }

            _energy[slot / (Slots / Segments)] += energy;
        }
    }

    /// <summary>The type of the granule held back, now the newest is known; the newest is held back next.</summary>
    public int Decide()
    {
        for (var segment = 0; segment < Segments; segment++)
        {
            var reference = Math.Max(_recent[0], Math.Max(_recent[1], _recent[2]));
            _newest[segment] = _energy[segment] > Floor && _energy[segment] > Ratio * reference;
            _recent[0] = _recent[1];
            _recent[1] = _recent[2];
            _recent[2] = _energy[segment];
            _energy[segment] = 0;
        }

        var heldShort = _beforeHeld || _held[0] || _held[1];
        var newestShort = _held[2] || _newest[0] || _newest[1];
        var type = heldShort || (_previousType == 2 && newestShort) ? 2 : newestShort ? 1 : _previousType == 2 ? 3 : 0;
        _beforeHeld = _held[2];
        _newest.CopyTo(_held, 0);
        _previousType = type;
        return type;
    }
}
