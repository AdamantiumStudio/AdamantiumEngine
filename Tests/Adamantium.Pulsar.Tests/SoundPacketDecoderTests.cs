using Adamantium.Pulsar.Decoding;
using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>Packets taken out of their Ogg pages, as another container hands them over, decode to the file's sound.
/// </summary>
[TestFixture]
public class SoundPacketDecoderTests
{
    [TestCase("ogg.stereo44.ogg")]
    [TestCase("ogg.surround48.ogg")]
    [TestCase("ogg.mono22.ogg")]
    public void VorbisPackets_AreTheFilesSound(string name)
    {
        var file = Read(name);
        var packets = PacketsOf(file);
        using var decoder = new VorbisPacketDecoder(packets[0], packets[1], packets[2]);

        var decoded = DecodeAll(decoder, packets.Skip(3));

        AssertTheSame(decoded, SoundFile.Read(file), decoder.Format);
    }

    [TestCase("opus.music96.opus")]
    [TestCase("opus.surround.opus")]
    [TestCase("opus.hybrid24.opus")]
    public void OpusPackets_AreTheFilesSound_AfterThePreSkip(string name)
    {
        var file = Read(name);
        var packets = PacketsOf(file);
        using var decoder = new OpusPacketDecoder(packets[0]);

        var decoded = DecodeAll(decoder, packets.Skip(2));

        AssertTheSame(decoded.AsSpan(decoder.PreSkip * decoder.Format.Channels).ToArray(), SoundFile.Read(file),
            decoder.Format);
    }

    [Test]
    public void AfterAReset_DecodingBeginsAgain_AsAtTheBeginning()
    {
        var packets = PacketsOf(Read("ogg.stereo44.ogg"));
        using var decoder = new VorbisPacketDecoder(packets[0], packets[1], packets[2]);
        var once = DecodeAll(decoder, packets.Skip(3).Take(20));

        decoder.Reset();
        var again = DecodeAll(decoder, packets.Skip(3).Take(20));

        Assert.That(again, Is.EqualTo(once));
    }

    [Test]
    public void TooLittleRoom_IsRefused()
    {
        var packets = PacketsOf(Read("opus.music96.opus"));
        using var decoder = new OpusPacketDecoder(packets[0]);

        Assert.That(() => decoder.Decode(packets[2], new float[960 * decoder.Format.Channels]),
            Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void HeadersGivenAsPackets_GiveNoFrames()
    {
        var opus = PacketsOf(Read("opus.music96.opus"));
        var vorbis = PacketsOf(Read("ogg.stereo44.ogg"));
        using var opusDecoder = new OpusPacketDecoder(opus[0]);
        using var vorbisDecoder = new VorbisPacketDecoder(vorbis[0], vorbis[1], vorbis[2]);

        Assert.Multiple(() =>
        {
            Assert.That(DecodeAll(opusDecoder, opus.Take(2)), Is.Empty);
            Assert.That(DecodeAll(vorbisDecoder, vorbis.Take(3)), Is.Empty);
        });
    }

    [Test]
    public void OpusAndVorbis_HoldNothing_PastTheLastPacket()
    {
        var opus = PacketsOf(Read("opus.music96.opus"));
        var vorbis = PacketsOf(Read("ogg.stereo44.ogg"));
        using ISoundPacketDecoder opusDecoder = new OpusPacketDecoder(opus[0]);
        using ISoundPacketDecoder vorbisDecoder = new VorbisPacketDecoder(vorbis[0], vorbis[1], vorbis[2]);
        DecodeAll(opusDecoder, opus.Skip(2));
        DecodeAll(vorbisDecoder, vorbis.Skip(3));

        Assert.Multiple(() =>
        {
            Assert.That(opusDecoder.PacketsHeld, Is.Zero);
            Assert.That(vorbisDecoder.PacketsHeld, Is.Zero);
            Assert.That(opusDecoder.Finish(new float[opusDecoder.MostFramesPerPacket * 2]), Is.Zero);
            Assert.That(vorbisDecoder.Finish(new float[vorbisDecoder.MostFramesPerPacket * 2]), Is.Zero);
        });
    }

    [Test]
    public void HeadersOfAnotherCodec_AreRefused()
    {
        var packets = PacketsOf(Read("ogg.stereo44.ogg"));

        Assert.Multiple(() =>
        {
            Assert.That(() => new OpusPacketDecoder(packets[0]), Throws.InstanceOf<InvalidDataException>());
            Assert.That(() => new VorbisPacketDecoder(packets[1], packets[0], packets[2]),
                Throws.InstanceOf<InvalidDataException>());
        });
    }

    private static void AssertTheSame(float[] decoded, SoundData file, AudioFormat format)
    {
        var reference = file.AsSpan();
        Assert.That(format, Is.EqualTo(file.Format));
        Assert.That(decoded.Length, Is.GreaterThanOrEqualTo(reference.Length));
        for (var index = 0; index < reference.Length; index++)
        {
            if (decoded[index] != reference[index])
            {
                Assert.That(decoded[index], Is.EqualTo(reference[index]), $"sample {index}");
            }
        }
    }

    private static float[] DecodeAll(ISoundPacketDecoder decoder, IEnumerable<byte[]> packets)
    {
        var room = new float[decoder.MostFramesPerPacket * decoder.Format.Channels];
        var all = new List<float>();
        foreach (var packet in packets)
        {
            var frames = decoder.Decode(packet, room);
            all.AddRange(room.AsSpan(0, frames * decoder.Format.Channels));
        }

        return [.. all];
    }

    // The file's first stream, packet by packet, headers first.
    private static List<byte[]> PacketsOf(byte[] file)
    {
        using var ogg = OggStream.Open(new MemoryStream(file), _ => true);
        var packets = new List<byte[]>();
        while (ogg.TryReadPacket(out var packet, out _, out _))
        {
            packets.Add(packet.ToArray());
        }

        return packets;
    }

    private static byte[] Read(string name)
    {
        using var resource = typeof(SoundPacketDecoderTests).Assembly.GetManifestResourceStream(name);
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }
}
