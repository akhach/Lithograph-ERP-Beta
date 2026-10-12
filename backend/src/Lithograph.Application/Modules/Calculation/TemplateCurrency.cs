using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Modules.Calculation;

/// <summary>
/// Q-43: no value in the dependency graph may carry two currency codes.
/// A ratio of one currency to itself is dimensionless and is allowed. There are no conversion factors.
/// </summary>
public static class TemplateCurrency
{
    public static bool IsCurrency(string code)
    {
        foreach (var currency in PurchasingRules.Currencies)
        {
            if (string.Equals(currency, code, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasExchangeRate(IReadOnlyList<CalculationField> fields)
    {
        var compiled = CalculationEngine.Compile(fields);
        return compiled.Program is not null && HasExchangeRate(compiled.Program);
    }

    public static bool HasExchangeRate(CompiledProgram program)
    {
        foreach (var field in program.Fields)
        {
            if (field.Unit is not null && IsExchange(field.Unit))
            {
                return true;
            }
        }

        foreach (var expression in program.Expressions.Values)
        {
            if (ExpressionHasExchange(expression, program.ById))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ExpressionHasExchange(Expr expr, IReadOnlyDictionary<string, CompiledField> fields)
    {
        switch (expr)
        {
            case NumberExpr or BooleanExpr:
                return false;
            case ReferenceExpr reference:
                return reference.ResolvedId is not null
                    && fields.TryGetValue(reference.ResolvedId, out var field)
                    && field.Unit is not null
                    && IsExchange(field.Unit);
            case UnaryExpr unary:
                return ExpressionHasExchange(unary.Operand, fields);
            case BinaryExpr binary:
                if (ExpressionHasExchange(binary.Left, fields) || ExpressionHasExchange(binary.Right, fields))
                {
                    return true;
                }

                if (binary.Operator is "*" or "/")
                {
                    var left = UnitOf(binary.Left, fields);
                    var right = UnitOf(binary.Right, fields);
                    if (left is null || right is null)
                    {
                        return true;
                    }

                    var combined = binary.Operator == "/"
                        ? left.TryDivide(right, out var result)
                        : left.TryMultiply(right, out result);
                    return !combined || result is null || IsExchange(result);
                }

                return false;
            case CallExpr call:
                foreach (var argument in call.Arguments)
                {
                    if (ExpressionHasExchange(argument, fields))
                    {
                        return true;
                    }
                }

                var unit = CallUnit(call, fields);
                return unit is not null && IsExchange(unit);
            default:
                return true;
        }
    }

    private static UnitTag? UnitOf(Expr expr, IReadOnlyDictionary<string, CompiledField> fields)
    {
        switch (expr)
        {
            case NumberExpr:
                return UnitTag.Dimensionless;
            case BooleanExpr:
                return null;
            case ReferenceExpr reference when reference.ResolvedId is not null && fields.TryGetValue(reference.ResolvedId, out var field):
                return field.Kind == ValueKind.Number ? field.Unit ?? UnitTag.Dimensionless : null;
            case UnaryExpr unary:
                return UnitOf(unary.Operand, fields);
            case BinaryExpr binary when binary.Operator is "+" or "-":
                return UnitOf(binary.Left, fields);
            case BinaryExpr binary when binary.Operator is "*" or "/":
                var left = UnitOf(binary.Left, fields);
                var right = UnitOf(binary.Right, fields);
                if (left is null || right is null)
                {
                    return null;
                }

                var combined = binary.Operator == "/"
                    ? left.TryDivide(right, out var result)
                    : left.TryMultiply(right, out result);
                return combined ? result : null;
            case CallExpr call:
                return CallUnit(call, fields);
            default:
                return null;
        }
    }

    private static UnitTag? CallUnit(CallExpr call, IReadOnlyDictionary<string, CompiledField> fields)
    {
        if (!FunctionCatalog.TryFind(call.Name, out var signature))
        {
            return null;
        }

        switch (signature.Kind)
        {
            case FunctionKind.SquareRoot:
            case FunctionKind.Power:
                return UnitTag.Dimensionless;
            case FunctionKind.Absolute:
            case FunctionKind.Round:
                return UnitOf(call.Arguments[0], fields);
            case FunctionKind.Ceiling:
            case FunctionKind.Floor:
                return UnitOf(call.Arguments[0], fields);
            case FunctionKind.Aggregate:
            case FunctionKind.Modulo:
                return call.Arguments.Count == 0 ? null : UnitOf(call.Arguments[0], fields);
            case FunctionKind.If:
                return UnitOf(call.Arguments[1], fields);
            default:
                return null;
        }
    }

    private static bool IsExchange(UnitTag tag)
    {
        var currencies = 0;
        foreach (var factor in tag.Factors)
        {
            if (IsCurrency(factor.Code))
            {
                currencies++;
            }
        }

        return currencies >= 2;
    }
}
