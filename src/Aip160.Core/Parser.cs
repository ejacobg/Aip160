using Aip160.Core.Ast;

namespace Aip160.Core;

public class Parser
{
    private readonly Lexer _lexer;
    private Token _currToken;
    private Queue<Token> _nextTokens;

    public Parser(Lexer lexer)
    {
        _lexer = lexer;
        _currToken = _lexer.NextToken();
        _nextTokens = new Queue<Token>();
    }

    /// <summary>
    /// <code>
    /// filter
    ///     : [expression]
    ///     ;
    /// </code>
    /// </summary>
    public Filter ParseFilter()
    {
        if (CurrTokenIs(TokenKind.End))
            return new Filter(null);

        if (CurrTokenIs(TokenKind.Whitespace))
            throw Exception("A filter can't start with whitespace", _currToken);

        var expression = ParseExpressionAfter(null);

        if (CurrTokenIs(TokenKind.RParen))
            throw Exception($"{Unexpected(_currToken)}: there's no '(' for it to close", _currToken);

        // The expression stops at the first token that can't continue it. Whitespace would have
        // been read as a separator, so this token comes straight after the last filter.
        if (!CurrTokenIs(TokenKind.End))
            throw Exception($"{Unexpected(_currToken)}. Separate filters with whitespace", _currToken);

        return new Filter(expression);
    }

    /// <summary>
    /// <code>
    /// expression
    ///     : sequence {WS AND WS sequence}
    ///     ;
    /// </code>
    /// </summary>
    public Expression ParseExpression()
    {
        var sequence = ParseSequence();

        var nextSequences = new List<Sequence>();
        while (CurrTokenIs(TokenKind.Whitespace) && NextTokensAre(TokenKind.And, TokenKind.Whitespace))
        {
            var and = PeekNextToken();
            AdvanceTokens(3);
            var nextSequence = WrapFirstTokenException(ParseSequence, WrapCurrentWant(and, "a filter"));
            nextSequences.Add(nextSequence);
        }

        return new Expression(sequence, [.. nextSequences]);
    }

    /// <summary>
    /// <code>
    /// sequence
    ///     : factor {WS factor}
    ///     ;
    /// </code>
    /// <c>WS AND WS</c> ends the sequence rather than starting another factor. See <see cref="ParseExpression"/>.
    /// </summary>
    public Sequence ParseSequence()
    {
        var factor = ParseFactor();

        var nextFactors = new List<Factor>();
        // `WS AND WS` signifies the end of a sequence; let ParseExpression consume it.
        while (CurrTokenIs(TokenKind.Whitespace) && !NextTokensAre(TokenKind.And, TokenKind.Whitespace))
        {
            var next = PeekNextTokens(2).ToList();
            switch (next[0].Kind)
            {
                case TokenKind.End:
                    throw Exception("A filter can't end with whitespace", _currToken);
                case TokenKind.RParen:
                    throw Exception("Whitespace isn't allowed before ')'", _currToken);
            }

            // `a AND` or `(a OR)`: an operator with nothing after it. Without whitespace after it,
            // it would otherwise be read as the start of another factor.
            if (next[0].Kind is TokenKind.And or TokenKind.Or && next[1].Kind is TokenKind.End or TokenKind.RParen)
                throw FormatGotCurrentWant(next[1], next[0], "a filter");

            AdvanceTokens(1); // WS
            var nextFactor = WrapFirstTokenException(ParseFactor, e => Exception(Unexpected(e.Found), e.Found));
            nextFactors.Add(nextFactor);
        }

        return new Sequence(factor, [.. nextFactors]);
    }

    /// <summary>
    /// <code>
    /// factor
    ///     : term {WS OR WS term}
    ///     ;
    /// </code>
    /// </summary>
    public Factor ParseFactor()
    {
        var term = ParseTerm();

        var nextTerms = new List<Term>();
        while (CurrTokenIs(TokenKind.Whitespace) && NextTokensAre(TokenKind.Or, TokenKind.Whitespace))
        {
            var or = PeekNextToken();
            AdvanceTokens(3);
            var nextTerm = WrapFirstTokenException(ParseTerm, WrapCurrentWant(or, "a filter"));
            nextTerms.Add(nextTerm);
        }

        return new Factor(term, [.. nextTerms]);
    }

    /// <summary>
    /// <code>
    /// term
    ///     : [(NOT WS | MINUS)] simple
    ///     ;
    /// </code>
    /// A <c>MINUS</c> at the start of a term is always negation, so <c>-30</c> parses to <c>(isNegated, 30)</c>.
    /// Any <c>MINUS</c> after it is treated as text, so <c>--a</c> and <c>NOT -a</c> both parse as <c>(isNegated, -a)</c>.
    /// </summary>
    public Term ParseTerm()
    {
        // `NOT` or `(NOT)`: a NOT with nothing after it.
        if (CurrTokenIs(TokenKind.Not) && PeekNextToken().Kind is TokenKind.End or TokenKind.RParen)
            throw FormatGotCurrentWant(PeekNextToken(), _currToken, "a filter");

        var negation = _currToken;

        if (CurrTokenIs(TokenKind.Not) && NextTokenIs(TokenKind.Whitespace))
        {
            AdvanceTokens(2);
            return new Term(true, WrapFirstTokenException(ParseSimple, WrapCurrentWant(negation, "a filter")));
        }

        if (CurrTokenIs(TokenKind.Minus))
        {
            AdvanceTokens(1);
            return new Term(true, WrapFirstTokenException(ParseSimple, WrapCurrentWant(negation, "a filter")));
        }

        return new Term(false, ParseSimple());
    }

    /// <summary>
    /// <code>
    /// simple
    ///     : restriction
    ///     | composite
    ///     ;
    /// </code>
    /// A keyword can only start a simple as the name of a function or field path, as in
    /// <c>AND(x)</c>. Anywhere else it's an operator with nothing before it, as in <c>AND a</c> or
    /// <c>a AND AND b</c>, and this throws an <see cref="UnexpectedFirstTokenException"/> for the
    /// caller to reword.
    /// </summary>
    public ISimple ParseSimple()
    {
        if (CurrTokenIsKeyword() && PeekNextToken().Kind is not (TokenKind.LParen or TokenKind.Dot))
            throw FirstTokenIsNot("a filter");

        if (CurrTokenIs(TokenKind.LParen))
            return ParseComposite();

        return ParseRestriction();
    }

    /// <summary>
    /// <code>
    /// composite
    ///     : LPAREN expression RPAREN
    ///     ;
    /// </code>
    /// </summary>
    public Composite ParseComposite()
    {
        var lParen = _currToken;
        ParseToken(TokenKind.LParen);

        if (CurrTokenIs(TokenKind.Whitespace))
            throw Exception("Whitespace isn't allowed after '('", _currToken);

        var expression = ParseExpressionAfter(lParen);

        if (CurrTokenIs(TokenKind.End))
            throw Exception("Missing ')' to close this '('", lParen);
        if (!CurrTokenIs(TokenKind.RParen))
            throw Exception($"{Unexpected(_currToken)}, expected ')' to close the '(' at column {lParen.Start + 1}", _currToken);
        AdvanceTokens(1);

        return new Composite(expression);
    }

    /// <summary>
    /// <code>
    /// restriction
    ///     : comparable [[WS] comparator [WS] arg]
    ///     ;
    /// </code>
    /// A <c>WS</c> after the comparable belongs to the restriction only if a comparator follows it;
    /// otherwise it separates factors in a sequence.
    /// </summary>
    public Restriction ParseRestriction()
    {
        // `=1`: a comparator with nothing before it.
        var comparable = WrapFirstTokenException(ParseComparable, e => e.Found.Kind.IsComparator()
            ? Exception($"{Unexpected(e.Found)}, expected a field or value before it", e.Found)
            : null);

        if (CurrTokenIs(TokenKind.Whitespace) && PeekNextToken().Kind.IsComparator())
            AdvanceTokens(1);

        if (!_currToken.Kind.IsComparator())
            return new Restriction(comparable, null);

        var condition = DemoteFirstTokenExceptions(ParseCondition);

        // `a = 1 = 2`
        var extra = CurrTokenIs(TokenKind.Whitespace) ? PeekNextToken() : _currToken;
        if (extra.Kind.IsComparator())
            throw Exception($"{Unexpected(extra)}. A restriction can only have one comparator", extra);

        return new Restriction(comparable, condition);
    }

    /// <summary>
    /// <code>
    /// comparable
    ///     : member
    ///     | function
    ///     ;
    /// </code>
    /// Lookahead is needed since members and functions share the dotted.navigation.syntax.
    /// </summary>
    public Ast.IComparable ParseComparable()
    {
        var traversal = new List<Token>();

        if (CurrTokenIs(TokenKind.String))
            return ParseMemberWithString();

        traversal.AddRange(ParseNameTokens());

        while (CurrTokenIs(TokenKind.Dot))
        {
            var dot = _currToken;
            traversal.Add(dot);
            AdvanceTokens(1);

            if (CurrTokenIs(TokenKind.String))
            {
                PushBackTokens(traversal);
                return ParseMemberWithString();
            }

            traversal.AddRange(WrapFirstTokenException(ParseNameTokens, WrapCurrentWant(dot, "a field name")));
        }

        var traversalEndsWithLParen = CurrTokenIs(TokenKind.LParen);

        PushBackTokens(traversal);

        if (traversalEndsWithLParen)
            return ParseFunction();
        else
            return ParseMember();

        // A path containing a string can only be a member, since a function name can't be quoted.
        Member ParseMemberWithString()
        {
            var member = ParseMember();
            if (CurrTokenIs(TokenKind.LParen))
                throw Exception("A function name can't contain a quoted string", _currToken);
            return member;
        }
    }

    /// <summary>
    /// The <c>comparator [WS] arg</c> part of:
    /// <code>
    /// restriction
    ///     : comparable [[WS] comparator [WS] arg]
    ///     ;
    /// </code>
    /// </summary>
    public Condition ParseCondition()
    {
        var comparatorToken = _currToken;
        var comparator = TryParseComparator()
            ?? throw FirstTokenIsNot("a comparator");

        TryParseToken(TokenKind.Whitespace);

        var arg = WrapFirstTokenException(ParseArg, WrapCurrentWant(comparatorToken, "a value"));
        return new Condition(comparator, arg);
    }

    /// <summary>
    /// <code>
    /// comparator
    ///     : LESS_EQUALS      # &lt;=
    ///     | LESS_THAN        # &lt;
    ///     | GREATER_EQUALS   # &gt;=
    ///     | GREATER_THAN     # &gt;
    ///     | NOT_EQUALS       # !=
    ///     | EQUALS           # =
    ///     | HAS              # :
    ///     ;
    /// </code>
    /// </summary>
    public Comparator? TryParseComparator()
    {
        var comparator = _currToken.Kind switch
        {
            TokenKind.LessEquals => new Comparator(ComparatorKind.LessEquals),
            TokenKind.LessThan => new Comparator(ComparatorKind.LessThan),
            TokenKind.GreaterEquals => new Comparator(ComparatorKind.GreaterEquals),
            TokenKind.GreaterThan => new Comparator(ComparatorKind.GreaterThan),
            TokenKind.NotEquals => new Comparator(ComparatorKind.NotEquals),
            TokenKind.Equals => new Comparator(ComparatorKind.Equals),
            TokenKind.Has => new Comparator(ComparatorKind.Has),
            _ => null
        };

        if (comparator != null)
            AdvanceTokens(1);

        return comparator;
    }

    /// <summary>
    /// <code>
    /// arg
    ///     : comparable
    ///     | composite
    ///     ;
    /// </code>
    /// </summary>
    public IArg ParseArg()
    {
        if (CurrTokenIs(TokenKind.LParen))
            return ParseComposite();

        return ParseComparable();
    }

    /// <summary>
    /// <code>
    /// member
    ///     : value {DOT field}
    ///     ;
    /// </code>
    /// </summary>
    public Member ParseMember()
    {
        var value = ParseValue();

        var fields = new List<IField>();
        while (CurrTokenIs(TokenKind.Dot))
        {
            var dot = _currToken;
            AdvanceTokens(1);
            var field = WrapFirstTokenException(ParseField, WrapCurrentWant(dot, "a field name"));
            fields.Add(field);
        }

        return new Member(value, [.. fields]);
    }

    /// <summary>
    /// <code>
    /// function
    ///     : name {DOT name} LPAREN [WS] [argList] RPAREN
    ///     ;
    /// </code>
    /// </summary>
    public Function ParseFunction()
    {
        var nameList = ParseNameList();
        return DemoteFirstTokenExceptions(() => ParseFunction(nameList));
    }

    /// <summary>
    /// The <c>LPAREN [WS] [argList] RPAREN</c> part of:
    /// <code>
    /// function
    ///     : name {DOT name} LPAREN [WS] [argList] RPAREN
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="nameList">The already-parsed <c>name {DOT name}</c> part.</param>
    public Function ParseFunction(NameList nameList)
    {
        var lParen = _currToken;
        ParseToken(TokenKind.LParen);

        TryParseToken(TokenKind.Whitespace);

        if (CurrTokenIs(TokenKind.RParen))
        {
            AdvanceTokens(1);
            return new Function(nameList, null);
        }

        var argList = WrapFirstTokenException(ParseArgList, WrapCurrentWant(lParen, "an argument"));

        if (CurrTokenIs(TokenKind.End))
            throw Exception($"Missing ')' to close the arguments of '{NameText(nameList)}'", lParen);
        if (!CurrTokenIs(TokenKind.RParen))
            throw Exception($"{Unexpected(_currToken)} after an argument, expected ',' or ')'", _currToken);
        AdvanceTokens(1);

        return new Function(nameList, argList);

        static string NameText(NameList nameList) => string.Join(".", nameList.Args.Select(name => name switch
        {
            Text text => text.Value,
            Keyword keyword => keyword.Kind.ToString().ToUpperInvariant(),
            _ => "?",
        }));
    }

    /// <summary>
    /// <code>
    /// value
    ///     : text
    ///     | STRING
    ///     ;
    /// </code>
    /// </summary>
    public IValue ParseValue()
    {
        return _currToken.Kind switch
        {
            TokenKind.Minus => ParseText(),
            TokenKind.Text => ParseText(),
            TokenKind.String => ParseString(),
            TokenKind.And or TokenKind.Or or TokenKind.Not => throw Exception(
                $"'{_currToken.Value}' is a keyword and can't be used as a value. To use it as a value, quote it: \"{_currToken.Value}\"",
                _currToken),
            _ => throw FirstTokenIsNot("a value"),
        };
    }

    /// <summary>
    /// <code>
    /// field
    ///     : value
    ///     | keyword
    ///     ;
    /// </code>
    /// </summary>
    public IField ParseField()
    {
        var keyword = TryParseKeyword();
        if (keyword != null)
        {
            return keyword;
        }

        return ParseValue();
    }

    /// <summary>
    /// The <c>name {DOT name}</c> part of:
    /// <code>
    /// function
    ///     : name {DOT name} LPAREN [WS] [argList] RPAREN
    ///     ;
    /// </code>
    /// </summary>
    public NameList ParseNameList()
    {
        var name = ParseName();

        var names = new List<IName>();
        while (CurrTokenIs(TokenKind.Dot))
        {
            var dot = _currToken;
            AdvanceTokens(1);
            var nextName = WrapFirstTokenException(ParseName, WrapCurrentWant(dot, "a field name"));
            names.Add(nextName);
        }

        return new NameList(name, [.. names]);
    }

    /// <summary>
    /// <code>
    /// argList
    ///     : arg [WS] {COMMA [WS] arg [WS]}
    ///     ;
    /// </code>
    /// </summary>
    public ArgList ParseArgList()
    {
        var arg = ParseArg();

        TryParseToken(TokenKind.Whitespace);

        var nextArgs = new List<IArg>();
        while (CurrTokenIs(TokenKind.Comma))
        {
            var comma = _currToken;
            AdvanceTokens(1);
            TryParseToken(TokenKind.Whitespace);
            var nextArg = WrapFirstTokenException(ParseArg, WrapCurrentWant(comma, "an argument"));
            nextArgs.Add(nextArg);
            TryParseToken(TokenKind.Whitespace);
        }

        return new ArgList(arg, [.. nextArgs]);
    }

    /// <summary>
    /// <code>
    /// name
    ///     : text
    ///     | keyword
    ///     ;
    /// </code>
    /// </summary>
    public IName ParseName()
    {
        var keyword = TryParseKeyword();
        if (keyword != null)
        {
            return keyword;
        }

        return ParseText();
    }

    /// <summary>
    /// <code>
    /// name
    ///     : text
    ///     | keyword
    ///     ;
    /// </code>
    /// </summary>
    public List<Token> ParseNameTokens()
    {
        if (CurrTokenIsKeyword())
        {
            var currToken = _currToken;
            AdvanceTokens(1);
            return [currToken];
        }

        return ParseTextTokens();
    }

    /// <summary>
    /// <code>
    /// text
    ///     : MINUS {MINUS} [TEXT | keyword]
    ///     | TEXT
    ///     ;
    /// </code>
    /// The original grammar's <c>TEXT</c>: free-form characters without whitespace or <c>.</c> (dot).
    /// </summary>
    /// <remarks>
    /// The lexer splits off a <c>-</c> at the start of a word as <see cref="TokenKind.Minus"/>, and
    /// reads a word that is exactly <c>AND</c>, <c>OR</c> or <c>NOT</c> as a keyword. This joins those
    /// tokens back into one text value. For example, <c>-1</c>, <c>--a</c>, <c>-NOT</c> and <c>-</c> are each a single text value.
    /// A <c>-</c> at the start of a term is negation instead; <see cref="ParseTerm"/> consumes it first.
    /// </remarks>
    public Text ParseText()
    {
        return new Text(string.Join("", ParseTextTokens().Select(t => t.Value)));
    }

    /// <summary>
    /// <code>
    /// text
    ///     : MINUS {MINUS} [TEXT | keyword]
    ///     | TEXT
    ///     ;
    /// </code>
    /// </summary>
    public List<Token> ParseTextTokens()
    {
        if (CurrTokenIs(TokenKind.Minus))
        {
            var textTokens = ParseMinusRun();
            if (CurrTokenIs(TokenKind.Text) || CurrTokenIsKeyword())
            {
                textTokens.Add(_currToken);
                AdvanceTokens(1);
            }
            return textTokens;
        }

        if (CurrTokenIs(TokenKind.Text))
        {
            var currToken = _currToken;
            AdvanceTokens(1);
            return [currToken];
        }

        throw FirstTokenIsNot("a name");
    }

    /// <summary>
    /// The <c>STRING</c> terminal: a single- or double-quoted string.
    /// </summary>
    public Ast.String ParseString()
    {
        var @string = ParseString(_currToken);
        AdvanceTokens(1);
        return @string;
    }

    /// <summary>
    /// The <c>STRING</c> terminal: a single- or double-quoted string.
    /// </summary>
    /// <param name="token">An already-read token. No tokens are consumed.</param>
    public static Ast.String ParseString(Token token)
    {
        if (token.Kind == TokenKind.String)
            return new Ast.String(token.Value);

        throw new UnexpectedFirstTokenException($"Unexpected token {token.Kind}, expected a string", token);
    }

    /// <summary>
    /// <code>
    /// keyword
    ///     : NOT
    ///     | AND
    ///     | OR
    ///     ;
    /// </code>
    /// </summary>
    /// <returns>The keyword, or <see langword="null"/> if the current token isn't one.</returns>
    public Keyword? TryParseKeyword()
    {
        var keyword = TryParseKeyword(_currToken);

        if (keyword == null)
            return null;

        AdvanceTokens(1);
        return keyword;
    }

    /// <summary>
    /// <code>
    /// keyword
    ///     : NOT
    ///     | AND
    ///     | OR
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="token">An already-read token. No tokens are consumed.</param>
    /// <returns>The keyword, or <see langword="null"/> if the token isn't one.</returns>
    public static Keyword? TryParseKeyword(Token token)
    {
        KeywordKind? kind = token.Kind switch
        {
            TokenKind.Not => KeywordKind.Not,
            TokenKind.And => KeywordKind.And,
            TokenKind.Or => KeywordKind.Or,
            _ => null
        };

        if (kind == null)
            return null;

        return new Keyword(kind.Value);
    }

    /// <summary>
    /// The <c>MINUS {MINUS}</c> part of:
    /// <code>
    /// text
    ///     : MINUS {MINUS} [TEXT | keyword]
    ///     | TEXT
    ///     ;
    /// </code>
    /// </summary>
    /// <returns>The <see cref="TokenKind.Minus"/> tokens read, which is empty if the current token isn't one.</returns>
    public List<Token> ParseMinusRun()
    {
        var minusRun = new List<Token>();
        while (CurrTokenIs(TokenKind.Minus))
        {
            minusRun.Add(_currToken);
            AdvanceTokens(1);
        }
        return minusRun;
    }

    private void ParseToken(TokenKind kind)
    {
        if (CurrTokenIs(kind))
            AdvanceTokens(1);
        else
            throw FirstTokenIsNot(kind.ToString());
    }

    /// <summary>
    /// Runs <paramref name="parse"/>, and if it fails before consuming anything, lets
    /// <paramref name="rewrap"/> replace that error with one that uses this caller's context.
    /// Errors further in pass through.
    /// </summary>
    /// <param name="parse">The rule to run.</param>
    /// <param name="rewrap">
    /// Builds the replacement error from the original, or returns <see langword="null"/> to keep the
    /// original.
    /// </param>
    private static T WrapFirstTokenException<T>(Func<T> parse, Func<UnexpectedFirstTokenException, ParserException?> rewrap)
    {
        try
        {
            return parse();
        }
        catch (UnexpectedFirstTokenException e)
        {
            var replacement = rewrap(e);
            if (replacement is null)
                throw;
            throw replacement;
        }
    }

    /// <summary>
    /// Runs <paramref name="parse"/> after this rule has already consumed tokens. If it fails before
    /// consuming anything itself, that's still partway through this rule, so the error is turned
    /// into a plain <see cref="UnexpectedTokenException"/> that this rule's callers won't reword.
    /// </summary>
    private static T DemoteFirstTokenExceptions<T>(Func<T> parse) =>
        WrapFirstTokenException(parse, e => new UnexpectedTokenException(e.Reason, e.Position, e.Length, e.Found, e));

    /// <summary>
    /// Runs <see cref="ParseExpression"/> at the start of the filter or just inside a composite's
    /// <c>(</c>. If no filter starts there, throws "'AND' needs a filter before it" for an operator,
    /// or "Unexpected token {token} after {after}, expected a filter" for anything else.
    /// </summary>
    /// <param name="after">The <c>(</c> before the expression, or <see langword="null"/> at the start of the filter.</param>
    private Expression ParseExpressionAfter(Token? after)
    {
        return WrapFirstTokenException(ParseExpression, e =>
        {
            var found = e.Found;
            if (found.Kind is TokenKind.And or TokenKind.Or)
                return Exception($"'{found.Value}' needs a filter before it", found);
            return after is null
                ? FormatGotWant(found, "a filter")
                : FormatGotCurrentWant(found, after, "a filter");
        });
    }

    /// <summary>
    /// "Unexpected token {current token}, expected {what}", for a rule that failed before consuming
    /// anything. Its caller can reword it.
    /// </summary>
    private UnexpectedFirstTokenException FirstTokenIsNot(string what) =>
        new($"{Unexpected(_currToken)}, expected {what}", _currToken);

    private UnexpectedTokenException FormatGotCurrentWant(Token got, Token current, string want)
    {
        return new($"{Unexpected(got)} after {Describe(current)}, expected {want}", got);
    }

    private UnexpectedTokenException FormatGotWant(Token got, string want)
    {
        return new($"{Unexpected(got)}, expected {want}", got);
    }

    private Func<UnexpectedFirstTokenException, ParserException> WrapCurrentWant(Token current, string want) =>
        e => FormatGotCurrentWant(e.Found, current, want);

    /// <summary>
    /// The start of an error message about <paramref name="found"/>: "Unexpected token ','",
    /// "Unexpected whitespace" or "Unexpected end of filter".
    /// </summary>
    private string Unexpected(Token found) => found.Kind switch
    {
        TokenKind.End => "Unexpected end of filter",
        TokenKind.Whitespace => "Unexpected whitespace",
        _ => $"Unexpected token {Describe(found)}",
    };

    /// <summary>A specific error that callers pass through unchanged.</summary>
    private static ParserException Exception(string reason, Token at) => new(reason, at);

    /// <summary>Describes a token for an error message, as the user typed it.</summary>
    private string Describe(Token token) => token.Kind switch
    {
        TokenKind.End => "the end of the filter",
        TokenKind.Whitespace => "whitespace",
        TokenKind.String => _lexer.Input.Substring(token.Start, token.Length),
        _ => $"'{token.Value}'",
    };

    private void TryParseToken(TokenKind kind)
    {
        if (CurrTokenIs(kind))
            AdvanceTokens(1);
    }

    private void AdvanceTokens(int count)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Count must be greater than zero");
        }

        while (_nextTokens.Count > 0 && count > 0)
        {
            _currToken = _nextTokens.Dequeue();
            count--;
        }

        while (count > 0)
        {
            _currToken = _lexer.NextToken();
            count--;
        }
    }

    /// <summary>
    /// Forces the given tokens to the front of the sequence. The current token and the set of next tokens are sent to the back of the queue.
    /// </summary>
    /// <param name="tokens">The tokens to push back.</param>
    private void PushBackTokens(IEnumerable<Token> tokens)
    {
        var buffer = new Queue<Token>(tokens);
        buffer.Enqueue(_currToken);
        foreach(var token in _nextTokens)
        {
            buffer.Enqueue(token);
        }
        _nextTokens = buffer;
        AdvanceTokens(1);
    }

    private Token PeekNextToken()
    {
        if (_nextTokens.TryPeek(out var token))
        {
            return token;
        }
        else
        {
            var nextToken = _lexer.NextToken();
            _nextTokens.Enqueue(nextToken);
            return nextToken;
        }
    }

    private IEnumerable<Token> PeekNextTokens(int count)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Count must be greater than zero");
        }

        while (_nextTokens.Count < count)
        {
            var nextToken = _lexer.NextToken();
            _nextTokens.Enqueue(nextToken);
        }

        return _nextTokens.Take(count);
    }

    private bool CurrTokenIs(TokenKind kind)
    {
        return _currToken.Kind == kind;
    }

    private bool CurrTokenIsKeyword()
    {
        return _currToken.Kind.IsKeyword();
    }

    private bool NextTokenIs(TokenKind kind)
    {
        return PeekNextToken().Kind == kind;
    }

    private bool NextTokensAre(params TokenKind[] kinds)
    {
        return PeekNextTokens(kinds.Length).Select(t => t.Kind).SequenceEqual(kinds);
    }
}
