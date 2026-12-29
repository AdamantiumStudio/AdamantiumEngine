using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Adamantium.Mathematics;

/// <summary>
/// A point of the world: where a body, an entity or a camera stands, held as closely far from the origin as near it -
/// whole nanometers along each axis, in 128 bits: ±1.7·10²⁹ m, more than the universe one sees. Two positions
/// differ by a vector; a position moves by one. Written and read as exact decimal meters, nine places at most. Its
/// meters are set one by one as a field's are typed.
/// </summary>
public struct WorldPosition : IEquatable<WorldPosition>, IFormattable
{
    /// <summary>How many nanometers make a meter: the step a position is held in.</summary>
    public const double NanometersAMeter = 1e9;

    /// <summary>How far from the origin a position reaches along an axis, in meters.</summary>
    public static readonly double MaxMeters = (double)Int128.MaxValue / NanometersAMeter;

    private static readonly BigInteger MaxNanometers = (BigInteger)Int128.MaxValue;

    // Whole meters whose nanometers, with up to a meter more, fit in a long.
    private const double LongMeters = 9e9;

    private Int128 x;
    private Int128 y;
    private Int128 z;

    /// <summary>The point at <paramref name="x"/>, <paramref name="y"/> and <paramref name="z"/> meters, each rounded
    /// to the nanometer.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public WorldPosition(double x, double y, double z)
    {
        this.x = Nanometers(x, nameof(x));
        this.y = Nanometers(y, nameof(y));
        this.z = Nanometers(z, nameof(z));
    }

    /// <summary>The point <paramref name="position"/> meters from the origin.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public WorldPosition(Vector3<double> position) : this(position.X, position.Y, position.Z)
    {
    }

    /// <summary>The point <paramref name="position"/> meters from the origin, given in float.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a number or endless.</exception>
    public WorldPosition(Vector3<float> position) : this(position.X, position.Y, position.Z)
    {
    }

    private WorldPosition(Int128 x, Int128 y, Int128 z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    /// <summary>The world's origin.</summary>
    public static WorldPosition Zero => default;

    /// <summary>The point <paramref name="x"/>, <paramref name="y"/> and <paramref name="z"/> nanometers from the
    /// origin, exactly.</summary>
    public static WorldPosition FromNanometers(Int128 x, Int128 y, Int128 z) => new(x, y, z);

    /// <summary>Meters along X from the origin; far out, as closely as a double holds them.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Set to what is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public double X
    {
        readonly get => Meters(x);
        set => x = Nanometers(value, nameof(X));
    }

    /// <summary>Meters along Y from the origin; far out, as closely as a double holds them.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Set to what is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public double Y
    {
        readonly get => Meters(y);
        set => y = Nanometers(value, nameof(Y));
    }

    /// <summary>Meters along Z from the origin; far out, as closely as a double holds them.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Set to what is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public double Z
    {
        readonly get => Meters(z);
        set => z = Nanometers(value, nameof(Z));
    }

    /// <summary>Nanometers along X from the origin, exactly.</summary>
    public readonly Int128 NanometersX => x;

    /// <summary>Nanometers along Y from the origin, exactly.</summary>
    public readonly Int128 NanometersY => y;

    /// <summary>Nanometers along Z from the origin, exactly.</summary>
    public readonly Int128 NanometersZ => z;

    /// <summary>Meters along X from the origin as exact invariant text - "1000000000000.000000001" - what an editor
    /// shows every digit of; set, read as <see cref="ParseMeters"/> reads it.</summary>
    /// <exception cref="FormatException">Set to what is not a number.</exception>
    /// <exception cref="OverflowException">Set beyond <see cref="MaxMeters"/>.</exception>
    public string XText
    {
        readonly get => Exact(x, NumberFormatInfo.InvariantInfo);
        set => x = ParseMeters(value);
    }

    /// <summary>Meters along Y from the origin as exact invariant text; see <see cref="XText"/>.</summary>
    /// <exception cref="FormatException">Set to what is not a number.</exception>
    /// <exception cref="OverflowException">Set beyond <see cref="MaxMeters"/>.</exception>
    public string YText
    {
        readonly get => Exact(y, NumberFormatInfo.InvariantInfo);
        set => y = ParseMeters(value);
    }

    /// <summary>Meters along Z from the origin as exact invariant text; see <see cref="XText"/>.</summary>
    /// <exception cref="FormatException">Set to what is not a number.</exception>
    /// <exception cref="OverflowException">Set beyond <see cref="MaxMeters"/>.</exception>
    public string ZText
    {
        readonly get => Exact(z, NumberFormatInfo.InvariantInfo);
        set => z = ParseMeters(value);
    }

    /// <summary>The point as meters from the origin; far out, as closely as a double holds them - a way between two
    /// points is taken exactly by <see cref="op_Subtraction(WorldPosition, WorldPosition)"/>.</summary>
    public readonly Vector3<double> ToVector() => new(Meters(x), Meters(y), Meters(z));

    /// <summary>The way from <paramref name="origin"/> to this point in float, for a point near it: a frame's own
    /// numbers.</summary>
    public readonly Vector3<float> OffsetFrom(WorldPosition origin) => (this - origin).As<float>();

    /// <summary>The point with its meters along X set to <paramref name="meters"/>, the others unchanged.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="meters"/> is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public readonly WorldPosition WithX(double meters) => new(Nanometers(meters, nameof(meters)), y, z);

    /// <summary>The point with its meters along Y set to <paramref name="meters"/>, the others unchanged.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="meters"/> is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public readonly WorldPosition WithY(double meters) => new(x, Nanometers(meters, nameof(meters)), z);

    /// <summary>The point with its meters along Z set to <paramref name="meters"/>, the others unchanged.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="meters"/> is not a number, endless, or beyond
    /// <see cref="MaxMeters"/>.</exception>
    public readonly WorldPosition WithZ(double meters) => new(x, y, Nanometers(meters, nameof(meters)));

    /// <summary>How far past the last whole <paramref name="period"/> from the origin the point stands along each axis,
    /// in [0, <paramref name="period"/>): taken exactly in nanometers, so it holds however far out the point is - the
    /// period itself rounded to the nanometer.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="period"/> is not at least a nanometer.</exception>
    public readonly Vector3<double> Remainder(double period)
    {
        var step = Nanometers(period, nameof(period));
        if (step <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(period), period, "A period is at least a nanometer.");
        }

        return new Vector3<double>(Meters(Remainder(x, step)), Meters(Remainder(y, step)), Meters(Remainder(z, step)));
    }

    /// <summary>The point <paramref name="amount"/> of the way from <paramref name="from"/> to
    /// <paramref name="to"/>.</summary>
    public static WorldPosition Lerp(WorldPosition from, WorldPosition to, double amount) =>
        from + (to - from) * amount;

    public static WorldPosition operator +(WorldPosition position, Vector3<float> offset) =>
        position + offset.As<double>();

    public static WorldPosition operator -(WorldPosition position, Vector3<float> offset) =>
        position - offset.As<double>();

    /// <exception cref="ArgumentOutOfRangeException">A coordinate of <paramref name="offset"/> is not a number or
    /// endless, or the point it leads to lies beyond <see cref="MaxMeters"/>.</exception>
    public static WorldPosition operator +(WorldPosition position, Vector3<double> offset) =>
        new(checked(position.x + Nanometers(offset.X, nameof(offset))),
            checked(position.y + Nanometers(offset.Y, nameof(offset))),
            checked(position.z + Nanometers(offset.Z, nameof(offset))));

    /// <exception cref="ArgumentOutOfRangeException">A coordinate of <paramref name="offset"/> is not a number or
    /// endless, or the point it leads to lies beyond <see cref="MaxMeters"/>.</exception>
    public static WorldPosition operator -(WorldPosition position, Vector3<double> offset) =>
        new(checked(position.x - Nanometers(offset.X, nameof(offset))),
            checked(position.y - Nanometers(offset.Y, nameof(offset))),
            checked(position.z - Nanometers(offset.Z, nameof(offset))));

    /// <summary>The way from <paramref name="from"/> to <paramref name="to"/>: taken exactly, then made meters - as
    /// closely near each other as far from the origin.</summary>
    public static Vector3<double> operator -(WorldPosition to, WorldPosition from) =>
        new(Meters(checked(to.x - from.x)), Meters(checked(to.y - from.y)), Meters(checked(to.z - from.z)));

    public static bool operator ==(WorldPosition left, WorldPosition right) => left.Equals(right);

    public static bool operator !=(WorldPosition left, WorldPosition right) => !left.Equals(right);

    public readonly bool Equals(WorldPosition other) => x == other.x && y == other.y && z == other.z;

    public override readonly bool Equals(object obj) => obj is WorldPosition other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(x, y, z);

    /// <summary>The point written as its exact meters along X, Y and Z, separated by ", ", in the invariant culture -
    /// as <see cref="Parse"/> reads it back.</summary>
    public override readonly string ToString() => ToString(null, CultureInfo.InvariantCulture);

    /// <summary>The point written for <paramref name="formatProvider"/>: with no <paramref name="format"/>, its exact
    /// meters separated by ", " - with a list separator of a comma, by "; "; with one, each meter's double so
    /// formatted.</summary>
    public readonly string ToString(string format, IFormatProvider formatProvider)
    {
        var numbers = NumberFormatInfo.GetInstance(formatProvider);
        var separator = numbers.NumberDecimalSeparator == "," ? "; " : ", ";
        if (format != null)
        {
            return string.Join(separator, X.ToString(format, formatProvider), Y.ToString(format, formatProvider),
                Z.ToString(format, formatProvider));
        }

        return string.Join(separator, Exact(x, numbers), Exact(y, numbers), Exact(z, numbers));
    }

    /// <summary>The point written as its meters along X, Y and Z - "x y z" or "x, y, z", each a decimal number in the
    /// invariant culture, an exponent allowed - read exactly to the nanometer, past a double's digits; finer digits are
    /// rounded half away from zero.</summary>
    /// <exception cref="FormatException">The text does not hold three numbers.</exception>
    /// <exception cref="OverflowException">A number lies beyond <see cref="MaxMeters"/>.</exception>
    public static WorldPosition Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var parts = value.Split([',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3)
        {
            throw new FormatException($"A position is three numbers of meters, not \"{value}\".");
        }

        return new WorldPosition(ParseMeters(parts[0]), ParseMeters(parts[1]), ParseMeters(parts[2]));
    }

    /// <summary>A number of meters - a decimal number in the invariant culture, an exponent allowed - read exactly as
    /// nanometers; finer digits are rounded half away from zero.</summary>
    /// <exception cref="FormatException">The text is not a number.</exception>
    /// <exception cref="OverflowException">The number lies beyond <see cref="MaxMeters"/>.</exception>
    public static Int128 ParseMeters(ReadOnlySpan<char> text)
    {
        var at = 0;
        var negative = false;
        if (at < text.Length && (text[at] == '-' || text[at] == '+'))
        {
            negative = text[at] == '-';
            at++;
        }

        var digits = BigInteger.Zero;
        var digitCount = 0;
        var placesAfterPoint = 0;
        var afterPoint = false;
        for (; at < text.Length; at++)
        {
            var c = text[at];
            if (c >= '0' && c <= '9')
            {
                digits = digits * 10 + (c - '0');
                digitCount++;
                if (afterPoint)
                {
                    placesAfterPoint++;
                }
            }
            else if (c == '.' && !afterPoint)
            {
                afterPoint = true;
            }
            else
            {
                break;
            }
        }

        if (digitCount == 0)
        {
            throw new FormatException($"\"{text}\" is not a number of meters.");
        }

        var exponent = 0;
        if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
        {
            if (!int.TryParse(text[(at + 1)..], NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out exponent)
                || Math.Abs(exponent) > 1000)
            {
                throw new FormatException($"\"{text}\" is not a number of meters.");
            }

            at = text.Length;
        }

        if (at != text.Length)
        {
            throw new FormatException($"\"{text}\" is not a number of meters.");
        }

        // Nanometers: nine places past the point.
        var shift = exponent - placesAfterPoint + 9;
        BigInteger nanometers;
        if (shift >= 0)
        {
            nanometers = digits * BigInteger.Pow(10, shift);
        }
        else
        {
            var divisor = BigInteger.Pow(10, -shift);
            nanometers = BigInteger.DivRem(digits, divisor, out var left);
            if (left * 2 >= divisor)
            {
                nanometers++;
            }
        }

        if (nanometers > MaxNanometers)
        {
            throw new OverflowException($"{text} m lies beyond the world's {MaxMeters:E3} m.");
        }

        var whole = (Int128)nanometers;
        return negative ? -whole : whole;
    }

    // Within 64 bits - 9.2·10⁹ m - through long, which the processor converts itself: the same double, rounded
    // alike.
    private static double Meters(Int128 nanometers) =>
        (nanometers >= long.MinValue && nanometers <= long.MaxValue ? (long)nanometers : (double)nanometers)
        / NanometersAMeter;

    private static Int128 Remainder(Int128 nanometers, Int128 step)
    {
        var rest = nanometers % step;
        return rest < 0 ? rest + step : rest;
    }

    private static Int128 Nanometers(double meters, string name)
    {
        if (!double.IsFinite(meters) || Math.Abs(meters) > MaxMeters)
        {
            throw new ArgumentOutOfRangeException(name, meters,
                "A position's meters are a number within the world's reach.");
        }

        // Whole meters exactly, the rest rounded to the nanometer: far out a product with a billion would round away
        // what the double holds. Within 64 bits in long, the processor's own: the same nanometers.
        var whole = Math.Truncate(meters);
        var part = (long)Math.Round((meters - whole) * NanometersAMeter, MidpointRounding.AwayFromZero);
        if (Math.Abs(whole) < LongMeters)
        {
            return (long)whole * 1_000_000_000 + part;
        }

        return checked((Int128)whole * 1_000_000_000 + part);
    }

    // The exact meters: whole, then the nanometers past them with their trailing noughts left off.
    private static string Exact(Int128 nanometers, NumberFormatInfo numbers)
    {
        var negative = nanometers < 0;
        var magnitude = negative ? -(BigInteger)nanometers : (BigInteger)nanometers;
        var whole = BigInteger.DivRem(magnitude, 1_000_000_000, out var part);
        var text = new StringBuilder();
        if (negative)
        {
            text.Append(numbers.NegativeSign);
        }

        text.Append(whole.ToString(CultureInfo.InvariantCulture));
        if (!part.IsZero)
        {
            text.Append(numbers.NumberDecimalSeparator);
            text.Append(part.ToString("D9", CultureInfo.InvariantCulture).TrimEnd('0'));
        }

        return text.ToString();
    }
}
