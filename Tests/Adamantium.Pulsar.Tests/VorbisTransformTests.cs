using Adamantium.Pulsar.Decoding;
using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>The inverse MDCT by its FFT against the sums of its definition.</summary>
[TestFixture]
public class VorbisTransformTests
{
    [TestCase(64)]
    [TestCase(256)]
    public void TheDct4_IsTheSumsOfItsDefinition(int size)
    {
        var random = new Random(size);
        var lines = new float[size / 2];
        for (var index = 0; index < lines.Length; index++)
        {
            lines[index] = random.NextSingle() * 2 - 1;
        }

        var dct = new VorbisTransform(size).Dct4(lines).ToArray();
        var half = lines.Length;
        for (var m = 0; m < half; m++)
        {
            var sum = 0.0;
            for (var k = 0; k < half; k++)
            {
                sum += lines[k] * Math.Cos(Math.PI / half * (m + 0.5) * (k + 0.5));
            }

            Assert.That(dct[m], Is.EqualTo(sum).Within(1e-4), $"line {m}");
        }
    }

    [TestCase(64)]
    [TestCase(256)]
    [TestCase(2048)]
    [TestCase(8192)]
    public void TheBlock_IsTheSumsOfItsDefinition(int size)
    {
        var random = new Random(size);
        var lines = new float[size / 2];
        for (var index = 0; index < lines.Length; index++)
        {
            lines[index] = random.NextSingle() * 2 - 1;
        }

        var samples = new float[size];
        new VorbisTransform(size).Inverse(lines, samples);

        var most = 0.0;
        for (var at = 0; at < size; at += size >= 2048 ? 7 : 1)
        {
            var sum = 0.0;
            for (var k = 0; k < lines.Length; k++)
            {
                sum += lines[k] * Math.Cos(2 * Math.PI / size * (at + 0.5 + size / 4.0) * (k + 0.5));
            }

            most = Math.Max(most, Math.Abs(sum - samples[at]));
        }

        // Of sums of n/2 values of up to 1: a few millionths of them.
        Assert.That(most, Is.LessThan(size * 2e-6), $"block of {size}");
    }

    [TestCase(64)]
    [TestCase(256)]
    [TestCase(2048)]
    public void TheLines_AreTheSumsOfTheirDefinition(int size)
    {
        var random = new Random(size + 1);
        var samples = new float[size];
        for (var index = 0; index < size; index++)
        {
            samples[index] = random.NextSingle() * 2 - 1;
        }

        var lines = new float[size / 2];
        new VorbisTransform(size).Forward(samples, lines);

        var most = 0.0;
        for (var k = 0; k < lines.Length; k += size >= 2048 ? 7 : 1)
        {
            var sum = 0.0;
            for (var at = 0; at < size; at++)
            {
                sum += samples[at] * Math.Cos(2 * Math.PI / size * (at + 0.5 + size / 4.0) * (k + 0.5));
            }

            most = Math.Max(most, Math.Abs(4.0 / size * sum - lines[k]));
        }

        Assert.That(most, Is.LessThan(1e-5), $"block of {size}");
    }

    // Blocks windowed by the Vorbis window going in and coming out, half over each other, add back to the sound.
    [Test]
    public void OverlappedBlocks_AddBackToTheSound()
    {
        const int size = 256;
        var transform = new VorbisTransform(size);
        var window = new float[size];
        for (var index = 0; index < size; index++)
        {
            var slope = Math.Sin((index % (size / 2) + 0.5) / (size / 2) * Math.PI / 2);
            var rising = Math.Sin(Math.PI / 2 * slope * slope);
            window[index] = (float)(index < size / 2 ? rising : Math.Sqrt(1 - rising * rising));
        }

        var random = new Random(5);
        var sound = new float[size * 4];
        for (var index = 0; index < sound.Length; index++)
        {
            sound[index] = random.NextSingle() * 2 - 1;
        }

        var output = new float[sound.Length];
        var block = new float[size];
        var lines = new float[size / 2];
        for (var start = 0; start + size <= sound.Length; start += size / 2)
        {
            for (var index = 0; index < size; index++)
            {
                block[index] = sound[start + index] * window[index];
            }

            transform.Forward(block, lines);
            transform.Inverse(lines, block);
            for (var index = 0; index < size; index++)
            {
                output[start + index] += block[index] * window[index];
            }
        }

        for (var index = size / 2; index < sound.Length - size / 2; index++)
        {
            Assert.That(output[index], Is.EqualTo(sound[index]).Within(1e-4), $"sample {index}");
        }
    }
}
