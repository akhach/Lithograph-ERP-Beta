namespace Lithograph.Application.Modules.Calculation.Engine;

internal static class FormulaCompiler
{
    public static CompileResult Compile(IReadOnlyList<CalculationField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count > EngineLimits.TemplateElements)
        {
            return Failed(Limit(fields[^1].Id, EngineLimitNames.TemplateElements, null));
        }

        var errors = new List<CompileError>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (!ids.Add(field.Id))
            {
                errors.Add(Syntax(field.Id, null));
            }

            if (field.Key is not null && !keys.Add(field.Key))
            {
                errors.Add(Syntax(field.Id, null));
            }

            ValidateShape(field, errors);
        }

        if (errors.Count > 0)
        {
            return new CompileResult(null, errors);
        }

        var byId = fields.ToDictionary(field => field.Id, StringComparer.Ordinal);
        var byKey = fields
            .Where(field => field.Key is not null)
            .ToDictionary(field => field.Key!, StringComparer.Ordinal);
        var budget = new NodeBudget();
        var drafts = new List<Draft>(fields.Count);
        foreach (var field in fields)
        {
            if (field.Role != FieldRole.Calculated)
            {
                drafts.Add(new Draft(field, null));
                continue;
            }

            var parsed = FormulaParser.Parse(field.Formula ?? "", budget);
            if (parsed.Failure is not null || parsed.Expression is null)
            {
                errors.Add(ToError(field.Id, parsed.Failure ?? SyntaxDiagnostic(0)));
                drafts.Add(new Draft(field, null));
                continue;
            }

            drafts.Add(new Draft(field, parsed.Expression));
        }

        var dependencies = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var draft in drafts)
        {
            if (draft.Field.Role != FieldRole.Calculated || draft.Expression is null)
            {
                continue;
            }

            var referenced = new HashSet<string>(StringComparer.Ordinal);
            var checkedType = Checker.Check(draft.Expression, byId, byKey, referenced);
            if (!checkedType.Success || checkedType.Failure is not null)
            {
                errors.Add(ToError(draft.Field.Id, checkedType.Failure ?? TypeDiagnostic(draft.Expression.Offset)));
                continue;
            }

            if (checkedType.Kind != draft.Field.Kind)
            {
                errors.Add(Type(draft.Field.Id, draft.Expression.Offset));
                continue;
            }

            if (draft.Field.Kind == ValueKind.Number
                && (checkedType.Unit is null || draft.Field.Unit is null || !checkedType.Unit.Equals(draft.Field.Unit)))
            {
                errors.Add(Unit(draft.Field.Id, draft.Expression.Offset));
                continue;
            }

            dependencies[draft.Field.Id] = referenced.OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }

        if (errors.Count > 0)
        {
            return new CompileResult(null, errors);
        }

        var calculatedIds = fields
            .Where(field => field.Role == FieldRole.Calculated)
            .Select(field => field.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        foreach (var id in calculatedIds)
        {
            if (!dependencies.ContainsKey(id))
            {
                dependencies[id] = [];
            }
        }

        var cycle = DependencyOrder.FindCycle(calculatedIds, dependencies, out var evaluationOrder);
        if (cycle is not null)
        {
            errors.Add(new CompileError(
                cycle[0],
                EngineCodes.Cycle,
                EngineMessages.Cycle,
                null,
                null,
                cycle));
            return new CompileResult(null, errors);
        }

        foreach (var id in evaluationOrder)
        {
            var depth = 1;
            foreach (var dependency in dependencies[id])
            {
                var dependencyIndex = evaluationOrder.IndexOf(dependency);
                if (dependencyIndex >= 0)
                {
                    var dependencyDepth = DepthOf(evaluationOrder, dependencies, dependency);
                    if (dependencyDepth + 1 > depth)
                    {
                        depth = dependencyDepth + 1;
                    }
                }
            }

            if (depth > EngineLimits.DependencyDepth)
            {
                errors.Add(Limit(id, EngineLimitNames.DependencyDepth, null));
            }
        }

        if (errors.Count > 0)
        {
            return new CompileResult(null, errors);
        }

        var compiledFields = new List<CompiledField>(fields.Count);
        var expressions = new Dictionary<string, Expr>(StringComparer.Ordinal);
        foreach (var draft in drafts)
        {
            string? canonical = null;
            if (draft.Expression is not null)
            {
                canonical = FormulaText.Print(draft.Expression);
                if (canonical.Length > EngineLimits.FormulaLength)
                {
                    errors.Add(Limit(draft.Field.Id, EngineLimitNames.FormulaLength, null));
                }
                else
                {
                    expressions[draft.Field.Id] = draft.Expression;
                }
            }

            compiledFields.Add(new CompiledField
            {
                Id = draft.Field.Id,
                Key = draft.Field.Key,
                Role = draft.Field.Role,
                Kind = draft.Field.Kind,
                Unit = draft.Field.Unit,
                CanonicalFormula = canonical,
                InputDecimalPlaces = draft.Field.InputDecimalPlaces,
                FinalRounding = draft.Field.FinalRounding,
                IsRateInput = draft.Field.IsRateInput,
            });
        }

        if (errors.Count > 0)
        {
            return new CompileResult(null, errors);
        }

        var byCompiledId = compiledFields.ToDictionary(field => field.Id, StringComparer.Ordinal);
        var program = new CompiledProgram(
            EngineVersion.Text,
            compiledFields,
            evaluationOrder,
            byCompiledId,
            expressions);
        return new CompileResult(program, []);
    }

    private static int DepthOf(
        IReadOnlyList<string> order,
        IReadOnlyDictionary<string, string[]> dependencies,
        string id)
    {
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var fieldId in order)
        {
            var depth = 1;
            foreach (var dependency in dependencies[fieldId])
            {
                if (depths.TryGetValue(dependency, out var dependencyDepth) && dependencyDepth + 1 > depth)
                {
                    depth = dependencyDepth + 1;
                }
            }

            depths[fieldId] = depth;
            if (string.Equals(fieldId, id, StringComparison.Ordinal))
            {
                return depth;
            }
        }

        return 1;
    }

    private static void ValidateShape(CalculationField field, List<CompileError> errors)
    {
        if (!FunctionCatalog.IsFieldId(field.Id))
        {
            errors.Add(Syntax(field.Id, null));
        }

        if (field.Key is not null && (!FunctionCatalog.IsKey(field.Key) || FunctionCatalog.IsReserved(field.Key)))
        {
            errors.Add(Syntax(field.Id, null));
        }

        if (field.Kind == ValueKind.Number)
        {
            if (field.Unit is null)
            {
                errors.Add(Type(field.Id, null));
            }
        }
        else if (field.Unit is not null)
        {
            errors.Add(Type(field.Id, null));
        }

        if (field.Role == FieldRole.Input)
        {
            if (field.Formula is not null || field.FinalRounding is not null)
            {
                errors.Add(Type(field.Id, null));
            }

            if (field.Kind == ValueKind.Number)
            {
                if (field.InputDecimalPlaces is not int places
                    || places < 0
                    || places > EngineLimits.InputDecimalPlaces)
                {
                    errors.Add(Limit(field.Id, EngineLimitNames.InputDecimalPlaces, null));
                }
            }
            else if (field.InputDecimalPlaces is not null)
            {
                errors.Add(Type(field.Id, null));
            }

            if (field.IsRateInput && field.Kind != ValueKind.Number)
            {
                errors.Add(Type(field.Id, null));
            }

            return;
        }

        if (field.InputDecimalPlaces is not null || field.IsRateInput || field.Formula is null)
        {
            errors.Add(field.Formula is null ? Syntax(field.Id, null) : Type(field.Id, null));
        }

        if (field.FinalRounding is not { } rounding)
        {
            return;
        }

        if (field.Kind != ValueKind.Number)
        {
            errors.Add(Type(field.Id, null));
        }

        if (rounding.Digits < -EngineLimits.RoundingDigits || rounding.Digits > EngineLimits.RoundingDigits)
        {
            errors.Add(Limit(field.Id, EngineLimitNames.RoundingDigits, null));
        }

        if (!Enum.IsDefined(rounding.Mode))
        {
            errors.Add(Syntax(field.Id, null));
        }
    }

    private static CompileResult Failed(CompileError error) => new(null, [error]);

    private static CompileError ToError(string fieldId, EngineDiagnostic diagnostic) =>
        new(fieldId, diagnostic.Code, diagnostic.Message, diagnostic.Offset, diagnostic.LimitName, null);

    private static CompileError Syntax(string fieldId, int? offset) =>
        new(fieldId, EngineCodes.Syntax, EngineMessages.Syntax, offset, null, null);

    private static CompileError Type(string fieldId, int? offset) =>
        new(fieldId, EngineCodes.TypeMismatch, EngineMessages.TypeMismatch, offset, null, null);

    private static CompileError Unit(string fieldId, int? offset) =>
        new(fieldId, EngineCodes.UnitMismatch, EngineMessages.UnitMismatch, offset, null, null);

    private static CompileError Limit(string fieldId, string name, int? offset) =>
        new(fieldId, EngineCodes.LimitExceeded, EngineMessages.Limit, offset, name, null);

    private static EngineDiagnostic SyntaxDiagnostic(int offset) =>
        new(EngineCodes.Syntax, EngineMessages.Syntax, offset, null);

    private static EngineDiagnostic TypeDiagnostic(int offset) =>
        new(EngineCodes.TypeMismatch, EngineMessages.TypeMismatch, offset, null);

    private sealed class Draft(CalculationField field, Expr? expression)
    {
        public CalculationField Field { get; } = field;

        public Expr? Expression { get; } = expression;
    }
}

internal readonly struct CheckedType
{
    public bool Success { get; init; }

    public ValueKind Kind { get; init; }

    public UnitTag? Unit { get; init; }

    public EngineDiagnostic? Failure { get; init; }

    public static CheckedType Ok(ValueKind kind, UnitTag? unit) =>
        new() { Success = true, Kind = kind, Unit = unit };

    public static CheckedType Fail(EngineDiagnostic failure) =>
        new() { Failure = failure };
}

internal static class Checker
{
    public static CheckedType Check(
        Expr expr,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies) =>
        expr switch
        {
            NumberExpr => CheckedType.Ok(ValueKind.Number, UnitTag.Dimensionless),
            BooleanExpr => CheckedType.Ok(ValueKind.Boolean, null),
            ReferenceExpr reference => Reference(reference, byId, byKey, dependencies),
            UnaryExpr unary => Unary(unary, byId, byKey, dependencies),
            BinaryExpr binary => Binary(binary, byId, byKey, dependencies),
            CallExpr call => Call(call, byId, byKey, dependencies),
            _ => CheckedType.Fail(new EngineDiagnostic(EngineCodes.Syntax, EngineMessages.Syntax, expr.Offset, null)),
        };

    private static CheckedType Reference(
        ReferenceExpr reference,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        var found = reference.IsId
            ? byId.TryGetValue(reference.Text, out var field)
            : byKey.TryGetValue(reference.Text, out field);
        if (!found || field is null)
        {
            return CheckedType.Fail(new EngineDiagnostic(
                EngineCodes.UnknownReference,
                EngineMessages.UnknownReference,
                reference.Offset,
                null));
        }

        reference.ResolvedId = field.Id;
        if (field.Role == FieldRole.Calculated)
        {
            dependencies.Add(field.Id);
        }

        return field.Kind == ValueKind.Number
            ? CheckedType.Ok(ValueKind.Number, field.Unit)
            : CheckedType.Ok(ValueKind.Boolean, null);
    }

    private static CheckedType Unary(
        UnaryExpr unary,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        var operand = Check(unary.Operand, byId, byKey, dependencies);
        if (!operand.Success)
        {
            return operand;
        }

        if (operand.Kind != ValueKind.Number)
        {
            return Type(unary.Offset);
        }

        return operand;
    }

    private static CheckedType Binary(
        BinaryExpr binary,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        var left = Check(binary.Left, byId, byKey, dependencies);
        var right = Check(binary.Right, byId, byKey, dependencies);
        if (!left.Success)
        {
            return left;
        }

        if (!right.Success)
        {
            return right;
        }

        if (binary.Operator is "=" or "!=")
        {
            if (left.Kind != right.Kind)
            {
                return Type(binary.Offset);
            }

            if (left.Kind == ValueKind.Number && !Same(left.Unit, right.Unit))
            {
                return Unit(binary.Offset);
            }

            return CheckedType.Ok(ValueKind.Boolean, null);
        }

        if (binary.Operator is "<" or "<=" or ">" or ">=")
        {
            if (left.Kind != ValueKind.Number || right.Kind != ValueKind.Number)
            {
                return Type(binary.Offset);
            }

            if (!Same(left.Unit, right.Unit))
            {
                return Unit(binary.Offset);
            }

            return CheckedType.Ok(ValueKind.Boolean, null);
        }

        if (left.Kind != ValueKind.Number || right.Kind != ValueKind.Number)
        {
            return Type(binary.Offset);
        }

        if (binary.Operator is "+" or "-")
        {
            return Same(left.Unit, right.Unit)
                ? CheckedType.Ok(ValueKind.Number, left.Unit)
                : Unit(binary.Offset);
        }

        if (left.Unit is null || right.Unit is null)
        {
            return Unit(binary.Offset);
        }

        var combined = binary.Operator == "/"
            ? left.Unit.TryDivide(right.Unit, out var result)
            : left.Unit.TryMultiply(right.Unit, out result);
        return combined && result is not null
            ? CheckedType.Ok(ValueKind.Number, result)
            : Limit(binary.Offset, EngineLimitNames.UnitTag);
    }

    private static CheckedType Call(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        if (!FunctionCatalog.TryFind(call.Name, out var signature))
        {
            return CheckedType.Fail(new EngineDiagnostic(
                EngineCodes.UnknownFunction,
                EngineMessages.UnknownFunction,
                call.Offset,
                null));
        }

        return signature.Kind switch
        {
            FunctionKind.Aggregate => Aggregate(call, byId, byKey, dependencies),
            FunctionKind.Round => Round(call, byId, byKey, dependencies),
            FunctionKind.Ceiling or FunctionKind.Floor => Ceiling(call, byId, byKey, dependencies),
            FunctionKind.Absolute => OneNumber(call, byId, byKey, dependencies, keepUnit: true),
            FunctionKind.SquareRoot or FunctionKind.Power => Dimensionless(call, byId, byKey, dependencies),
            FunctionKind.Modulo => Aggregate(call, byId, byKey, dependencies),
            FunctionKind.If => If(call, byId, byKey, dependencies),
            FunctionKind.And or FunctionKind.Or or FunctionKind.Not => Booleans(call, byId, byKey, dependencies),
            _ => Type(call.Offset),
        };
    }

    private static CheckedType Aggregate(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        UnitTag? unit = null;
        CheckedType? failure = null;
        foreach (var argument in call.Arguments)
        {
            var result = Check(argument, byId, byKey, dependencies);
            if (!result.Success)
            {
                failure ??= result;
                continue;
            }

            if (result.Kind != ValueKind.Number)
            {
                failure ??= Type(call.Offset);
                continue;
            }

            if (unit is null)
            {
                unit = result.Unit;
            }
            else if (!Same(unit, result.Unit))
            {
                failure ??= Unit(call.Offset);
            }
        }

        return failure ?? CheckedType.Ok(ValueKind.Number, unit);
    }

    private static CheckedType Round(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        var value = Check(call.Arguments[0], byId, byKey, dependencies);
        var digits = Check(call.Arguments[1], byId, byKey, dependencies);
        if (!value.Success)
        {
            return value;
        }

        if (!digits.Success)
        {
            return digits;
        }

        if (value.Kind != ValueKind.Number || digits.Kind != ValueKind.Number)
        {
            return Type(call.Offset);
        }

        if (digits.Unit is null || !digits.Unit.IsDimensionless)
        {
            return Unit(call.Offset);
        }

        return CheckedType.Ok(ValueKind.Number, value.Unit);
    }

    private static CheckedType Ceiling(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        var value = Check(call.Arguments[0], byId, byKey, dependencies);
        if (!value.Success)
        {
            return value;
        }

        if (value.Kind != ValueKind.Number)
        {
            return Type(call.Offset);
        }

        if (call.Arguments.Count == 1)
        {
            return CheckedType.Ok(ValueKind.Number, value.Unit);
        }

        var significance = Check(call.Arguments[1], byId, byKey, dependencies);
        if (!significance.Success)
        {
            return significance;
        }

        if (significance.Kind != ValueKind.Number)
        {
            return Type(call.Offset);
        }

        return Same(value.Unit, significance.Unit)
            ? CheckedType.Ok(ValueKind.Number, value.Unit)
            : Unit(call.Offset);
    }

    private static CheckedType OneNumber(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies,
        bool keepUnit)
    {
        var value = Check(call.Arguments[0], byId, byKey, dependencies);
        if (!value.Success)
        {
            return value;
        }

        if (value.Kind != ValueKind.Number)
        {
            return Type(call.Offset);
        }

        return CheckedType.Ok(ValueKind.Number, keepUnit ? value.Unit : UnitTag.Dimensionless);
    }

    private static CheckedType Dimensionless(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        CheckedType? failure = null;
        foreach (var argument in call.Arguments)
        {
            var result = Check(argument, byId, byKey, dependencies);
            if (!result.Success)
            {
                failure ??= result;
                continue;
            }

            if (result.Kind != ValueKind.Number)
            {
                failure ??= Type(call.Offset);
                continue;
            }

            if (result.Unit is null || !result.Unit.IsDimensionless)
            {
                failure ??= Unit(call.Offset);
            }
        }

        return failure ?? CheckedType.Ok(ValueKind.Number, UnitTag.Dimensionless);
    }

    private static CheckedType If(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        var condition = Check(call.Arguments[0], byId, byKey, dependencies);
        var whenTrue = Check(call.Arguments[1], byId, byKey, dependencies);
        var whenFalse = Check(call.Arguments[2], byId, byKey, dependencies);
        if (!condition.Success)
        {
            return condition;
        }

        if (condition.Kind != ValueKind.Boolean)
        {
            return Type(call.Offset);
        }

        if (!whenTrue.Success)
        {
            return whenTrue;
        }

        if (!whenFalse.Success)
        {
            return whenFalse;
        }

        if (whenTrue.Kind != whenFalse.Kind)
        {
            return Type(call.Offset);
        }

        if (whenTrue.Kind == ValueKind.Number && !Same(whenTrue.Unit, whenFalse.Unit))
        {
            return Unit(call.Offset);
        }

        return CheckedType.Ok(whenTrue.Kind, whenTrue.Unit);
    }

    private static CheckedType Booleans(
        CallExpr call,
        IReadOnlyDictionary<string, CalculationField> byId,
        IReadOnlyDictionary<string, CalculationField> byKey,
        HashSet<string> dependencies)
    {
        CheckedType? failure = null;
        foreach (var argument in call.Arguments)
        {
            var result = Check(argument, byId, byKey, dependencies);
            if (!result.Success)
            {
                failure ??= result;
                continue;
            }

            if (result.Kind != ValueKind.Boolean)
            {
                failure ??= Type(call.Offset);
            }
        }

        return failure ?? CheckedType.Ok(ValueKind.Boolean, null);
    }

    private static bool Same(UnitTag? left, UnitTag? right) =>
        left is not null && right is not null && left.Equals(right);

    private static CheckedType Type(int offset) =>
        CheckedType.Fail(new EngineDiagnostic(EngineCodes.TypeMismatch, EngineMessages.TypeMismatch, offset, null));

    private static CheckedType Unit(int offset) =>
        CheckedType.Fail(new EngineDiagnostic(EngineCodes.UnitMismatch, EngineMessages.UnitMismatch, offset, null));

    private static CheckedType Limit(int offset, string name) =>
        CheckedType.Fail(new EngineDiagnostic(EngineCodes.LimitExceeded, EngineMessages.Limit, offset, name));
}

internal static class DependencyOrder
{
    public static IReadOnlyList<string>? FindCycle(
        IReadOnlyList<string> ids,
        IReadOnlyDictionary<string, string[]> dependencies,
        out List<string> postorder)
    {
        postorder = [];
        var color = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            color[id] = 0;
        }

        foreach (var start in ids)
        {
            if (color[start] != 0)
            {
                continue;
            }

            var stack = new Stack<WalkFrame>();
            var path = new List<string> { start };
            color[start] = 1;
            stack.Push(new WalkFrame(start, 0));
            while (stack.Count > 0)
            {
                var frame = stack.Pop();
                var edges = dependencies[frame.Id];
                if (frame.Index == edges.Length)
                {
                    color[frame.Id] = 2;
                    path.RemoveAt(path.Count - 1);
                    postorder.Add(frame.Id);
                    continue;
                }

                stack.Push(new WalkFrame(frame.Id, frame.Index + 1));
                var next = edges[frame.Index];
                if (!color.TryGetValue(next, out var nextColor))
                {
                    continue;
                }

                if (nextColor == 1)
                {
                    var at = path.IndexOf(next);
                    var cycle = new List<string>();
                    for (var index = at < 0 ? 0 : at; index < path.Count; index++)
                    {
                        cycle.Add(path[index]);
                    }

                    cycle.Add(next);
                    return cycle;
                }

                if (nextColor == 0)
                {
                    color[next] = 1;
                    path.Add(next);
                    stack.Push(new WalkFrame(next, 0));
                }
            }
        }

        return null;
    }

    private readonly record struct WalkFrame(string Id, int Index);
}
