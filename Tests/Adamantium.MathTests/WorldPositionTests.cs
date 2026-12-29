using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using NUnit.Framework;

namespace Adamantium.MathTests;

[TestFixture]
public class WorldPositionTests
{
    [Test]
    public void APosition_MovesByAVector_AndTwoDifferByOne()
    {
        var start = new WorldPosition(1e9, -2e9, 3);
        var moved = start + new Vector3F(0.25f, -0.5f, 1);

        Assert.Multiple(() =>
        {
            Assert.That(moved.X, Is.EqualTo(1e9 + 0.25));
            Assert.That(moved.Y, Is.EqualTo(-2e9 - 0.5));
            Assert.That(moved.Z, Is.EqualTo(4));
            Assert.That(moved - start, Is.EqualTo(new Vector3<double>(0.25, -0.5, 1)));
            Assert.That(moved - new Vector3F(0.25f, -0.5f, 1), Is.EqualTo(start));
            Assert.That(start + new Vector3<double>(1, 1, 1) - new Vector3<double>(1, 1, 1), Is.EqualTo(start));
        });
    }

    // Meters made nanometers and back through 64 bits where they fit come out as through 128 everywhere: near the
    // origin, either side of where a long ends, and far out.
    [Test]
    public void MetersAndNanometers_AreTheSame_WithinALongAndPastIt()
    {
        var random = new Random(7);
        var meters = new List<double> { 0.1, -0.1, 0.5e-9, -0.5e-9, 1.0000000005, 123456789.123456789, 9e9, -9e9,
            9e9 - 0.25, 9e9 + 0.75, -9e9 - 0.75, 9.2233720368e9, -9.2233720369e9, 1e12 + 0.3, -3.7e20 };
        for (var i = 0; i < 2000; i++)
            meters.Add((random.NextDouble() * 2 - 1) * Math.Pow(10, random.Next(-9, 22)));

        Assert.Multiple(() =>
        {
            foreach (var at in meters)
            {
                var whole = Math.Truncate(at);
                var nanometers = (Int128)whole * 1_000_000_000
                                 + (Int128)Math.Round((at - whole) * 1e9, MidpointRounding.AwayFromZero);
                var position = new WorldPosition(at, 0, 0);
                Assert.That(position.NanometersX, Is.EqualTo(nanometers), $"{at:R} m in nanometers");
                Assert.That(position.X, Is.EqualTo((double)nanometers / 1e9), $"{at:R} m back");
            }
        });
    }

    // Far from the origin the way between two near points keeps what float can hold, as a frame's own numbers.
    [Test]
    public void TheOffsetFromANearOrigin_IsExactFarAway()
    {
        var origin = new WorldPosition(1e9, 1e9, 1e9);
        var point = origin + new Vector3F(0.001f, -0.002f, 0.003f);

        Assert.That((point.OffsetFrom(origin) - new Vector3F(0.001f, -0.002f, 0.003f)).Length(), Is.LessThan(1e-6f));
    }

    [Test]
    public void Lerp_GoesTheShareOfTheWay()
    {
        var from = new WorldPosition(1e9, 0, 0);
        var to = new WorldPosition(1e9 + 10, 4, -2);

        Assert.That(WorldPosition.Lerp(from, to, 0.25), Is.EqualTo(new WorldPosition(1e9 + 2.5, 1, -0.5)));
    }

    [Test]
    public void Positions_AreEqualByTheirPlace()
    {
        var position = new WorldPosition(new Vector3<double>(1, 2, 3));

        Assert.Multiple(() =>
        {
            Assert.That(position, Is.EqualTo(new WorldPosition(1, 2, 3)));
            Assert.That(position == new WorldPosition(new Vector3F(1, 2, 3)), Is.True);
            Assert.That(position != WorldPosition.Zero, Is.True);
            Assert.That(position.GetHashCode(), Is.EqualTo(new WorldPosition(1, 2, 3).GetHashCode()));
            Assert.That(position.ToVector(), Is.EqualTo(new Vector3<double>(1, 2, 3)));
        });
    }

    // A position is a place: no NaN, nothing endless, nothing past the world's reach - neither made nor moved to.
    [Test]
    public void APositionThatIsNoPlace_IsRefused()
    {
        var position = new WorldPosition(1, 2, 3);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new WorldPosition(1, double.NaN, 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new WorldPosition(double.PositiveInfinity, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = new WorldPosition(2e29, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => _ = position + new Vector3<double>(0, double.NaN, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => position.Z = double.NegativeInfinity);
            Assert.Throws<OverflowException>(() =>
                _ = new WorldPosition(1.6e29, 0, 0) + new Vector3<double>(1.6e29, 0, 0));
        });
    }

    // Held in whole nanometers: as exactly a light year off - and past a galaxy's width - as at the origin.
    [Test]
    public void FarOut_ANanometer_IsKept()
    {
        foreach (var far in new[] { 9.4607e15, 1e21, 1e26 })
        {
            var origin = new WorldPosition(far, -far, far);
            var point = origin + new Vector3<double>(1e-9, -2.5e-6, 0.125);

            Assert.Multiple(() =>
            {
                Assert.That(point - origin, Is.EqualTo(new Vector3<double>(1e-9, -2.5e-6, 0.125)), $"{far:E0} m out");
                Assert.That(point.NanometersX - origin.NanometersX, Is.EqualTo((Int128)1), $"{far:E0} m out");
                Assert.That(point.OffsetFrom(origin), Is.EqualTo(new Vector3F(1e-9f, -2.5e-6f, 0.125f)),
                    $"{far:E0} m out");
                Assert.That(point - new Vector3<double>(1e-9, -2.5e-6, 0.125), Is.EqualTo(origin), $"{far:E0} m out");
            });
        }
    }

    // Written as exact meters, read back to the nanometer - past the digits a double holds - in the invariant culture.
    [Test]
    public void APosition_IsWrittenAndReadBack_Exactly()
    {
        var point = WorldPosition.FromNanometers(Int128.Parse("149597870700000000001"), -1_500_000_000, 0);

        Assert.Multiple(() =>
        {
            Assert.That(point.ToString(), Is.EqualTo("149597870700.000000001, -1.5, 0"));
            Assert.That(WorldPosition.Parse(point.ToString()), Is.EqualTo(point));
            Assert.That(WorldPosition.Parse("149597870700.000000001 -1.5 0"), Is.EqualTo(point));
            Assert.That(WorldPosition.Parse("1E+21, -2.5e-3, 0.0000000004"),
                Is.EqualTo(WorldPosition.FromNanometers(
                    Int128.Parse("1000000000000000000000000000000"), -2_500_000, 0)));
            Assert.That(WorldPosition.Parse("0.0000000005, -0.0000000005, 0.00000000049"),
                Is.EqualTo(WorldPosition.FromNanometers(1, -1, 0)), "rounded half away from zero");
            Assert.That(point.ToString(null, new System.Globalization.CultureInfo("ru-RU")),
                Is.EqualTo("149597870700,000000001; -1,5; 0"));
            Assert.Throws<FormatException>(() => WorldPosition.Parse("1, 2"));
            Assert.Throws<FormatException>(() => WorldPosition.Parse("1, x, 2"));
            Assert.Throws<OverflowException>(() => WorldPosition.Parse("1e30, 0, 0"));
        });
    }

    // As a field's meters are typed: one at a time, the others unchanged.
    [Test]
    public void AMeterSet_ChangesOnlyItsAxis()
    {
        var position = new WorldPosition(1e9, 2, 3);

        position.Y = -7.5;

        Assert.That(position, Is.EqualTo(new WorldPosition(1e9, -7.5, 3)));
    }

    // One axis replaced far out leaves the others exact to the nanometer, past what a double holds of them.
    [Test]
    public void AnAxisReplaced_KeepsTheOthersExactly()
    {
        var far = Int128.Parse("1000000000000000000000000000001");
        var position = WorldPosition.FromNanometers(far, 5, -far);

        Assert.Multiple(() =>
        {
            Assert.That(position.WithY(-2.5), Is.EqualTo(WorldPosition.FromNanometers(far, -2_500_000_000, -far)));
            Assert.That(position.WithX(0), Is.EqualTo(WorldPosition.FromNanometers(0, 5, -far)));
            Assert.That(position.WithZ(1), Is.EqualTo(WorldPosition.FromNanometers(far, 5, 1_000_000_000)));
        });
    }

    // Each axis as exact text - what an editor shows every digit of - read and written to the nanometer, the others
    // unchanged.
    [Test]
    public void AnAxisAsText_IsExact_BothWays()
    {
        var far = Int128.Parse("1000000000000000000000000000001");
        var position = WorldPosition.FromNanometers(far, -2_500_000_000, 0);
        var texts = new[] { position.XText, position.YText, position.ZText };

        position.ZText = "-1000000000000.000000007";
        position.XText = "0.5";

        Assert.Multiple(() =>
        {
            Assert.That(texts, Is.EqualTo(new[] { "1000000000000000000000.000000001", "-2.5", "0" }));
            Assert.That(position, Is.EqualTo(WorldPosition.FromNanometers(500_000_000, -2_500_000_000,
                -Int128.Parse("1000000000000000000007"))));
            Assert.Throws<FormatException>(() => position.YText = "a");
            Assert.Throws<OverflowException>(() => position.YText = "1e30");
        });
    }

    // The way past the last whole period is taken in nanometers: as exact a light year out as at the origin, and never
    // below zero.
    [Test]
    public void TheRemainder_IsExactFarOut_AndNeverBelowNought()
    {
        var far = Int128.Parse("1000000000000000000000000000000");
        var position = WorldPosition.FromNanometers(far + 250_000_000, -far - 250_000_000, 30_000_000);

        var rest = position.Remainder(0.1);

        Assert.Multiple(() =>
        {
            Assert.That(rest.X, Is.EqualTo(0.05).Within(1e-12));
            Assert.That(rest.Y, Is.EqualTo(0.05).Within(1e-12));
            Assert.That(rest.Z, Is.EqualTo(0.03).Within(1e-12));
            Assert.Throws<ArgumentOutOfRangeException>(() => position.Remainder(0));
        });
    }
}
