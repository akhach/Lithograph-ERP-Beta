using System.Globalization;

namespace Lithograph.Application.Modules.Calculation.Engine;

internal enum TokenKind
{
    End,
    Number,
    Identifier,
    Plus,
    Minus,
    Star,
    Slash,
    LeftParen,
    RightParen,
    Comma,
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    FieldId,
}

internal readonly record struct Token(TokenKind Kind, int Offset, decimal Number, string Text);

internal sealed class TokenStream
{
    public required IReadOnlyList<Token> Tokens { get; init; }

    public EngineDiagnostic? Failure { get; init; }
}

internal static class FormulaTokenizer
{
    public static TokenStream Tokenize(string formula)
    {
        if (formula.Length > EngineLimits.FormulaLength)
        {
            return Failed(Limit(EngineLimits.FormulaLength, EngineLimitNames.FormulaLength));
        }

        var tokens = new List<Token>();
        var index = 0;
        while (index < formula.Length)
        {
            var character = formula[index];
            if (character is ' ' or '\t' or '\r' or '\n')
            {
                index++;
                continue;
            }

            if (character > 127)
            {
                return Failed(Syntax(index));
            }

            if (character is >= '0' and <= '9')
            {
                if (!TryNumber(formula, index, out var next, out var number, out var failure))
                {
                    return Failed(failure!);
                }

                tokens.Add(new Token(TokenKind.Number, index, number, ""));
                index = next;
                continue;
            }

            if (IsLetter(character))
            {
                var start = index;
                index++;
                while (index < formula.Length && IsIdentifier(formula[index]))
                {
                    index++;
                }

                tokens.Add(new Token(TokenKind.Identifier, start, 0m, formula[start..index]));
                continue;
            }

            switch (character)
            {
                case '+':
                    tokens.Add(new Token(TokenKind.Plus, index, 0m, "+"));
                    break;
                case '-':
                    tokens.Add(new Token(TokenKind.Minus, index, 0m, "-"));
                    break;
                case '*':
                    tokens.Add(new Token(TokenKind.Star, index, 0m, "*"));
                    break;
                case '/':
                    tokens.Add(new Token(TokenKind.Slash, index, 0m, "/"));
                    break;
                case '(':
                    tokens.Add(new Token(TokenKind.LeftParen, index, 0m, "("));
                    break;
                case ')':
                    tokens.Add(new Token(TokenKind.RightParen, index, 0m, ")"));
                    break;
                case ',':
                    tokens.Add(new Token(TokenKind.Comma, index, 0m, ","));
                    break;
                case '=':
                    if (index + 1 < formula.Length && formula[index + 1] == '=')
                    {
                        return Failed(Syntax(index));
                    }

                    tokens.Add(new Token(TokenKind.Equal, index, 0m, "="));
                    break;
                case '!':
                    if (index + 1 >= formula.Length || formula[index + 1] != '=')
                    {
                        return Failed(Syntax(index));
                    }

                    tokens.Add(new Token(TokenKind.NotEqual, index, 0m, "!="));
                    index++;
                    break;
                case '<':
                    if (index + 1 < formula.Length && formula[index + 1] == '=')
                    {
                        tokens.Add(new Token(TokenKind.LessOrEqual, index, 0m, "<="));
                        index++;
                    }
                    else
                    {
                        tokens.Add(new Token(TokenKind.Less, index, 0m, "<"));
                    }

                    break;
                case '>':
                    if (index + 1 < formula.Length && formula[index + 1] == '=')
                    {
                        tokens.Add(new Token(TokenKind.GreaterOrEqual, index, 0m, ">="));
                        index++;
                    }
                    else
                    {
                        tokens.Add(new Token(TokenKind.Greater, index, 0m, ">"));
                    }

                    break;
                case '{':
                    if (!TryFieldId(formula, index, out var idEnd, out var fieldId))
                    {
                        return Failed(Syntax(index));
                    }

                    tokens.Add(new Token(TokenKind.FieldId, index, 0m, fieldId));
                    index = idEnd;
                    break;
                default:
                    return Failed(Syntax(index));
            }

            index++;
        }

        tokens.Add(new Token(TokenKind.End, formula.Length, 0m, ""));
        return new TokenStream { Tokens = tokens };
    }

    private static bool TryNumber(
        string formula,
        int start,
        out int next,
        out decimal number,
        out EngineDiagnostic? failure)
    {
        var index = start;
        while (index < formula.Length && formula[index] is >= '0' and <= '9')
        {
            index++;
        }

        var scale = 0;
        if (index < formula.Length && formula[index] == '.')
        {
            index++;
            var fraction = index;
            while (index < formula.Length && formula[index] is >= '0' and <= '9')
            {
                index++;
            }

            scale = index - fraction;
            if (scale == 0)
            {
                next = start;
                number = 0m;
                failure = Syntax(start);
                return false;
            }
        }

        var text = formula[start..index];
        next = index;
        if (!LiteralFits(text, scale))
        {
            number = 0m;
            failure = Precision(start);
            return false;
        }

        try
        {
            number = decimal.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            failure = null;
            return true;
        }
        catch (OverflowException)
        {
            number = 0m;
            failure = Precision(start);
            return false;
        }
        catch (FormatException)
        {
            number = 0m;
            failure = Syntax(start);
            return false;
        }
    }

    internal static bool LiteralFits(string text, int scale)
    {
        if (scale > EngineLimits.DecimalScale)
        {
            return false;
        }

        var dot = text.IndexOf('.');
        var digits = dot < 0 ? text : text.Remove(dot, 1);
        var wholeLength = digits.Length - scale;
        var whole = wholeLength > 0 ? digits[..wholeLength] : "";
        var fraction = scale > 0 ? digits[wholeLength..] : "";
        var body = whole.TrimStart('0') + fraction;
        body = body.TrimEnd('0');
        if (body.Length == 0)
        {
            return true;
        }

        return body.Length <= EngineLimits.LiteralDigits;
    }

    private static bool TryFieldId(string formula, int start, out int end, out string fieldId)
    {
        var index = start + 1;
        var idStart = index;
        while (index < formula.Length && IsFieldId(formula[index]))
        {
            index++;
        }

        var length = index - idStart;
        if (index >= formula.Length || formula[index] != '}' || length is < 1 or > EngineLimits.FieldIdLength)
        {
            end = start;
            fieldId = "";
            return false;
        }

        fieldId = formula[idStart..index];
        end = index;
        return true;
    }

    private static bool IsLetter(char character) => character is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');

    private static bool IsIdentifier(char character) =>
        IsLetter(character) || character is >= '0' and <= '9' || character == '_';

    private static bool IsFieldId(char character) =>
        IsIdentifier(character) || character == '-';

    private static TokenStream Failed(EngineDiagnostic diagnostic) =>
        new()
        {
            Tokens = [],
            Failure = diagnostic,
        };

    private static EngineDiagnostic Syntax(int offset) =>
        new(EngineCodes.Syntax, EngineMessages.Syntax, offset, null);

    private static EngineDiagnostic Precision(int offset) =>
        new(EngineCodes.LiteralPrecision, EngineMessages.LiteralPrecision, offset, null);

    private static EngineDiagnostic Limit(int offset, string name) =>
        new(EngineCodes.LimitExceeded, EngineMessages.Limit, offset, name);
}
