using System;
using Adamantium.Mathematics;
using MessagePack;
using MessagePack.Formatters;

namespace Adamantium.Graphics.Core.Models;

/// <summary>
/// A <see cref="WorldPosition"/> as its nanometres along X, Y and Z, each two halves of 64 bits: exact, where the
/// contractless resolver would take its meters' doubles.
/// </summary>
public sealed class WorldPositionFormatter : IMessagePackFormatter<WorldPosition>
{
    public void Serialize(ref MessagePackWriter writer, WorldPosition value, MessagePackSerializerOptions options)
    {
        writer.WriteArrayHeader(6);
        Write(ref writer, value.NanometresX);
        Write(ref writer, value.NanometresY);
        Write(ref writer, value.NanometresZ);
    }

    public WorldPosition Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options)
    {
        if (reader.ReadArrayHeader() != 6)
        {
            throw new MessagePackSerializationException("A world position is six halves of nanometres.");
        }

        var x = Read(ref reader);
        var y = Read(ref reader);
        var z = Read(ref reader);
        return WorldPosition.FromNanometres(x, y, z);
    }

    private static void Write(ref MessagePackWriter writer, Int128 nanometres)
    {
        writer.Write((ulong)(nanometres >> 64));
        writer.Write((ulong)nanometres);
    }

    private static Int128 Read(ref MessagePackReader reader)
    {
        var upper = reader.ReadUInt64();
        var lower = reader.ReadUInt64();
        return new Int128(upper, lower);
    }
}
