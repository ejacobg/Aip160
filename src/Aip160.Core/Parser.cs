using Aip160.Core.Ast;

namespace Aip160.Core;

public class Parser
{
    private readonly Lexer _lexer;
    private Token _currToken;
    private readonly Queue<Token> _nextTokens;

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

        var expression = ParseExpression();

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
    /// </summary>
    public Sequence ParseSequence()
    {
        var factor = ParseFactor();

        var nextFactors = new List<Factor>();
        // `WS AND WS` signifies the end of a sequence; let ParseExpression consume it.
        while (CurrTokenIs(TokenKind.Whitespace) && !NextTokensAre(TokenKind.And, TokenKind.Whitespace))
        {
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
        ParseToken(TokenKind.LParen);
        var expression = ParseExpression();
        ParseToken(TokenKind.RParen);

        return new Composite(expression);
    }

    /// <summary>
    /// <code>
    /// restriction
    ///     : comparable [comparator arg]
    ///     ;
    /// </code>
    /// Spec allows whitespace to exist between the comparable and the comparator, and between the comparator and the arg.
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

        static bool TokenIsComparator(Token token) => token.Kind switch
        {
            TokenKind.LessThan or
            TokenKind.LessEquals or
            TokenKind.GreaterThan or
            TokenKind.GreaterEquals or
            TokenKind.Equals or
            TokenKind.NotEquals or
            TokenKind.Has => true,
            _ => false,
        };
    }

    /// <summary>
    /// <code>
    /// comparable
    ///     : member
    ///     | function
    ///     ;
    /// </code>
    /// </summary>
    public Ast.IComparable ParseComparable()
    {
        var traversal = new List<Token>();

        switch (_currToken.Kind)
        {
            case TokenKind.Text:
            case TokenKind.Not:
            case TokenKind.And:
            case TokenKind.Or:
                traversal.Add(_currToken);
                AdvanceTokens(1);
                break;
            case TokenKind.String:
                return ParseMember();
            default:
                throw new Exception($"Expected Text, Not, And, Or, got {_currToken.Kind}");
        }

        var traversalHasString = false;
        while (CurrTokenIs(TokenKind.Dot))
        {
            var nextToken = PeekNextToken();
            switch (nextToken.Kind)
            {
                case TokenKind.Text:
                case TokenKind.Not:
                case TokenKind.And:
                case TokenKind.Or:
                    break;
                case TokenKind.String:
                    traversalHasString = true;
                    break;
                default:
                    throw new Exception($"Expected Text, Not, And, Or, String, got {nextToken.Kind}");
            }

            traversal.Add(_currToken);
            traversal.Add(nextToken);
            AdvanceTokens(2);
        }

        if (traversalHasString)
        {
            return ParseMember(traversal);
        }

        if (CurrTokenIs(TokenKind.LParen))
        {
            var nameList = ParseNameList(traversal);
            return ParseFunction(nameList);
        }
        else
        {
            return ParseMember(traversal);
        }
    }

    /// <summary>
    /// The <c>[comparator arg]</c> part of:
    /// <code>
    /// restriction
    ///     : comparable [comparator arg]
    ///     ;
    /// </code>
    /// Whitespace is allowed between the comparator and the arg.
    /// <code>
    /// condition
    ///     : comparator arg
    ///     | comparator WS arg
    ///     ;
    /// </code>
    /// </summary>
    public Condition ParseCondition()
    {
        var comparator = TryParseComparator();
        if (comparator == null)
            throw new Exception($"Expected comparator, got {_currToken.Kind}");
        if (CurrTokenIs(TokenKind.Whitespace))
            AdvanceTokens(1);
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
    /// <returns>The comparator, or <see langword="null"/> if the current token isn't one.</returns>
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
            var field = ParseField();
            fields.Add(field);
        }

        return new Member(value, [.. fields]);
    }

    /// <summary>
    /// <code>
    /// member
    ///     : value {DOT field}
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="tokens">The tokens already read by <see cref="ParseComparable"/>.</param>
    public static Member ParseMember(IReadOnlyList<Token> tokens)
    {
        var value = ParseValue(tokens[0]);

        var fields = new List<IField>();
        for (var i = 1; i < tokens.Count; i += 2)
        {
            if (tokens[i].Kind != TokenKind.Dot)
            {
                throw new Exception($"Expected Dot, got {tokens[i].Kind}");
            }
            if (i + 1 >= tokens.Count)
            {
                throw new Exception("Expected field after Dot, but no more tokens");
            }
            var field = ParseField(tokens[i + 1]);
            fields.Add(field);
        }

        return new Member(value, [.. fields]);
    }

    /// <summary>
    /// <code>
    /// function
    ///     : name {DOT name} LPAREN [argList] RPAREN
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="nameList">The already-parsed <c>name {DOT name}</c> part.</param>
    public Function ParseFunction(NameList nameList)
    {
        ParseToken(TokenKind.LParen);

        if (CurrTokenIs(TokenKind.RParen))
        {
            AdvanceTokens(1);
            return new Function(nameList, null);
        }

        var argList = ParseArgList();

        ParseToken(TokenKind.RParen);

        return new Function(nameList, argList);
    }

    /// <summary>
    /// <code>
    /// value
    ///     : TEXT
    ///     | STRING
    ///     ;
    /// </code>
    /// </summary>
    public IValue ParseValue()
    {
        return _currToken.Kind switch
        {
            TokenKind.Text => ParseText(),
            TokenKind.String => ParseString(),
            _ => throw new Exception($"Expected Text or String, got {_currToken.Kind}")
        };
    }

    /// <summary>
    /// <code>
    /// value
    ///     : TEXT
    ///     | STRING
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="token">An already-read token. No tokens are consumed.</param>
    public static IValue ParseValue(Token token)
    {
        return token.Kind switch
        {
            TokenKind.Text => new Text(token.Value),
            TokenKind.String => new Ast.String(token.Value),
            _ => throw new Exception($"Expected Text or String, got {token.Kind}")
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
    /// <code>
    /// field
    ///     : value
    ///     | keyword
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="token">An already-read token. No tokens are consumed.</param>
    public static IField ParseField(Token token)
    {
        var keyword = TryParseKeyword(token);
        if (keyword != null)
        {
            return keyword;
        }

        return ParseValue(token);
    }

    /// <summary>
    /// The <c>name {DOT name}</c> part of:
    /// <code>
    /// function
    ///     : name {DOT name} LPAREN [argList] RPAREN
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="tokens">The tokens already read by <see cref="ParseComparable"/>.</param>
    public static NameList ParseNameList(IReadOnlyList<Token> tokens)
    {
        var name = ParseName(tokens[0]);

        var names = new List<IName>();
        for (var i = 1; i < tokens.Count; i += 2)
        {
            if (tokens[i].Kind != TokenKind.Dot)
            {
                throw new Exception($"Expected Dot, got {tokens[i].Kind}");
            }
            if (i + 1 >= tokens.Count)
            {
                throw new Exception("Expected name after Dot, but no more tokens");
            }
            var nextName = ParseName(tokens[i + 1]);
            names.Add(nextName);
        }

        return new NameList(name, [.. names]);
    }

    /// <summary>
    /// <code>
    /// argList
    ///     : arg { COMMA arg }
    ///     ;
    /// </code>
    /// </summary>
    public ArgList ParseArgList()
    {
        var arg = ParseArg();

        var nextArgs = new List<IArg>();
        while (CurrTokenIs(TokenKind.Comma))
        {
            AdvanceTokens(1);
            var nextArg = ParseArg();
            nextArgs.Add(nextArg);
        }

        return new ArgList(arg, [.. nextArgs]);
    }

    /// <summary>
    /// <code>
    /// name
    ///     : TEXT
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
    ///     : TEXT
    ///     | keyword
    ///     ;
    /// </code>
    /// </summary>
    /// <param name="token">An already-read token. No tokens are consumed.</param>
    public static IName ParseName(Token token)
    {
        var keyword = TryParseKeyword(token);
        if (keyword != null)
        {
            return keyword;
        }
        return ParseText(token);
    }

    /// <summary>
    /// The <c>TEXT</c> terminal: free-form characters without whitespace or <c>.</c> (dot).
    /// </summary>
    public Text ParseText()
    {
        var text = ParseText(_currToken);
        AdvanceTokens(1);
        return text;
    }

    /// <summary>
    /// The <c>TEXT</c> terminal: free-form characters without whitespace or <c>.</c> (dot).
    /// </summary>
    /// <param name="token">An already-read token. No tokens are consumed.</param>
    public static Text ParseText(Token token)
    {
        if (token.Kind == TokenKind.Text)
        {
            return new Text(token.Value);
        }
        throw new Exception($"Expected Text, got {token.Kind}");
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
        throw new Exception($"Expected String, got {token.Kind}");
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

    private void ParseToken(TokenKind kind)
    {
        if (CurrTokenIs(kind))
            AdvanceTokens(1);
        else
            throw new Exception($"Expected {kind}, got {_currToken.Kind}");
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

    private bool NextTokenIs(TokenKind kind)
    {
        return PeekNextToken().Kind == kind;
    }

    private bool NextTokensAre(params TokenKind[] kinds)
    {
        return PeekNextTokens(kinds.Length).Select(t => t.Kind).SequenceEqual(kinds);
    }
}
