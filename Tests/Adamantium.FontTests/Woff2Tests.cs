using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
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
            var font = File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, WoffFonts.Sarabun_Regular));
            var compressedLength = BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(20));
            var start = font.Length - compressedLength;
            var tables = Brotli.Decode(font.AsSpan(start, compressedLength));

            var longer = new byte[tables.Length + 4096];
            tables.CopyTo(longer, 0);
            var packed = new byte[BrotliEncoder.GetMaxCompressedLength(longer.Length)];
            Assert.That(BrotliEncoder.TryCompress(longer, packed, out var packedLength, 9, 22), Is.True);
            var damaged = font.AsSpan(0, start).ToArray().Concat(packed.AsSpan(0, packedLength).ToArray()).ToArray();
            BinaryPrimitives.WriteInt32BigEndian(damaged.AsSpan(8), damaged.Length);
            BinaryPrimitives.WriteInt32BigEndian(damaged.AsSpan(20), packedLength);

            var error = Assert.Throws<InvalidDataException>(() => Typeface.LoadFont(damaged, 3));
            Assert.That(error.Message, Does.Contain($"{tables.Length} bytes"));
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