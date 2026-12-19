namespace XylemUI.Primitives;

/// <summary>
/// The expressions a number box computes when <c>NumberBoxOptions.AcceptsExpression</c> is on (design §13.1, "文字の入力の組",
/// "式"): the four operations, powers, and parentheses, in the grammar of WinUI's <c>NumberBoxParser</c> (microsoft-ui-xaml
/// <c>3f2cbed9</c>, <c>controls/dev/NumberBox/NumberBoxParser.cpp</c>): the tokens of lines 12 to 73, the precedence of lines 95 to
/// 107, which applies the operators of one level from the left (<c>^</c> too), and the computation of lines 182 to 253. Each number is
/// read by the box's own parsing.
/// </summary>
internal static class NumberBoxExpression
{
    private const string Operators = "+-*/^";

    /// <summary>
    /// Computes an expression.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="parse">Reads one number, <see langword="null"/> for text that is none.</param>
    /// <returns>The value; <see langword="null"/> for text that is no expression, a division by 0, and a value that is not finite
    /// (decided in PR #1212's question 11).</returns>
    public static double? Compute(ReadOnlySpan<char> text, Func<ReadOnlySpan<char>, double?> parse)
    {
        if (Tokens(text, parse) is not { Count: > 0 } tokens || Postfix(tokens) is not { Count: > 0 } postfix)
        {
            return null;
        }

        return Evaluate(postfix) is { } value && double.IsFinite(value) ? value : null;
    }

    // The tokens of the text (GetTokens): a number or an opening parenthesis where a number is expected, else an operator or a closing
    // parenthesis; spaces are skipped. Null for text that is none of these.
    private static List<Token>? Tokens(ReadOnlySpan<char> text, Func<ReadOnlySpan<char>, double?> parse)
    {
        var tokens = new List<Token>();
        bool expectNumber = true;
        for (int at = 0; at < text.Length; at++)
        {
            char next = text[at];
            if (next == ' ')
            {
                continue;
            }

            if (expectNumber)
            {
                if (next == '(')
                {
                    tokens.Add(new Token(TokenKind.Parenthesis, next, 0));
                    continue;
                }

                int length = NumberLength(text[at..]);
                if (length == 0 || parse(text.Slice(at, length)) is not { } value)
                {
                    return null;
                }

                tokens.Add(new Token(TokenKind.Number, '\0', value));
                at += length - 1;
                expectNumber = false;
            }
            else if (Operators.Contains(next, StringComparison.Ordinal))
            {
                tokens.Add(new Token(TokenKind.Operator, next, 0));
                expectNumber = true;
            }
            else if (next == ')')
            {
                tokens.Add(new Token(TokenKind.Parenthesis, next, 0));
            }
            else
            {
                return null;
            }
        }

        return tokens;
    }

    // The length of what may be a number at the start (GetNextNumber's ^-?([^-+/*\(\)\^\s]+)): a minus sign, then one or more
    // characters that are no operator, no parenthesis, and no white space; 0 for none.
    private static int NumberLength(ReadOnlySpan<char> text)
    {
        int at = text.Length > 0 && text[0] == '-' ? 1 : 0;
        int start = at;
        while (
            at < text.Length
            && !Operators.Contains(text[at], StringComparison.Ordinal)
            && text[at] is not ('(' or ')')
            && !char.IsWhiteSpace(text[at])
        )
        {
            at++;
        }

        return at > start ? at : 0;
    }

    private static int Precedence(char operation) =>
        operation switch
        {
            '*' or '/' => 1,
            '^' => 2,
            _ => 0,
        };

    // The tokens from infix to postfix (ConvertInfixToPostfix); null for parentheses that do not match.
    private static List<Token>? Postfix(List<Token> infix)
    {
        var postfix = new List<Token>(infix.Count);
        var operators = new Stack<Token>();
        foreach (Token token in infix)
        {
            switch (token.Kind)
            {
                case TokenKind.Number:
                    postfix.Add(token);
                    break;
                case TokenKind.Operator:
                    while (
                        operators.TryPeek(out Token top)
                        && top.Kind != TokenKind.Parenthesis
                        && Precedence(top.Character) >= Precedence(token.Character)
                    )
                    {
                        postfix.Add(operators.Pop());
                    }

                    operators.Push(token);
                    break;
                default:
                    if (token.Character == '(')
                    {
                        operators.Push(token);
                        break;
                    }

                    while (operators.TryPeek(out Token open) && open.Character != '(')
                    {
                        postfix.Add(operators.Pop());
                    }

                    if (operators.Count == 0)
                    {
                        return null;
                    }

                    _ = operators.Pop();
                    break;
            }
        }

        while (operators.TryPop(out Token rest))
        {
            if (rest.Kind == TokenKind.Parenthesis)
            {
                return null;
            }

            postfix.Add(rest);
        }

        return postfix;
    }

    // The value of postfix tokens (ComputePostfixExpression); null for too few or too many numbers, and for a division by 0.
    private static double? Evaluate(List<Token> postfix)
    {
        var stack = new Stack<double>();
        foreach (Token token in postfix)
        {
            if (token.Kind == TokenKind.Number)
            {
                stack.Push(token.Value);
                continue;
            }

            if (stack.Count < 2)
            {
                return null;
            }

            double right = stack.Pop();
            double left = stack.Pop();
            switch (token.Character)
            {
                case '-':
                    stack.Push(left - right);
                    break;
                case '+':
                    stack.Push(left + right);
                    break;
                case '*':
                    stack.Push(left * right);
                    break;
                case '/':
                    if (right == 0)
                    {
                        return null;
                    }

                    stack.Push(left / right);
                    break;
                default:
                    stack.Push(Math.Pow(left, right));
                    break;
            }
        }

        return stack.Count == 1 ? stack.Pop() : null;
    }

    private enum TokenKind : byte
    {
        Number,
        Operator,
        Parenthesis,
    }

    // A token: a number and its value, or an operator or a parenthesis and its character. Not a record, whose text would keep
    // PrintMembers in every app (design §0.1, "record の文字").
    private readonly struct Token(TokenKind kind, char character, double value)
    {
        public TokenKind Kind { get; } = kind;

        public char Character { get; } = character;

        public double Value { get; } = value;
    }
}
