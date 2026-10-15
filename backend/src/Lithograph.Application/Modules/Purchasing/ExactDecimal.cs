using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace Lithograph.Application.Modules.Purchasing;

/// <summary>
/// A decimal kept as an integer coefficient and a scale. Multiplication does not round
/// and does not use binary floating point (A-PUR-29).
/// </summary>
public readonly struct ExactDecimal : IEquatable<ExactDecimal>
{
    private readonly BigInteger coefficient;

    private readonly int scale;

    private ExactDecimal(BigInteger coefficient, int scale)
    {
        this.coefficient = coefficient;
        this.scale = scale;
    }

    public static ExactDecimal FromDecimal(decimal value)
    {
        var bits = decimal.GetBits(value);
        var valueScale = (bits[3] >> 16) & 0x7F;
        Span<byte> bytes = stackalloc byte[13];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, bits[0]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[4..], bits[1]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[8..], bits[2]);
        var magnitude = new BigInteger(bytes);
        if ((bits[3] & unchecked((int)0x80000000)) != 0)
        {
            magnitude = -magnitude;
        }

        return new ExactDecimal(magnitude, valueScale);
    }

    public static ExactDecimal Multiply(ExactDecimal left, ExactDecimal right) =>
        new(left.coefficient * right.coefficient, left.scale + right.scale);

    public string ToCanonicalString()
    {
        var digits = coefficient;
        var places = scale;
        if (digits.Sign < 0)
        {
            throw new InvalidOperationException("A purchase reference is positive.");
        }

        while (places > 0 && digits % 10 == 0)
        {
            digits /= 10;
            places--;
        }

        var text = digits.ToString(CultureInfo.InvariantCulture);
        if (places == 0)
        {
            return text;
        }

        if (text.Length <= places)
        {
            text = text.PadLeft(places + 1, '0');
        }

        return string.Concat(text.AsSpan(0, text.Length - places), ".", text.AsSpan(text.Length - places));
    }

    public bool Equals(ExactDecimal other)
    {
        var places = Math.Max(scale, other.scale);
        return Shift(coefficient, places - scale) == Shift(other.coefficient, places - other.scale);
    }

    public override bool Equals(object? obj) => obj is ExactDecimal other && Equals(other);

    public override int GetHashCode() => ToCanonicalString().GetHashCode(StringComparison.Ordinal);

    private static BigInteger Shift(BigInteger value, int places) =>
        places == 0 ? value : value * BigInteger.Pow(10, places);
}
