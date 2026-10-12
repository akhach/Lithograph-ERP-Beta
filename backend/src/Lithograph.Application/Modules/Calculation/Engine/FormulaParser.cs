namespace Lithograph.Application.Modules.Calculation.Engine;

internal sealed class ParseResult
{
    public Expr? Expression { get; init; }

    public EngineDiagnostic? Failure { get; init; }

    public int Nodes { get; init; }
}

internal sealed class NodeBudget
{
    public int TemplateNodes { get; set; }
}

internal sealed class FormulaParser
{
    private readonly IReadOnlyList<Token> _tokens;
    private readonly NodeBudget _budget;
    private int _index;
    private int _nodes;
    private EngineDiagnostic? _failure;

    private FormulaParser(IReadOnlyList<Token> tokens, NodeBudget budget)
    {
        _tokens = tokens;
        _budget = budget;
    }

    public static ParseResult Parse(string formula, NodeBudget budget)
    {
        var stream = FormulaTokenizer.Tokenize(formula);
        if (stream.Failure is not null)
        {
            return new ParseResult { Failure = stream.Failure };
        }

        var parser = new FormulaParser(stream.Tokens, budget);
        var expression = parser.ParseComparison(0);
        if (parser._failure is null && expression is not null && parser.Current.Kind != TokenKind.End)
        {
            parser.Fail(EngineCodes.Syntax, EngineMessages.Syntax, parser.Current.Offset, null);
        }

        return new ParseResult
        {
            Expression = parser._failure is null ? expression : null,
            Failure = parser._failure,
            Nodes = parser._nodes,
        };
    }

    private Expr? ParseComparison(int depth)
    {
        if (!DepthAllowed(depth))
        {
            return null;
        }

        var left = ParseAdditive(depth);
        if (left is null || _failure is not null)
        {
            return null;
        }

        if (!IsComparison(Current.Kind))
        {
            return left;
        }

        var op = Current;
        Advance();
        var right = ParseAdditive(depth);
        if (right is null || _failure is not null)
        {
            return null;
        }

        if (IsComparison(Current.Kind))
        {
            Fail(EngineCodes.Syntax, EngineMessages.Syntax, Current.Offset, null);
            return null;
        }

        return Node(new BinaryExpr(op.Text, left, right, op.Offset));
    }

    private Expr? ParseAdditive(int depth)
    {
        if (!DepthAllowed(depth))
        {
            return null;
        }

        var left = ParseTerm(depth);
        while (left is not null && _failure is null && Current.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            var op = Current;
            Advance();
            var right = ParseTerm(depth);
            left = right is null ? null : Node(new BinaryExpr(op.Text, left, right, op.Offset));
        }

        return left;
    }

    private Expr? ParseTerm(int depth)
    {
        if (!DepthAllowed(depth))
        {
            return null;
        }

        var left = ParseUnary(depth);
        while (left is not null && _failure is null && Current.Kind is TokenKind.Star or TokenKind.Slash)
        {
            var op = Current;
            Advance();
            var right = ParseUnary(depth);
            left = right is null ? null : Node(new BinaryExpr(op.Text, left, right, op.Offset));
        }

        return left;
    }

    private Expr? ParseUnary(int depth)
    {
        if (!DepthAllowed(depth))
        {
            return null;
        }

        if (Current.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            var op = Current;
            Advance();
            var operand = ParseUnary(depth + 1);
            return operand is null ? null : Node(new UnaryExpr(op.Text, operand, op.Offset));
        }

        return ParsePrimary(depth);
    }

    private Expr? ParsePrimary(int depth)
    {
        if (!DepthAllowed(depth))
        {
            return null;
        }

        var token = Current;
        switch (token.Kind)
        {
            case TokenKind.Number:
                Advance();
                return Node(new NumberExpr(token.Number, token.Offset));
            case TokenKind.FieldId:
                Advance();
                return Node(new ReferenceExpr(token.Text, true, token.Offset));
            case TokenKind.Identifier:
                return ParseIdentifier(token, depth);
            case TokenKind.LeftParen:
                Advance();
                var inner = ParseComparison(depth + 1);
                if (inner is null || _failure is not null)
                {
                    return null;
                }

                if (Current.Kind != TokenKind.RightParen)
                {
                    Fail(EngineCodes.Syntax, EngineMessages.Syntax, Current.Offset, null);
                    return null;
                }

                Advance();
                return inner;
            default:
                Fail(EngineCodes.Syntax, EngineMessages.Syntax, token.Offset, null);
                return null;
        }
    }

    private Expr? ParseIdentifier(Token token, int depth)
    {
        Advance();
        if (Current.Kind == TokenKind.LeftParen)
        {
            if (!FunctionCatalog.TryFind(token.Text, out var signature))
            {
                Fail(EngineCodes.UnknownFunction, EngineMessages.UnknownFunction, token.Offset, null);
                return null;
            }

            return ParseCall(signature, token.Offset, depth);
        }

        if (FunctionCatalog.IsBoolean(token.Text, out var boolean))
        {
            return Node(new BooleanExpr(boolean, token.Offset));
        }

        if (!FunctionCatalog.IsKey(token.Text) || FunctionCatalog.IsReserved(token.Text))
        {
            Fail(EngineCodes.Syntax, EngineMessages.Syntax, token.Offset, null);
            return null;
        }

        return Node(new ReferenceExpr(token.Text, false, token.Offset));
    }

    private Expr? ParseCall(FunctionSignature signature, int offset, int depth)
    {
        Advance();
        var arguments = new List<Expr>();
        if (Current.Kind != TokenKind.RightParen)
        {
            while (_failure is null)
            {
                if (arguments.Count >= EngineLimits.Arguments)
                {
                    Fail(EngineCodes.LimitExceeded, EngineMessages.Limit, Current.Offset, EngineLimitNames.Arguments);
                    return null;
                }

                var argument = ParseComparison(depth + 1);
                if (argument is null || _failure is not null)
                {
                    return null;
                }

                arguments.Add(argument);
                if (Current.Kind != TokenKind.Comma)
                {
                    break;
                }

                Advance();
                if (Current.Kind == TokenKind.RightParen)
                {
                    Fail(EngineCodes.Syntax, EngineMessages.Syntax, Current.Offset, null);
                    return null;
                }
            }
        }

        if (_failure is not null)
        {
            return null;
        }

        if (Current.Kind != TokenKind.RightParen)
        {
            Fail(EngineCodes.Syntax, EngineMessages.Syntax, Current.Offset, null);
            return null;
        }

        Advance();
        if (arguments.Count < signature.Minimum || arguments.Count > signature.Maximum)
        {
            Fail(EngineCodes.ArgumentCount, EngineMessages.ArgumentCount, offset, null);
            return null;
        }

        return Node(new CallExpr(signature.Name, arguments, offset));
    }

    private Expr? Node(Expr expr)
    {
        if (_failure is not null)
        {
            return null;
        }

        _nodes++;
        _budget.TemplateNodes++;
        if (_nodes > EngineLimits.NodesPerFormula)
        {
            Fail(EngineCodes.LimitExceeded, EngineMessages.Limit, expr.Offset, EngineLimitNames.NodesPerFormula);
            return null;
        }

        if (_budget.TemplateNodes > EngineLimits.NodesPerTemplate)
        {
            Fail(EngineCodes.LimitExceeded, EngineMessages.Limit, expr.Offset, EngineLimitNames.NodesPerTemplate);
            return null;
        }

        return expr;
    }

    private bool DepthAllowed(int depth)
    {
        if (_failure is not null)
        {
            return false;
        }

        if (depth > EngineLimits.NestingDepth)
        {
            Fail(EngineCodes.LimitExceeded, EngineMessages.Limit, Current.Offset, EngineLimitNames.NestingDepth);
            return false;
        }

        return true;
    }

    private void Fail(string code, string message, int offset, string? limit)
    {
        _failure ??= new EngineDiagnostic(code, message, offset, limit);
    }

    private Token Current => _tokens[_index];

    private void Advance()
    {
        if (_index < _tokens.Count - 1)
        {
            _index++;
        }
    }

    private static bool IsComparison(TokenKind kind) => kind is
        TokenKind.Equal or TokenKind.NotEqual or TokenKind.Less or TokenKind.LessOrEqual or TokenKind.Greater or TokenKind.GreaterOrEqual;
}
