namespace Lithograph.Application.Modules.Calculation.Engine;

internal readonly struct NumericOutcome
{
    private NumericOutcome(bool isValue, decimal value, string? errorCode)
    {
        IsValue = isValue;
        Value = value;
        ErrorCode = errorCode;
    }

    public bool IsValue { get; }

    public decimal Value { get; }

    public string? ErrorCode { get; }

    public static NumericOutcome Ok(decimal value) => new(true, value, null);

    public static NumericOutcome Fail(string code) => new(false, 0m, code);
}

/// <summary>
/// Checked decimal operations. A negative power inverts the base in scientific form
/// before raising, so a representable result is kept when the positive power would
/// be too small to store. Square roots use Newton iteration: a repeated guess is a
/// fixed point, a two-value cycle keeps the candidate whose square is closer to the
/// input (a tie keeps the lesser candidate), and an unfinished step limit is a
/// convergence error. The last guess is not returned.
/// </summary>
internal static class DecimalArithmetic
{
    private static readonly decimal[] PowersOfTen = CreatePowersOfTen();

    internal static NumericOutcome Add(decimal left, decimal right) =>
        Operate(() => left + right, zeroFromNonZero: false, left, right);

    internal static NumericOutcome Subtract(decimal left, decimal right) =>
        Operate(() => left - right, zeroFromNonZero: false, left, right);

    internal static NumericOutcome Multiply(decimal left, decimal right) =>
        Operate(() => left * right, zeroFromNonZero: true, left, right);

    internal static NumericOutcome Divide(decimal left, decimal right)
    {
        if (right == 0m)
        {
            return NumericOutcome.Fail(EngineCodes.DivisionByZero);
        }

        return Operate(() => left / right, zeroFromNonZero: true, left, right);
    }

    internal static NumericOutcome Negate(decimal value) =>
        Operate(() => -value, zeroFromNonZero: false, value, 0m);

    internal static NumericOutcome Absolute(decimal value) =>
        Operate(() => Magnitude(value), zeroFromNonZero: false, value, 0m);

    internal static NumericOutcome Modulo(decimal dividend, decimal divisor)
    {
        if (divisor == 0m)
        {
            return NumericOutcome.Fail(EngineCodes.DivisionByZero);
        }

        try
        {
            var remainder = dividend % divisor;
            if (remainder != 0m && ((remainder < 0m && divisor > 0m) || (remainder > 0m && divisor < 0m)))
            {
                remainder += divisor;
            }

            return NumericOutcome.Ok(remainder);
        }
        catch (OverflowException)
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }
    }

    internal static NumericOutcome Ceiling(decimal value, decimal significance) =>
        ToMultiple(value, significance, towardPositive: true);

    internal static NumericOutcome Floor(decimal value, decimal significance) =>
        ToMultiple(value, significance, towardPositive: false);

    internal static NumericOutcome Round(decimal value, decimal digitsValue, RoundingMode mode)
    {
        if (!IsWhole(digitsValue)
            || digitsValue > EngineLimits.RoundingDigits
            || digitsValue < -EngineLimits.RoundingDigits)
        {
            return NumericOutcome.Fail(EngineCodes.InvalidArgument);
        }

        return Round(value, (int)digitsValue, mode);
    }

    internal static NumericOutcome Round(decimal value, int digits, RoundingMode mode)
    {
        if (digits > EngineLimits.RoundingDigits || digits < -EngineLimits.RoundingDigits)
        {
            return NumericOutcome.Fail(EngineCodes.InvalidArgument);
        }

        try
        {
            if (digits >= 0)
            {
                return NumericOutcome.Ok(decimal.Round(value, digits, Rounding(mode, value)));
            }

            return RoundToPowerOfTen(value, -digits, mode);
        }
        catch (OverflowException)
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }
    }

    /// <summary>
    /// Rounds to a multiple of 10^places without dividing the value by that power first.
    /// The remainder is taken from the integer coefficient, so a nonzero fraction cannot
    /// collapse to zero or land on a midpoint before the mode is applied.
    /// </summary>
    private static NumericOutcome RoundToPowerOfTen(decimal value, int places, RoundingMode mode)
    {
        if (value == 0m)
        {
            return NumericOutcome.Ok(0m);
        }

        var negative = value < 0m;
        var bits = decimal.GetBits(value);
        var scale = (bits[3] >> 16) & 0x7F;
        bits[3] = 0;
        var mantissa = new decimal(bits);
        var power = scale + places;
        decimal quotient;
        decimal remainder;
        if (power >= 29)
        {
            quotient = 0m;
            remainder = mantissa;
        }
        else
        {
            SplitPowerOfTen(mantissa, power, out quotient, out remainder);
        }

        if (remainder == 0m)
        {
            return NumericOutcome.Ok(value);
        }

        var away = mode switch
        {
            RoundingMode.TowardZero => false,
            RoundingMode.AwayFromZero => true,
            RoundingMode.MidpointAwayFromZero => RemainderReachesHalf(remainder, power),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
        var steps = away ? quotient + 1m : quotient;
        if (steps == 0m)
        {
            return NumericOutcome.Ok(0m);
        }

        var magnitude = steps * Pow10(places);
        return NumericOutcome.Ok(negative ? -magnitude : magnitude);
    }

    private static bool RemainderReachesHalf(decimal remainder, int power)
    {
        if (power > 29)
        {
            return false;
        }

        return remainder >= 5m * Pow10(power - 1);
    }

    private static void SplitPowerOfTen(decimal mantissa, int power, out decimal quotient, out decimal remainder)
    {
        var bits = decimal.GetBits(mantissa);
        var low = (ulong)(uint)bits[0];
        var mid = (ulong)(uint)bits[1];
        var high = (ulong)(uint)bits[2];
        remainder = 0m;
        var place = 1m;
        for (var step = 0; step < power; step++)
        {
            var digit = DivideByTen(ref high, ref mid, ref low);
            remainder += digit * place;
            place *= 10m;
        }

        quotient = new decimal(unchecked((int)low), unchecked((int)mid), unchecked((int)high), false, 0);
    }

    private static decimal DivideByTen(ref ulong high, ref ulong mid, ref ulong low)
    {
        var incoming = DivideLimb(ref high, 0UL);
        incoming = DivideLimb(ref mid, incoming);
        return DivideLimb(ref low, incoming);
    }

    private static ulong DivideLimb(ref ulong limb, ulong incoming)
    {
        var value = (incoming << 32) + limb;
        limb = value / 10UL;
        return value % 10UL;
    }

    internal static NumericOutcome Power(decimal baseValue, decimal exponentValue)
    {
        if (!IsWhole(exponentValue)
            || exponentValue > EngineLimits.PowerExponent
            || exponentValue < -EngineLimits.PowerExponent)
        {
            return NumericOutcome.Fail(EngineCodes.InvalidArgument);
        }

        var exponent = (int)exponentValue;
        if (baseValue == 0m)
        {
            if (exponent == 0)
            {
                return NumericOutcome.Fail(EngineCodes.InvalidArgument);
            }

            if (exponent < 0)
            {
                return NumericOutcome.Fail(EngineCodes.DivisionByZero);
            }

            return NumericOutcome.Ok(0m);
        }

        if (exponent == 0)
        {
            return NumericOutcome.Ok(1m);
        }

        var negative = baseValue < 0m && (exponent & 1) != 0;
        if (!TryNormalize(Magnitude(baseValue), out var mantissa, out var scale))
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }

        var power = exponent;
        if (exponent < 0)
        {
            var inverted = 1m / mantissa;
            var invertedScale = -scale;
            if (inverted < 1m)
            {
                inverted *= 10m;
                invertedScale--;
            }

            if (inverted >= 10m)
            {
                inverted /= 10m;
                invertedScale++;
            }

            mantissa = inverted;
            scale = invertedScale;
            power = -exponent;
        }

        var powered = PositivePower(mantissa, power);
        var ten = powered.Exponent + ((long)scale * power);
        return Materialize(powered.Mantissa, ten, negative);
    }

    internal static NumericOutcome SquareRoot(decimal value, int maxSteps)
    {
        if (value < 0m)
        {
            return NumericOutcome.Fail(EngineCodes.InvalidArgument);
        }

        if (value == 0m)
        {
            return NumericOutcome.Ok(0m);
        }

        if (!TryNormalize(value, out var mantissa, out var exponent))
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }

        if ((exponent & 1) != 0)
        {
            mantissa *= 10m;
            exponent--;
        }

        if (!TryConverge(mantissa, maxSteps, out var root))
        {
            return NumericOutcome.Fail(EngineCodes.NumericConvergence);
        }

        var half = exponent / 2;
        while (root >= 10m)
        {
            root /= 10m;
            half++;
        }

        return Materialize(root, half, negative: false);
    }

    internal static decimal ChooseOscillatingRoot(decimal value, decimal left, decimal right)
    {
        var leftDistance = SquareDistance(value, left);
        var rightDistance = SquareDistance(value, right);
        if (leftDistance < rightDistance)
        {
            return left;
        }

        if (rightDistance < leftDistance)
        {
            return right;
        }

        return left < right ? left : right;
    }

    internal static bool IsWhole(decimal value) => value == decimal.Truncate(value);

    internal static int Scale(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7F;

    private static NumericOutcome ToMultiple(decimal value, decimal significance, bool towardPositive)
    {
        if (significance <= 0m)
        {
            return NumericOutcome.Fail(EngineCodes.InvalidArgument);
        }

        try
        {
            var remainder = value % significance;
            if (remainder == 0m)
            {
                return NumericOutcome.Ok(value);
            }

            decimal result;
            if (towardPositive)
            {
                result = remainder > 0m ? value - remainder + significance : value - remainder;
            }
            else
            {
                result = remainder > 0m ? value - remainder : value - remainder - significance;
            }

            return NumericOutcome.Ok(result);
        }
        catch (OverflowException)
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }
    }

    private static bool TryConverge(decimal value, int maxSteps, out decimal root)
    {
        root = 0m;
        if (maxSteps < 1)
        {
            return false;
        }

        var guess = value > 1m ? (value / 2m) + 0.5m : 1m;
        var previous = guess;
        var hasPrevious = false;
        for (var step = 0; step < maxSteps; step++)
        {
            decimal next;
            try
            {
                next = (guess + (value / guess)) / 2m;
            }
            catch (OverflowException)
            {
                return false;
            }
            catch (DivideByZeroException)
            {
                return false;
            }

            if (next == guess)
            {
                root = guess;
                return true;
            }

            if (hasPrevious && next == previous)
            {
                root = ChooseOscillatingRoot(value, guess, next);
                return true;
            }

            previous = guess;
            hasPrevious = true;
            guess = next;
        }

        return false;
    }

    private static decimal SquareDistance(decimal value, decimal candidate)
    {
        try
        {
            var square = candidate * candidate;
            return square >= value ? square - value : value - square;
        }
        catch (OverflowException)
        {
            return decimal.MaxValue;
        }
    }

    private static Scientific PositivePower(decimal mantissa, int exponent)
    {
        var result = new Scientific(1m, 0);
        var factor = new Scientific(mantissa, 0);
        var bits = exponent;
        while (bits > 0)
        {
            if ((bits & 1) == 1)
            {
                result = Scientific.Multiply(result, factor);
            }

            bits >>= 1;
            if (bits > 0)
            {
                factor = Scientific.Multiply(factor, factor);
            }
        }

        return result;
    }

    private static bool TryNormalize(decimal value, out decimal mantissa, out int exponent)
    {
        mantissa = value;
        exponent = 0;
        if (value <= 0m)
        {
            return false;
        }

        while (mantissa >= 10m)
        {
            mantissa /= 10m;
            exponent++;
            if (exponent > 40)
            {
                return false;
            }
        }

        while (mantissa < 1m)
        {
            mantissa *= 10m;
            exponent--;
            if (exponent < -40)
            {
                return false;
            }
        }

        return true;
    }

    private static NumericOutcome Materialize(decimal mantissa, long exponent, bool negative)
    {
        if (exponent > 10_000)
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }

        if (exponent < -10_000)
        {
            return NumericOutcome.Fail(EngineCodes.NumericUnderflow);
        }

        var result = mantissa;
        try
        {
            while (exponent > 0)
            {
                var step = exponent > EngineLimits.DecimalScale ? EngineLimits.DecimalScale : (int)exponent;
                result *= Pow10(step);
                exponent -= step;
            }

            while (exponent < 0)
            {
                var step = exponent < -EngineLimits.DecimalScale ? EngineLimits.DecimalScale : (int)(-exponent);
                result /= Pow10(step);
                if (result == 0m)
                {
                    return NumericOutcome.Fail(EngineCodes.NumericUnderflow);
                }

                exponent += step;
            }

            if (negative)
            {
                result = -result;
            }
        }
        catch (OverflowException)
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }

        if (result == 0m && mantissa != 0m)
        {
            return NumericOutcome.Fail(EngineCodes.NumericUnderflow);
        }

        return NumericOutcome.Ok(result);
    }

    private static NumericOutcome Operate(
        Func<decimal> operation,
        bool zeroFromNonZero,
        decimal left,
        decimal right)
    {
        try
        {
            var result = operation();
            if (zeroFromNonZero && result == 0m && left != 0m && right != 0m)
            {
                return NumericOutcome.Fail(EngineCodes.NumericUnderflow);
            }

            return NumericOutcome.Ok(result);
        }
        catch (OverflowException)
        {
            return NumericOutcome.Fail(EngineCodes.NumericOverflow);
        }
        catch (DivideByZeroException)
        {
            return NumericOutcome.Fail(EngineCodes.DivisionByZero);
        }
    }

    private static decimal Magnitude(decimal value)
    {
        var bits = decimal.GetBits(value);
        bits[3] &= 0x7FFF0000;
        return new decimal(bits);
    }

    private static MidpointRounding Rounding(RoundingMode mode, decimal value) => mode switch
    {
        RoundingMode.MidpointAwayFromZero => MidpointRounding.AwayFromZero,
        RoundingMode.AwayFromZero => value < 0m
            ? MidpointRounding.ToNegativeInfinity
            : MidpointRounding.ToPositiveInfinity,
        RoundingMode.TowardZero => MidpointRounding.ToZero,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    private static decimal Pow10(int exponent) => PowersOfTen[exponent];

    private static decimal[] CreatePowersOfTen()
    {
        var powers = new decimal[EngineLimits.DecimalScale + 1];
        powers[0] = 1m;
        for (var index = 1; index <= EngineLimits.DecimalScale; index++)
        {
            powers[index] = powers[index - 1] * 10m;
        }

        return powers;
    }

    private readonly struct Scientific(decimal mantissa, int exponent)
    {
        public decimal Mantissa { get; } = mantissa;

        public int Exponent { get; } = exponent;

        public static Scientific Multiply(Scientific left, Scientific right)
        {
            var mantissa = left.Mantissa * right.Mantissa;
            var exponent = left.Exponent + right.Exponent;
            while (mantissa >= 10m)
            {
                mantissa /= 10m;
                exponent++;
            }

            return new Scientific(mantissa, exponent);
        }
    }
}
