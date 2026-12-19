using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using Adamantium.Core.Compression;
using Adamantium.Fonts;
using NUnit.Framework;

namespace Adamantium.FontTests
{
    public class Woff2Tests
    {
        internal static class WoffFonts
        {
            public static string Sarabun_Regular;
        }

        static Woff2Tests()
        {
            WoffFonts.Sarabun_Regular = Path.Combine("WoffFonts", "Sarabun-Regular.woff2");
        }
        
        [Test]
        public void LoadWoff2Font()
        {
            var typeFace = Typeface.LoadFont(WoffFonts.Sarabun_Regular, 3);
        }

        // A stream that unpacks to more than its tables' lengths is refused there, not unpacked to its end.
        [Test]
        public void AStreamLongerThanItsTables_IsRefused()
        {
            var tables = SarabunTables(out var font, out var start, out _);
            var damaged = WithTables(font, start, [.. tables, .. new byte[4096]]);

            var error = Assert.Throws<InvalidDataException>(() => Typeface.LoadFont(damaged, 3));
            Assert.That(tables, Has.Length.EqualTo(117820));
            Assert.That(error.Message, Does.Contain($"the {tables.Length} bytes it may unpack to"));
        }

        [Test]
        public void AStreamShorterThanItsTables_IsRefused()
        {
            var tables = SarabunTables(out var font, out var start, out _);
            var damaged = WithTables(font, start, tables[..^100]);

            var error = Assert.Throws<InvalidDataException>(() => Typeface.LoadFont(damaged, 3));
            Assert.That(error.Message, Does.Contain($"{tables.Length - 100} bytes, its tables {tables.Length}"));
        }

        // A table length with a leading zero byte is not a UIntBase128: refused, not read as some other length.
        [Test]
        public void ATableLengthThatIsNotUIntBase128_IsRefused()
        {
            SarabunTables(out var font, out _, out _);
            Assert.That(font[48] & 0x3F, Is.LessThan(63), "the first table has a known tag; its length follows its flags");
            font[49] = 0x80;

            var error = Assert.Throws<InvalidDataException>(() => Typeface.LoadFont(font, 3));
            Assert.That(error.Message, Does.StartWith("The length of table").And.Contain("is not a valid UIntBase128"));
        }

        [Test]
        public void ATransformedLengthThatIsNotUIntBase128_IsRefused()
        {
            SarabunTables(out var font, out _, out var transformedLengthAt);
            Assert.That(transformedLengthAt, Is.GreaterThanOrEqualTo(0), "the font has a transformed table");
            font[transformedLengthAt] = 0x80;

            var error = Assert.Throws<InvalidDataException>(() => Typeface.LoadFont(font, 3));
            Assert.That(error.Message, Does.StartWith("The transformed length of table glyf is not a valid UIntBase128"));
        }

        private static byte[] SarabunTables(out byte[] font, out int start, out int transformedLengthAt)
        {
            font = File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, WoffFonts.Sarabun_Regular));
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(4)), Is.EqualTo(0x00010000u), "one TrueType font");
            Assert.That(BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(28)), Is.Zero, "no metadata after the stream");
            Assert.That(BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(40)), Is.Zero, "no private data after the stream");
            var tableCount = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(12));
            start = 48;
            transformedLengthAt = -1;
            for (var table = 0; table < tableCount; table++)
            {
                var flags = font[start++];
                var known = flags & 0x3F;
                start += known == 63 ? 4 : 0;
                SkipUIntBase128(font, ref start);
                var transform = flags >> 6;
                var transformed = known is 10 or 11 ? transform != 3 : transform != 0;
                if (transformed)
                {
                    transformedLengthAt = transformedLengthAt < 0 ? start : transformedLengthAt;
                    SkipUIntBase128(font, ref start);
                }
            }

            return Brotli.Decode(font.AsSpan(start, BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(20))));
        }

        private static void SkipUIntBase128(byte[] font, ref int at)
        {
            while ((font[at++] & 0x80) != 0)
            {
            }
        }

        private static byte[] WithTables(byte[] font, int start, byte[] tables)
        {
            var packed = new byte[BrotliEncoder.GetMaxCompressedLength(tables.Length)];
            Assert.That(BrotliEncoder.TryCompress(tables, packed, out var packedLength, 9, 22), Is.True);
            byte[] result = [.. font.AsSpan(0, start), .. packed.AsSpan(0, packedLength), .. new byte[3 - (start + packedLength + 3) % 4]];
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(8), result.Length);
            BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(20), packedLength);
            return result;
        }
        
        [Test]
        public void LoadWoff2FontCollectionAsana()
        {
            var typeFace = Typeface.LoadFont(Path.Combine("WoffFonts", "WOFF2Collection", "ASANA.woff2"), 3);
            
        }
        
        // A transformed hmtx (its side bearings left to the glyphs' left edges) reads as the original: its transformed
        // length went unread, and every table after it was read from the wrong place.
        [Test]
        public void ATransformedHmtx_HasTheOriginalsMetrics()
        {
            var folder = Path.Combine(TestContext.CurrentContext.TestDirectory, "ScriptFonts");
            var original = Typeface.LoadFont(Path.Combine(folder, "AdamantiumMarksTest-Kern2.ttf"), 3).GetFont(0);
            var web = Typeface.LoadFont(Path.Combine(folder, "AdamantiumMarksTest-Kern2.hmtx.woff2"), 3).GetFont(0);

            Assert.That(web.GlyphCount, Is.EqualTo(original.GlyphCount));
            for (uint glyph = 0; glyph < original.GlyphCount; glyph++)
            {
                Assert.That((web.GetAdvanceWidth(glyph), web.GetLeftSideBearing(glyph)),
                    Is.EqualTo((original.GetAdvanceWidth(glyph), original.GetLeftSideBearing(glyph))), $"glyph {glyph}");
            }
        }

        [Test]
        public void LoadWoff2FontCollectionNotoSans()
        {
            var typeFace = Typeface.LoadFont(Path.Combine("WoffFonts", "WOFF2Collection", "NotoSansCJK-Regular.woff2"), 3);
            
        }
    }
}