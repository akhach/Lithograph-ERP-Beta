namespace Lithograph.Application.Modules.Calculation.Engine;

internal static class FormulaEvaluator
{
    public static EvaluationResult Evaluate(CompiledProgram program, IReadOnlyDictionary<string, EngineInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(inputs);
        var evaluator = new Runner(program, inputs);
        return evaluator.Run();
    }

    private sealed class Runner
    {
        private readonly CompiledProgram _program;
        private readonly IReadOnlyDictionary<string, EngineInput> _inputs;
        private readonly Dictionary<string, FieldState> _memo = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
        private readonly HashSet<string> _active = new(StringComparer.Ordinal);

        public Runner(CompiledProgram program, IReadOnlyDictionary<string, EngineInput> inputs)
        {
            _program = program;
            _inputs = inputs;
        }

        public EvaluationResult Run()
        {
            foreach (var id in _program.EvaluationOrder)
            {
                _ = EvaluateField(id);
            }

            foreach (var field in _program.Fields)
            {
                if (field.Role == FieldRole.Input)
                {
                    _ = ReadInput(field);
                }
            }

            return new EvaluationResult
            {
                EngineVersion = _program.EngineVersion,
                EvaluationOrder = _program.EvaluationOrder,
                States = new System.Collections.ObjectModel.ReadOnlyDictionary<string, FieldState>(
                    new Dictionary<string, FieldState>(_memo, StringComparer.Ordinal)),
                EvaluationCounts = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(
                    new Dictionary<string, int>(_counts, StringComparer.Ordinal)),
            };
        }

        private FieldState EvaluateField(string id)
        {
            if (_memo.TryGetValue(id, out var cached))
            {
                return cached;
            }

            var field = _program.ById[id];
            if (field.Role == FieldRole.Input)
            {
                return ReadInput(field);
            }

            if (!_active.Add(id))
            {
                var cycle = Error(EngineCodes.UpstreamError, id);
                _memo[id] = cycle;
                return cycle;
            }

            FieldState state;
            try
            {
                state = EvaluateExpression(_program.Expressions[id], 0);
                if (state is FieldState.Value { Content: EngineValue.Number number } && field.FinalRounding is { } rounding)
                {
                    var rounded = DecimalArithmetic.Round(number.Amount, rounding.Digits, rounding.Mode);
                    state = rounded.IsValue
                        ? new FieldState.Value(new EngineValue.Number(rounded.Value, number.Unit))
                        : Error(rounded.ErrorCode!);
                }

                if (state is FieldState.Value { Content: EngineValue.Number numbered }
                    && field.Unit is { } declared
                    && !declared.Equals(numbered.Unit))
                {
                    state = Error(EngineCodes.UnitMismatch);
                }
            }
            catch (OverflowException)
            {
                state = Error(EngineCodes.NumericOverflow);
            }
            catch (DivideByZeroException)
            {
                state = Error(EngineCodes.DivisionByZero);
            }

            _active.Remove(id);
            _memo[id] = state;
            _counts[id] = 1;
            return state;
        }

        private FieldState ReadInput(CompiledField field)
        {
            if (_memo.TryGetValue(field.Id, out var cached))
            {
                return cached;
            }

            FieldState state;
            if (!_inputs.TryGetValue(field.Id, out var input))
            {
                state = new FieldState.Missing([field.Id]);
            }
            else if (field.Kind == ValueKind.Number)
            {
                if (input.Number is not decimal number || DecimalArithmetic.Scale(number) > field.InputDecimalPlaces)
                {
                    state = Error(EngineCodes.InvalidArgument, field.Id);
                }
                else
                {
                    state = new FieldState.Value(new EngineValue.Number(number, field.Unit ?? UnitTag.Dimensionless));
                }
            }
            else if (input.Boolean is not bool flag)
            {
                state = Error(EngineCodes.InvalidArgument, field.Id);
            }
            else
            {
                state = new FieldState.Value(new EngineValue.Boolean(flag));
            }

            _memo[field.Id] = state;
            return state;
        }

        private FieldState EvaluateExpression(Expr expr, int depth)
        {
            if (depth > EngineLimits.NestingDepth)
            {
                return Error(EngineCodes.LimitExceeded);
            }

            return expr switch
            {
                NumberExpr number => new FieldState.Value(new EngineValue.Number(number.Value, UnitTag.Dimensionless)),
                BooleanExpr boolean => new FieldState.Value(new EngineValue.Boolean(boolean.Value)),
                ReferenceExpr reference => ReadReference(reference),
                UnaryExpr unary => EvaluateUnary(unary, depth),
                BinaryExpr binary => EvaluateBinary(binary, depth),
                CallExpr call => EvaluateCall(call, depth),
                _ => Error(EngineCodes.InvalidArgument),
            };
        }

        private FieldState ReadReference(ReferenceExpr reference)
        {
            if (reference.ResolvedId is null || !_program.ById.TryGetValue(reference.ResolvedId, out var field))
            {
                return Error(EngineCodes.UnknownReference);
            }

            if (field.Role == FieldRole.Input)
            {
                return ReadInput(field);
            }

            var state = EvaluateField(field.Id);
            return state switch
            {
                FieldState.Error error when error.Code == EngineCodes.UpstreamError && error.OriginFieldId is not null => error,
                FieldState.Error error when error.OriginFieldId is not null => Error(EngineCodes.UpstreamError, error.OriginFieldId),
                FieldState.Error => Error(EngineCodes.UpstreamError, field.Id),
                _ => state,
            };
        }

        private FieldState EvaluateUnary(UnaryExpr unary, int depth)
        {
            var operand = EvaluateExpression(unary.Operand, depth + 1);
            if (operand is not FieldState.Value { Content: EngineValue.Number number })
            {
                return operand;
            }

            if (unary.Operator == "+")
            {
                return operand;
            }

            var negated = DecimalArithmetic.Negate(number.Amount);
            return negated.IsValue
                ? new FieldState.Value(new EngineValue.Number(negated.Value, number.Unit))
                : Error(negated.ErrorCode!);
        }

        private FieldState EvaluateBinary(BinaryExpr binary, int depth)
        {
            var left = EvaluateExpression(binary.Left, depth);
            var right = EvaluateExpression(binary.Right, depth);
            if (left is FieldState.Error)
            {
                return left;
            }

            if (right is FieldState.Error)
            {
                return right;
            }

            if (left is FieldState.Missing || right is FieldState.Missing)
            {
                return new FieldState.Missing(Union(left, right));
            }

            if (binary.Operator is "=" or "!=")
            {
                return CompareEquality(binary.Operator, left, right);
            }

            if (left is not FieldState.Value { Content: EngineValue.Number leftNumber }
                || right is not FieldState.Value { Content: EngineValue.Number rightNumber })
            {
                return Error(EngineCodes.TypeMismatch);
            }

            if (!leftNumber.Unit.Equals(rightNumber.Unit) && binary.Operator is not "*" and not "/")
            {
                return Error(EngineCodes.UnitMismatch);
            }

            if (binary.Operator is "<" or "<=" or ">" or ">=")
            {
                var comparison = binary.Operator switch
                {
                    "<" => leftNumber.Amount < rightNumber.Amount,
                    "<=" => leftNumber.Amount <= rightNumber.Amount,
                    ">" => leftNumber.Amount > rightNumber.Amount,
                    _ => leftNumber.Amount >= rightNumber.Amount,
                };
                return new FieldState.Value(new EngineValue.Boolean(comparison));
            }

            var outcome = binary.Operator switch
            {
                "+" => DecimalArithmetic.Add(leftNumber.Amount, rightNumber.Amount),
                "-" => DecimalArithmetic.Subtract(leftNumber.Amount, rightNumber.Amount),
                "*" => DecimalArithmetic.Multiply(leftNumber.Amount, rightNumber.Amount),
                "/" => DecimalArithmetic.Divide(leftNumber.Amount, rightNumber.Amount),
                _ => NumericOutcome.Fail(EngineCodes.InvalidArgument),
            };
            if (!outcome.IsValue)
            {
                return Error(outcome.ErrorCode!);
            }

            var unit = binary.Operator switch
            {
                "*" => Combine(leftNumber.Unit, rightNumber.Unit, divide: false),
                "/" => Combine(leftNumber.Unit, rightNumber.Unit, divide: true),
                _ => leftNumber.Unit,
            };
            if (unit is null)
            {
                return Error(EngineCodes.UnitMismatch);
            }

            return new FieldState.Value(new EngineValue.Number(outcome.Value, unit));
        }

        private FieldState CompareEquality(string op, FieldState left, FieldState right)
        {
            if (left is FieldState.Value { Content: EngineValue.Number leftNumber }
                && right is FieldState.Value { Content: EngineValue.Number rightNumber })
            {
                if (!leftNumber.Unit.Equals(rightNumber.Unit))
                {
                    return Error(EngineCodes.UnitMismatch);
                }

                var equal = leftNumber.Amount == rightNumber.Amount;
                return new FieldState.Value(new EngineValue.Boolean(op == "=" ? equal : !equal));
            }

            if (left is FieldState.Value { Content: EngineValue.Boolean leftFlag }
                && right is FieldState.Value { Content: EngineValue.Boolean rightFlag })
            {
                var equal = leftFlag.Value == rightFlag.Value;
                return new FieldState.Value(new EngineValue.Boolean(op == "=" ? equal : !equal));
            }

            return Error(EngineCodes.TypeMismatch);
        }

        private FieldState EvaluateCall(CallExpr call, int depth)
        {
            return call.Name switch
            {
                "IF" => EvaluateIf(call, depth),
                "AND" => EvaluateAnd(call, depth),
                "OR" => EvaluateOr(call, depth),
                "NOT" => EvaluateNot(call, depth),
                "SUM" or "AVERAGE" or "MIN" or "MAX" => EvaluateAggregate(call, depth),
                "ROUND" => EvaluateRound(call, depth, RoundingMode.MidpointAwayFromZero),
                "ROUNDUP" => EvaluateRound(call, depth, RoundingMode.AwayFromZero),
                "ROUNDDOWN" => EvaluateRound(call, depth, RoundingMode.TowardZero),
                "CEILING" => EvaluateMultiple(call, depth, ceiling: true),
                "FLOOR" => EvaluateMultiple(call, depth, ceiling: false),
                "ABS" => EvaluateAbsolute(call, depth),
                "SQRT" => EvaluateSquareRoot(call, depth),
                "POWER" => EvaluatePower(call, depth),
                "MOD" => EvaluateModulo(call, depth),
                _ => Error(EngineCodes.UnknownFunction),
            };
        }

        private FieldState EvaluateIf(CallExpr call, int depth)
        {
            var condition = EvaluateExpression(call.Arguments[0], depth + 1);
            if (condition is not FieldState.Value { Content: EngineValue.Boolean flag })
            {
                return condition;
            }

            return EvaluateExpression(flag.Value ? call.Arguments[1] : call.Arguments[2], depth + 1);
        }

        private FieldState EvaluateAnd(CallExpr call, int depth)
        {
            foreach (var argument in call.Arguments)
            {
                var state = EvaluateExpression(argument, depth + 1);
                if (state is not FieldState.Value { Content: EngineValue.Boolean flag })
                {
                    return state;
                }

                if (!flag.Value)
                {
                    return new FieldState.Value(new EngineValue.Boolean(false));
                }
            }

            return new FieldState.Value(new EngineValue.Boolean(true));
        }

        private FieldState EvaluateOr(CallExpr call, int depth)
        {
            foreach (var argument in call.Arguments)
            {
                var state = EvaluateExpression(argument, depth + 1);
                if (state is not FieldState.Value { Content: EngineValue.Boolean flag })
                {
                    return state;
                }

                if (flag.Value)
                {
                    return new FieldState.Value(new EngineValue.Boolean(true));
                }
            }

            return new FieldState.Value(new EngineValue.Boolean(false));
        }

        private FieldState EvaluateNot(CallExpr call, int depth)
        {
            var state = EvaluateExpression(call.Arguments[0], depth + 1);
            if (state is not FieldState.Value { Content: EngineValue.Boolean flag })
            {
                return state;
            }

            return new FieldState.Value(new EngineValue.Boolean(!flag.Value));
        }

        private FieldState EvaluateAggregate(CallExpr call, int depth)
        {
            var states = new FieldState[call.Arguments.Count];
            for (var index = 0; index < call.Arguments.Count; index++)
            {
                states[index] = EvaluateExpression(call.Arguments[index], depth + 1);
            }

            FieldState.Error? error = null;
            var missing = new List<string>();
            var numbers = new List<EngineValue.Number>();
            foreach (var state in states)
            {
                switch (state)
                {
                    case FieldState.Error found when error is null:
                        error = found;
                        break;
                    case FieldState.Missing absent:
                        foreach (var id in absent.FieldIds)
                        {
                            if (!missing.Contains(id))
                            {
                                missing.Add(id);
                            }
                        }

                        break;
                    case FieldState.Value { Content: EngineValue.Number number }:
                        numbers.Add(number);
                        break;
                }
            }

            if (error is not null)
            {
                return error;
            }

            if (missing.Count > 0)
            {
                return new FieldState.Missing(missing);
            }

            var unit = numbers[0].Unit;
            if (numbers.Any(number => !number.Unit.Equals(unit)))
            {
                return Error(EngineCodes.UnitMismatch);
            }

            if (call.Name == "MIN" || call.Name == "MAX")
            {
                var selected = numbers[0].Amount;
                for (var index = 1; index < numbers.Count; index++)
                {
                    var amount = numbers[index].Amount;
                    if (call.Name == "MIN" ? amount < selected : amount > selected)
                    {
                        selected = amount;
                    }
                }

                return new FieldState.Value(new EngineValue.Number(selected, unit));
            }

            var total = numbers[0].Amount;
            for (var index = 1; index < numbers.Count; index++)
            {
                var added = DecimalArithmetic.Add(total, numbers[index].Amount);
                if (!added.IsValue)
                {
                    return Error(added.ErrorCode!);
                }

                total = added.Value;
            }

            if (call.Name == "SUM")
            {
                return new FieldState.Value(new EngineValue.Number(total, unit));
            }

            var average = DecimalArithmetic.Divide(total, numbers.Count);
            return average.IsValue
                ? new FieldState.Value(new EngineValue.Number(average.Value, unit))
                : Error(average.ErrorCode!);
        }

        private FieldState EvaluateRound(CallExpr call, int depth, RoundingMode mode)
        {
            var value = EvaluateExpression(call.Arguments[0], depth + 1);
            var digits = EvaluateExpression(call.Arguments[1], depth + 1);
            var ready = Ready(value, digits, out var number, out var digitsNumber);
            if (ready is not null)
            {
                return ready;
            }

            if (digitsNumber!.Unit is null || !digitsNumber.Unit.IsDimensionless)
            {
                return Error(EngineCodes.UnitMismatch);
            }

            var rounded = DecimalArithmetic.Round(number!.Amount, digitsNumber.Amount, mode);
            return rounded.IsValue
                ? new FieldState.Value(new EngineValue.Number(rounded.Value, number.Unit))
                : Error(rounded.ErrorCode!);
        }

        private FieldState EvaluateMultiple(CallExpr call, int depth, bool ceiling)
        {
            var value = EvaluateExpression(call.Arguments[0], depth + 1);
            if (call.Arguments.Count == 1)
            {
                if (value is not FieldState.Value { Content: EngineValue.Number number })
                {
                    return value;
                }

                var outcome = ceiling
                    ? DecimalArithmetic.Ceiling(number.Amount, 1m)
                    : DecimalArithmetic.Floor(number.Amount, 1m);
                return outcome.IsValue
                    ? new FieldState.Value(new EngineValue.Number(outcome.Value, number.Unit))
                    : Error(outcome.ErrorCode!);
            }

            var significance = EvaluateExpression(call.Arguments[1], depth + 1);
            var ready = Ready(value, significance, out var amount, out var step);
            if (ready is not null)
            {
                return ready;
            }

            if (!amount!.Unit.Equals(step!.Unit))
            {
                return Error(EngineCodes.UnitMismatch);
            }

            var moved = ceiling
                ? DecimalArithmetic.Ceiling(amount.Amount, step.Amount)
                : DecimalArithmetic.Floor(amount.Amount, step.Amount);
            return moved.IsValue
                ? new FieldState.Value(new EngineValue.Number(moved.Value, amount.Unit))
                : Error(moved.ErrorCode!);
        }

        private FieldState EvaluateAbsolute(CallExpr call, int depth)
        {
            var value = EvaluateExpression(call.Arguments[0], depth + 1);
            if (value is not FieldState.Value { Content: EngineValue.Number number })
            {
                return value;
            }

            var absolute = DecimalArithmetic.Absolute(number.Amount);
            return absolute.IsValue
                ? new FieldState.Value(new EngineValue.Number(absolute.Value, number.Unit))
                : Error(absolute.ErrorCode!);
        }

        private FieldState EvaluateSquareRoot(CallExpr call, int depth)
        {
            var value = EvaluateExpression(call.Arguments[0], depth + 1);
            if (value is not FieldState.Value { Content: EngineValue.Number number })
            {
                return value;
            }

            if (!number.Unit.IsDimensionless)
            {
                return Error(EngineCodes.UnitMismatch);
            }

            var root = DecimalArithmetic.SquareRoot(number.Amount, EngineLimits.SqrtIterations);
            return root.IsValue
                ? new FieldState.Value(new EngineValue.Number(root.Value, UnitTag.Dimensionless))
                : Error(root.ErrorCode!);
        }

        private FieldState EvaluatePower(CallExpr call, int depth)
        {
            var basis = EvaluateExpression(call.Arguments[0], depth + 1);
            var exponent = EvaluateExpression(call.Arguments[1], depth + 1);
            var ready = Ready(basis, exponent, out var baseNumber, out var exponentNumber);
            if (ready is not null)
            {
                return ready;
            }

            if (!baseNumber!.Unit.IsDimensionless || !exponentNumber!.Unit.IsDimensionless)
            {
                return Error(EngineCodes.UnitMismatch);
            }

            var power = DecimalArithmetic.Power(baseNumber.Amount, exponentNumber.Amount);
            return power.IsValue
                ? new FieldState.Value(new EngineValue.Number(power.Value, UnitTag.Dimensionless))
                : Error(power.ErrorCode!);
        }

        private FieldState EvaluateModulo(CallExpr call, int depth)
        {
            var dividend = EvaluateExpression(call.Arguments[0], depth + 1);
            var divisor = EvaluateExpression(call.Arguments[1], depth + 1);
            var ready = Ready(dividend, divisor, out var left, out var right);
            if (ready is not null)
            {
                return ready;
            }

            if (!left!.Unit.Equals(right!.Unit))
            {
                return Error(EngineCodes.UnitMismatch);
            }

            var remainder = DecimalArithmetic.Modulo(left.Amount, right.Amount);
            return remainder.IsValue
                ? new FieldState.Value(new EngineValue.Number(remainder.Value, left.Unit))
                : Error(remainder.ErrorCode!);
        }

        private static FieldState? Ready(
            FieldState left,
            FieldState right,
            out EngineValue.Number? leftNumber,
            out EngineValue.Number? rightNumber)
        {
            leftNumber = null;
            rightNumber = null;
            if (left is FieldState.Error)
            {
                return left;
            }

            if (right is FieldState.Error)
            {
                return right;
            }

            if (left is FieldState.Missing || right is FieldState.Missing)
            {
                return new FieldState.Missing(Union(left, right));
            }

            if (left is not FieldState.Value { Content: EngineValue.Number leftValue }
                || right is not FieldState.Value { Content: EngineValue.Number rightValue })
            {
                return Error(EngineCodes.TypeMismatch);
            }

            leftNumber = leftValue;
            rightNumber = rightValue;
            return null;
        }

        private static UnitTag? Combine(UnitTag left, UnitTag right, bool divide)
        {
            var combined = divide ? left.TryDivide(right, out var result) : left.TryMultiply(right, out result);
            return combined ? result : null;
        }

        private static IReadOnlyList<string> Union(FieldState left, FieldState right)
        {
            var ids = new List<string>();
            Add(left);
            Add(right);
            return ids;

            void Add(FieldState state)
            {
                if (state is not FieldState.Missing missing)
                {
                    return;
                }

                foreach (var id in missing.FieldIds)
                {
                    if (!ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
            }
        }

        private static FieldState Error(string code, string? origin = null) =>
            new FieldState.Error(code, EngineMessages.For(code), origin);
    }
}
