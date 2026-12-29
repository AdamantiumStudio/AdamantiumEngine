using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Adamantium.Core.Compression;
using NUnit.Framework;

namespace Adamantium.CoreTests;

[TestFixture]
public class BrotliTests
{
    // RFC 7932 appendix A: 122,784 bytes, CRC-32 0x5136cb04.
    [Test]
    public void Dictionary_IsTheSpecifications()
    {
        Assert.That(BrotliDictionary.Words.Length, Is.EqualTo(122784));
        Assert.That(Crc32(BrotliDictionary.Words), Is.EqualTo(0x5136cb04u));
    }

    // Appendix B: each transform as its prefix and a zero, its kind, its suffix and a zero - 648 bytes, 0x3d965f81.
    [Test]
    public void Transforms_AreTheSpecifications()
    {
        var bytes = new List<byte>();
        foreach (var transform in BrotliDictionary.Transforms)
        {
            bytes.AddRange(transform.Prefix);
            bytes.Add(0);
            bytes.Add((byte)transform.Kind);
            bytes.AddRange(transform.Suffix);
            bytes.Add(0);
        }

        Assert.That(BrotliDictionary.Transforms, Has.Length.EqualTo(121));
        Assert.That(bytes, Has.Count.EqualTo(648));
        Assert.That(Crc32(bytes.ToArray()), Is.EqualTo(0x3d965f81u));
    }

    // Section 7.1: Lut0, Lut1 and Lut2 by their CRC-32.
    [Test]
    public void ContextTables_AreTheSpecifications()
    {
        Assert.That(Crc32(BrotliContext.Utf8Last.ToArray()), Is.EqualTo(0x8e91efb7u));
        Assert.That(Crc32(BrotliContext.Utf8BeforeLast.ToArray()), Is.EqualTo(0xd01a32f4u));
        Assert.That(Crc32(BrotliContext.Signed.ToArray()), Is.EqualTo(0x0dd7a0d6u));
    }

    // Section 7.1: the context of each mode, by the last byte and the one before, as the lookup gives it.
    [Test]
    public void ContextLookup_IsTheSpecifications()
    {
        for (var last = 0; last < 256; last++)
        {
            for (var beforeLast = 0; beforeLast < 256; beforeLast++)
            {
                int[] expected =
                [
                    last & 0x3f,
                    last >> 2,
                    BrotliContext.Utf8Last[last] | BrotliContext.Utf8BeforeLast[beforeLast],
                    BrotliContext.Signed[last] << 3 | BrotliContext.Signed[beforeLast],
                ];
                for (var mode = 0; mode < 4; mode++)
                {
                    var row = mode * BrotliContext.ModeSize;
                    var actual = BrotliContext.Lookup[row + last] | BrotliContext.Lookup[row + 256 + beforeLast];
                    Assert.That(actual, Is.EqualTo(expected[mode]), $"mode {mode}, bytes {last} and {beforeLast}");
                }
            }
        }
    }

    public static IEnumerable<TestCaseData> Samples()
    {
        foreach (var (name, _) in Inputs())
        {
            foreach (var quality in new[] { 0, 1, 2, 4, 5, 9, 11 })
            {
                foreach (var window in new[] { 10, 16, 22, 24 })
                {
                    yield return new TestCaseData(name, quality, window).SetName($"{name} q{quality} w{window}");
                }
            }
        }
    }

    // What .NET's own encoder packs, at every quality that changes how, unpacks to what it was.
    [TestCaseSource(nameof(Samples))]
    public void WhatAnEncoderPacks_IsUnpacked(string name, int quality, int window)
    {
        var data = Inputs().First(input => input.Name == name).Data;
        var packed = Pack(data, quality, window);

        Assert.That(Brotli.Decode(packed), Is.EqualTo(data));
    }

    // More than one meta-block of 16 MiB, and literals' contexts carried across them.
    [Test]
    public void ALongStream_IsUnpacked()
    {
        var data = Text(40_000_000 / 6, 11);
        Assert.That(Brotli.Decode(Pack(data, 5, 24)), Is.EqualTo(data));
    }

    // The empty stream: a window of 16 and a last meta-block that is empty, 0 then 1 1.
    [Test]
    public void TheEmptyStream_IsNothing()
    {
        Assert.That(Brotli.Decode([0x06]), Is.Empty);
        Assert.That(Brotli.Decode(Pack([], 11, 22)), Is.Empty);
    }

    // RFC 7932 9.2: the bits that fill the last byte are zero, or the stream is not valid.
    [Test]
    public void FillBitsThatAreNotZero_AreRefused()
    {
        for (var bit = 3; bit < 8; bit++)
        {
            var stream = (byte)(0x06 | (1 << bit));
            Assert.Throws<InvalidDataException>(() => Brotli.Decode([stream]), $"fill bit {bit}");
        }
    }

    // Bytes after the stream are not read, as the reference decoder's BrotliDecoderDecompress, and WOFF2 with it, does.
    [Test]
    public void DataAfterTheEnd_IsNotRead()
    {
        Assert.That(Brotli.Decode([0x06, 0x00]), Is.Empty);
        Assert.That(Brotli.Decode([0x06, 0xFF, 0xFF]), Is.Empty);
        var data = Text(300, 6);
        var packed = Pack(data, 9, 18);
        Assert.That(Brotli.Decode([.. packed, 0]), Is.EqualTo(data));
        Assert.That(Brotli.Decode([.. packed, .. RandomBytes(20, 1)]), Is.EqualTo(data));
    }

    [Test]
    public void ANegativeMostLength_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Brotli.Decode([0x06], -1));
    }

    [Test]
    public void AStreamThatEndsEarly_IsRefused_AtEveryLength()
    {
        var packed = Pack(Text(4000, 3), 11, 22);
        for (var length = 0; length < packed.Length; length++)
        {
            Assert.Throws<InvalidDataException>(() => Brotli.Decode(packed.AsSpan(0, length)), $"cut to {length}");
        }
    }

    // Bytes changed at random: refused as invalid, or unpacked to something - never another exception.
    [Test]
    public void DamagedData_IsRefused_OrUnpacked_NeverCrashes()
    {
        var random = new Random(5);
        var sources = new[] { Pack(Text(3000, 1), 11, 22), Pack(Numbers(2000), 9, 18), Pack(Text(500, 2), 1, 16) };
        for (var round = 0; round < 3000; round++)
        {
            var damaged = sources[round % sources.Length].ToArray();
            for (var change = 0; change <= round % 3; change++)
            {
                damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            }

            try
            {
                Brotli.Decode(damaged, 1 << 20);
            }
            catch (InvalidDataException)
            {
            }
        }
    }

    [Test]
    public void MoreThanTheMostAskedFor_IsRefused()
    {
        var data = Text(2000, 4);
        var packed = Pack(data, 9, 20);

        Assert.That(Brotli.Decode(packed, data.Length), Is.EqualTo(data));
        Assert.Throws<InvalidDataException>(() => Brotli.Decode(packed, data.Length - 1));
    }

    private static IEnumerable<(string Name, byte[] Data)> Inputs()
    {
        yield return ("one byte", [42]);
        yield return ("text", Text(20000, 7));
        yield return ("random", RandomBytes(30000, 9));
        yield return ("run", Enumerable.Repeat((byte)'a', 70000).ToArray());
        yield return ("numbers", Numbers(15000));
        yield return ("mixed", Text(5000, 2).Concat(RandomBytes(5000, 3)).Concat(Numbers(3000)).Concat(Text(5000, 2)).ToArray());
    }

    private static byte[] Text(int words, int seed)
    {
        string[] vocabulary =
        [
            "the", "of", "and", "time", "down", "life", "left", "back", "code", "data", "show", "only", "site", "city",
            "open", "just", "like", "free", "work", "text", "year", "over", "body", "love", "form", "book", "play",
            "information", "international", "development", "привет", "мир", "naïve", "über", "<div class=\"", "\">",
        ];
        var random = new Random(seed);
        var builder = new StringBuilder();
        for (var index = 0; index < words; index++)
        {
            var word = vocabulary[random.Next(vocabulary.Length)];
            builder.Append(random.Next(8) switch
            {
                0 => char.ToUpperInvariant(word[0]) + word[1..],
                1 => word.ToUpperInvariant(),
                _ => word,
            });
            builder.Append(random.Next(10) switch { 0 => ". ", 1 => ", ", 2 => "\n", _ => " " });
        }

        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private static byte[] RandomBytes(int count, int seed)
    {
        var bytes = new byte[count];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static byte[] Numbers(int count)
    {
        var bytes = new byte[count * 4];
        for (var index = 0; index < count; index++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(index * 4), (int)(Math.Sin(index * 0.01) * 30000));
        }

        return bytes;
    }

    private static byte[] Pack(byte[] data, int quality, int window)
    {
        var packed = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        Assert.That(BrotliEncoder.TryCompress(data, packed, out var written, quality, window), Is.True);
        return packed[..written];
    }

    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xffffffffu;
        foreach (var value in bytes)
        {
            var c = (crc ^ value) & 0xff;
            for (var bit = 0; bit < 8; bit++)
            {
                c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1;
            }

            crc = c ^ (crc >> 8);
        }

        return crc ^ 0xffffffffu;
    }
}
