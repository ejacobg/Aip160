using Aip160.Core.Ast;

namespace Aip160.Core;

public class Parser
{
    private readonly Lexer _lexer;
    /// <summary>
    /// The last token consumed that wasn't whitespace, or <see langword="null"/> at the start of the
    /// filter. Error messages use it to say what the problem came after.
    /// </summary>
    private Token? _prevToken;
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
            throw Error("A filter can't start with whitespace", _currToken);

        var expression = ParseExpression();

        if (CurrTokenIs(TokenKind.RParen))
            throw Error("Unexpected ')': there's no '(' for it to close", _currToken);

        if (!CurrTokenIs(TokenKind.End))
            throw Error($"Unexpected {Describe(_currToken)} after {Describe(_prevToken!)}", _currToken);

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
            AdvanceTokens(3);
            var nextSequence = ParseSequence();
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
            switch (PeekNextToken().Kind)
            {
                case TokenKind.End:
                    throw Error("A filter can't end with whitespace", _currToken);
                case TokenKind.RParen:
                    throw Error("Whitespace isn't allowed before ')'", _currToken);
            }

            AdvanceTokens(1); // WS
            var nextFactor = ParseFactor();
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
            AdvanceTokens(3);
            var nextTerm = ParseTerm();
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
        var isNegated = false;

        if (CurrTokenIs(TokenKind.Not) && NextTokenIs(TokenKind.Whitespace))
        {
            isNegated = true;
            AdvanceTokens(2);
        }
        else if (CurrTokenIs(TokenKind.Minus))
        {
            isNegated = true;
            AdvanceTokens(1);
        }

        var simple = ParseSimple();

        return new Term(isNegated, simple);
    }

    /// <summary>
    /// <code>
    /// simple
    ///     : restriction
    ///     | composite
    ///     ;
    /// </code>
    /// </summary>
    public ISimple ParseSimple()
    {
        RequireSimpleStart();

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
            throw Error("Whitespace isn't allowed after '('", _currToken);

        var expression = ParseExpression();

        if (CurrTokenIs(TokenKind.End))
            throw Error("Missing ')' to close this '('", lParen);
        if (!CurrTokenIs(TokenKind.RParen))
            throw Error($"Expected ')' to close the '(' at column {lParen.Start + 1}, but found {Describe(_currToken)}", _currToken);
        AdvanceTokens(1);

        return new Composite(expression);
    }

    /// <summary>
    /// <code>
    /// restriction
    ///     : comparable [[WS] comparator [WS] arg]
    ///     ;
    /// </code>
    /// <code>
    /// restriction
    ///     : comparable
    ///     | comparable comparator arg
    ///     | comparable comparator WS arg
    ///     | comparable WS comparator arg
    ///     | comparable WS comparator WS arg
    ///     ;
    /// </code>
    /// </summary>
    public Restriction ParseRestriction()
    {
        var comparable = ParseComparable();

        if (TokenIsComparator(_currToken))
        {
            var condition = ParseCondition();
            return new Restriction(comparable, condition);
        }

        if (CurrTokenIs(TokenKind.Whitespace) && TokenIsComparator(PeekNextToken()))
        {
            AdvanceTokens(1);
            var condition = ParseCondition();
            return new Restriction(comparable, condition);
        }

        return new Restriction(comparable, null);

        static bool TokenIsComparator(Token token) => token.Kind.IsComparator();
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
        var prevToken = _prevToken;

        if (CurrTokenIs(TokenKind.String))
            return ParseMemberWithString();

        traversal.AddRange(ParseNameTokens());

        while (CurrTokenIs(TokenKind.Dot))
        {
            traversal.Add(_currToken);
            AdvanceTokens(1);

            if (CurrTokenIs(TokenKind.String))
            {
                PushBackTokens(traversal, prevToken);
                return ParseMemberWithString();
            }

            RequireFieldStart();
            traversal.AddRange(ParseNameTokens());
        }

        var traversalEndsWithLParen = CurrTokenIs(TokenKind.LParen);

        PushBackTokens(traversal, prevToken);

        if (traversalEndsWithLParen)
            return ParseFunction();
        else
            return ParseMember();

        // A path containing a string can only be a member, since a function name can't be quoted.
        Member ParseMemberWithString()
        {
            var member = ParseMember();
            if (CurrTokenIs(TokenKind.LParen))
                throw Error("A function name can't contain a quoted string", _currToken);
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
        var comparator = TryParseComparator();
        if (comparator == null)
            throw Expected("a comparator");

        TryParseToken(TokenKind.Whitespace);

        RequireArgStart("a value");
        var arg = ParseArg();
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
            AdvanceTokens(1);
            RequireFieldStart();
            var field = ParseField();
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
        return ParseFunction(nameList);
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

        RequireArgStart("an argument");
        var argList = ParseArgList();

        if (CurrTokenIs(TokenKind.End))
            throw Error($"Missing ')' to close the arguments of '{NameText(nameList)}'", lParen);
        if (!CurrTokenIs(TokenKind.RParen))
            throw Error($"Expected ',' or ')' after an argument, but found {Describe(_currToken)}", _currToken);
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
            TokenKind.And or TokenKind.Or or TokenKind.Not => throw Error(
                $"'{_currToken.Value}' is a keyword and can't be used as a value. To use it as a value, quote it: \"{_currToken.Value}\"",
                _currToken),
            _ => throw Expected("a value"),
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
            AdvanceTokens(1);
            RequireFieldStart();
            var nextName = ParseName();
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
            AdvanceTokens(1);
            TryParseToken(TokenKind.Whitespace);
            RequireArgStart("an argument");
            var nextArg = ParseArg();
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

        throw Expected("a name");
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
        {
            return new Ast.String(token.Value);
        }
        throw new FilterSyntaxException($"Expected a string, but found a {token.Kind} token", token.Start, token.Length);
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
            throw Expected(kind.ToString());
    }

    /// <summary>
    /// Checks that the current token can start a <c>simple</c> (a restriction or composite), and
    /// throws an error that explains the most likely mistake if it can't.
    /// </summary>
    private void RequireSimpleStart()
    {
        var curr = _currToken;

        if (curr.Kind == TokenKind.LParen)
            return;

        // `=1`, or a second comparator as in `a = 1 = 2`.
        if (curr.Kind.IsComparator())
        {
            if (PrevTokenStartsFilter())
                throw Error($"Expected a field or value before {Describe(curr)}", curr);
            throw Error($"Unexpected {Describe(curr)}. A restriction can only have one comparator", curr);
        }

        // A keyword that isn't the start of a name (as in `AND(x)` or `NOT.x`).
        if (curr.Kind.IsKeyword()
            && PeekNextToken().Kind is TokenKind.Whitespace or TokenKind.End or TokenKind.RParen)
        {
            // `AND a`, `(OR b)`
            if (curr.Kind is TokenKind.And or TokenKind.Or
                && (_prevToken is null || _prevToken.Kind == TokenKind.LParen))
                throw Error($"'{curr.Value}' needs a filter before it", curr);

            // `a AND AND b`, `NOT NOT a`
            if (_prevToken is not null && IsOperator(_prevToken.Kind))
                throw Expected("a filter");

            // `a AND`, `(a OR)`, `NOT`
            throw Expected("a filter", after: curr, found: PeekNextToken());
        }

        if (!CurrTokenStartsComparable())
        {
            if (PrevTokenStartsFilter())
                throw Expected("a filter");
            throw Error($"Unexpected {Describe(curr)}", curr);
        }
    }

    /// <summary>Checks that the current token can start an <c>arg</c>.</summary>
    /// <param name="what">What the arg is called in the error, such as "a value".</param>
    private void RequireArgStart(string what)
    {
        if (!CurrTokenIs(TokenKind.LParen) && !CurrTokenStartsComparable())
            throw Expected(what);
    }

    /// <summary>Checks that the current token can start a field or name after a <c>DOT</c>.</summary>
    private void RequireFieldStart()
    {
        if (!CurrTokenStartsComparable())
            throw Expected("a field name");
    }

    private bool CurrTokenStartsComparable() =>
        _currToken.Kind is TokenKind.Text or TokenKind.String or TokenKind.Minus || CurrTokenIsKeyword();

    /// <summary>
    /// Whether the previous token means a new filter is starting: the start of the input, an
    /// opening parenthesis, or an operator.
    /// </summary>
    private bool PrevTokenStartsFilter() =>
        _prevToken is null || _prevToken.Kind == TokenKind.LParen || IsOperator(_prevToken.Kind);

    /// <summary>AND, OR, NOT, or a MINUS used for negation.</summary>
    private static bool IsOperator(TokenKind kind) =>
        kind is TokenKind.And or TokenKind.Or or TokenKind.Not or TokenKind.Minus;

    /// <summary>
    /// An error of the form "Expected {what} after {previous token}, but found {current token}".
    /// </summary>
    private FilterSyntaxException Expected(string what) => Expected(what, _prevToken, _currToken);

    /// <summary>An error of the form "Expected {what} after {after}, but found {found}".</summary>
    private FilterSyntaxException Expected(string what, Token? after, Token found)
    {
        var afterClause = after is null ? "" : $" after {Describe(after)}";
        var foundClause = found.Kind == TokenKind.End ? "but the filter ended" : $"but found {Describe(found)}";
        return Error($"Expected {what}{afterClause}, {foundClause}", found);
    }

    private static FilterSyntaxException Error(string reason, Token at) =>
        new(reason, at.Start, at.Length);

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
            SetCurrToken(_nextTokens.Dequeue());
            count--;
        }

        while (count > 0)
        {
            SetCurrToken(_lexer.NextToken());
            count--;
        }

        void SetCurrToken(Token token)
        {
            if (_currToken.Kind != TokenKind.Whitespace)
                _prevToken = _currToken;
            _currToken = token;
        }
    }

    /// <summary>
    /// Forces the given tokens to the front of the sequence. The current token and the set of next tokens are sent to the back of the queue.
    /// </summary>
    /// <param name="tokens">The tokens to push back.</param>
    /// <param name="prevToken">
    /// What <see cref="_prevToken"/> was before <paramref name="tokens"/> were first read, so error
    /// messages for the first pushed-back token describe what came before it.
    /// </param>
    private void PushBackTokens(IEnumerable<Token> tokens, Token? prevToken)
    {
        var buffer = new Queue<Token>(tokens);
        buffer.Enqueue(_currToken);
        foreach(var token in _nextTokens)
        {
            buffer.Enqueue(token);
        }
        _nextTokens = buffer;
        AdvanceTokens(1);
        _prevToken = prevToken;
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
