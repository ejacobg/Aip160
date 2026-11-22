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

        var expression = ParseExpression();

        if (!CurrTokenIs(TokenKind.End))
            throw new Exception($"Expected End, got {_currToken.Kind}");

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

        if (CurrTokenIs(TokenKind.String))
            return ParseMember();

        traversal.AddRange(ParseNameTokens());

        while (CurrTokenIs(TokenKind.Dot))
        {
            traversal.Add(_currToken);
            AdvanceTokens(1);

            if (CurrTokenIs(TokenKind.String))
            {
                PushBackTokens(traversal);
                return ParseMember();
            }

            traversal.AddRange(ParseNameTokens());
        }

        var traversalEndsWithLParen = CurrTokenIs(TokenKind.LParen);

        PushBackTokens(traversal);

        if (traversalEndsWithLParen)
            return ParseFunction();
        else
            return ParseMember();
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
            throw new Exception($"Expected comparator, got {_currToken.Kind}");

        TryParseToken(TokenKind.Whitespace);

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
        ParseToken(TokenKind.LParen);

        TryParseToken(TokenKind.Whitespace);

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
            _ => throw new Exception($"Expected Minus, Text, String, got {_currToken.Kind}")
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

        throw new Exception($"Expected Minus, Text, Not, And, Or, got {_currToken.Kind}");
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
            throw new Exception($"Expected {kind}, got {_currToken.Kind}");
    }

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
