using Adamantium.Pulsar.Decoding;

namespace Adamantium.Pulsar.Encoders;

/// <summary>How blocks of one size are coded: their mode, transform, masking, floor and residue, and the line where the
/// lowpass begins and the line point stereo begins at, no further than the lowpass.</summary>
internal sealed class VorbisBlockSize
{
    public required int Mode { get; init; }

    public required int Lines { get; init; }

    public required int Lowpass { get; init; }

    public required int PointStereo { get; init; }

    public required VorbisTransform Transform { get; init; }

    public required VorbisPsychoacoustics Psychoacoustics { get; init; }

    public required VorbisFloorEncoder Floor { get; init; }

    public required VorbisResidueEncoder Residue { get; init; }
}
