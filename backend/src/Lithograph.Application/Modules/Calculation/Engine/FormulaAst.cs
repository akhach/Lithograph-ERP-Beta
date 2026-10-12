using System.Globalization;

namespace Lithograph.Application.Modules.Calculation.Engine;

internal abstract class Expr(int offset)
{
    public int Offset { get; } = offset;
}

internal sealed class NumberExpr(decimal value, int offset) : Expr(offset)
{
    public decimal Value { get; } = value;
}

internal sealed class BooleanExpr(bool value, int offset) : Expr(offset)
{
    public bool Value { get; } = value;
}

internal sealed class ReferenceExpr(string text, bool isId, int offset) : Expr(offset)
{
    public string Text { get; } = text;

    public bool IsId { get; } = isId;

    public string? ResolvedId { get; set; }
}

internal sealed class UnaryExpr(string op, Expr operand, int offset) : Expr(offset)
{
    public string Operator { get; } = op;

    public Expr Operand { get; } = operand;
}

internal sealed class BinaryExpr(string op, Expr left, Expr right, int offset) : Expr(offset)
{
    public string Operator { get; } = op;

    public Expr Left { get; } = left;

    public Expr Right { get; } = right;
}

internal sealed class CallExpr(string name, IReadOnlyList<Expr> arguments, int offset) : Expr(offset)
{
    public string Name { get; } = name;

    public IReadOnlyList<Expr> Arguments { get; } = arguments;
}

internal static class FormulaText
{
    private const int ComparisonPrecedence = 1;
    private const int AdditivePrecedence = 2;
    private const int MultiplicativePrecedence = 3;
    private const int UnaryPrecedence = 4;

    public static string Print(Expr expr) => Render(expr, 0, false);

    private static string Render(Expr expr, int parentPrecedence, bool binaryRight)
    {
        var text = expr switch
        {
            NumberExpr number => number.Value.ToString(CultureInfo.InvariantCulture),
            BooleanExpr boolean => boolean.Value ? "true" : "false",
            ReferenceExpr reference => "{" + reference.ResolvedId + "}",
            UnaryExpr unary => unary.Operator + Render(unary.Operand, UnaryPrecedence, false),
            BinaryExpr binary => Render(binary.Left, Precedence(binary), false)
                + " " + binary.Operator + " "
                + Render(binary.Right, Precedence(binary), true),
            CallExpr call => call.Name + "(" + string.Join(", ", call.Arguments.Select(argument => Render(argument, 0, false))) + ")",
            _ => "",
        };

        if (NeedsParens(expr, parentPrecedence, binaryRight))
        {
            return "(" + text + ")";
        }

        return text;
    }

    private static bool NeedsParens(Expr expr, int parentPrecedence, bool binaryRight)
    {
        // Comparisons do not associate, so a comparison on either side of another
        // comparison keeps its parentheses. Equal-precedence + - * / parenthesize
        // only the right operand, which is what keeps those operators left-associative.
        if (expr is BinaryExpr comparison
            && Precedence(comparison) == ComparisonPrecedence
            && parentPrecedence == ComparisonPrecedence)
        {
            return true;
        }

        var precedence = expr switch
        {
            BinaryExpr binary => Precedence(binary),
            UnaryExpr => UnaryPrecedence,
            _ => 5,
        };

        if (precedence < parentPrecedence)
        {
            return true;
        }

        return binaryRight && precedence == parentPrecedence && expr is BinaryExpr;
    }

    private static int Precedence(BinaryExpr binary) => binary.Operator is "+" or "-"
        ? AdditivePrecedence
        : binary.Operator is "*" or "/"
            ? MultiplicativePrecedence
            : ComparisonPrecedence;
}
