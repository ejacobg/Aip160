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

        static bool TokenIsComparator(Token token) => token.Kind.IsComparator();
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
            case TokenKind.Minus:
                traversal.AddRange(ParseMinusRun());
                break;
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
                throw new Exception($"Expected Minus, Text, Not, And, Or, String, got {_currToken.Kind}");
        }

        var traversalHasString = false;
        while (CurrTokenIs(TokenKind.Dot))
        {
            var nextToken = PeekNextToken();

            if (nextToken.Kind == TokenKind.Minus)
            {
                traversal.AddRange(ParseMinusRun());

                if (CurrTokenIs(TokenKind.Text) || CurrTokenIsKeyword())
                {
                    traversal.Add(_currToken);
                    AdvanceTokens(1);
                }
                continue;
            }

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

        var traversalEndsWithLParen = CurrTokenIs(TokenKind.LParen);

        PushBackTokens(traversal);

        if (traversalHasString)
            return ParseMember();

        if (traversalEndsWithLParen)
            return ParseFunction();
        else
            return ParseMember();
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
    public static Member ParseMember(IReadOnlyList<Token> tokens, out int readCount)
    {
        var value = ParseValue(tokens, out readCount);

        var fields = new List<IField>();
        for (var i = readCount; i < tokens.Count;)
        {
            if (tokens[i].Kind != TokenKind.Dot)
            {
                throw new Exception($"Expected Dot, got {tokens[i].Kind}");
            }
            if (i + 1 >= tokens.Count)
            {
                throw new Exception("Expected field after Dot, but no more tokens");
            }
            var field = ParseField(tokens.Skip(i + 1), out var fieldReadCount);
            fields.Add(field);
            i = i + 1 + fieldReadCount;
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
    public Function ParseFunction()
    {
        var nameList = ParseNameList();
        return ParseFunction(nameList);
    }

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
            TokenKind.Minus => ParseText(),
            TokenKind.Text => ParseText(),
            TokenKind.String => ParseString(),
            _ => throw new Exception($"Expected Minus, Text, String, got {_currToken.Kind}")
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
    public static IValue ParseValue(IEnumerable<Token> tokens, out int readCount)
    {
        if (!tokens.Any())
        {
            throw new ArgumentException("Tokens collection is empty", nameof(tokens));
        }
        
        var token = tokens.First();

        switch (token.Kind)
        {
            case TokenKind.Minus:
                return ParseText(tokens, out readCount);
            case TokenKind.Text:
                readCount = 1;
                return new Text(token.Value);
            case TokenKind.String:
                readCount = 1;
                return new Ast.String(token.Value);
            default:
                throw new Exception($"Expected Minus, Text, String, got {token.Kind}");
        }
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
    public static IField ParseField(IEnumerable<Token> tokens, out int readCount)
    {
        if (!tokens.Any())
        {
            throw new ArgumentException("Tokens collection is empty", nameof(tokens));
        }

        var keyword = TryParseKeyword(tokens.First());
        if (keyword != null)
        {
            readCount = 1;
            return keyword;
        }

        return ParseValue(tokens, out readCount);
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

    public static NameList ParseNameList(IReadOnlyList<Token> tokens, out int readCount)
    {
        var name = ParseName(tokens, out readCount);

        var names = new List<IName>();
        for (var i = readCount; i < tokens.Count;)
        {
            if (tokens[i].Kind != TokenKind.Dot)
            {
                throw new Exception($"Expected Dot, got {tokens[i].Kind}");
            }
            if (i + 1 >= tokens.Count)
            {
                throw new Exception("Expected name after Dot, but no more tokens");
            }
            var nextName = ParseName(tokens.Skip(i + 1), out var nextReadCount);
            names.Add(nextName);

            // 1 DOT token + N name tokens
            readCount += 1 + nextReadCount;
            i += 1 + nextReadCount;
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
    /// <param name="token">An already-read token. No tokens are consumed.</param>
    public IName ParseName()
    {
        var keyword = TryParseKeyword();
        if (keyword != null)
        {
            return keyword;
        }

        return ParseText();
    }

    public static IName ParseName(IEnumerable<Token> tokens, out int readCount)
    {
        if (!tokens.Any())
        {
            throw new ArgumentException("Tokens collection is empty", nameof(tokens));
        }

        var token = tokens.First();

        var keyword = TryParseKeyword(token);
        if (keyword != null)
        {
            readCount = 1;
            return keyword;
        }

        switch (token.Kind)
        {
            case TokenKind.Minus:
                return ParseText(tokens, out readCount);
            case TokenKind.Text:
                readCount = 1;
                return new Text(token.Value);
            default:
                throw new Exception($"Expected Minus, Text, got {token.Kind}");
        }
    }

    /// <summary>
    /// The <c>TEXT</c> terminal: free-form characters without whitespace or <c>.</c> (dot).
    /// </summary>
    public Text ParseText()
    {
        var minusRun = ParseMinusRun();
        if (minusRun.Count != 0)
        {
            if (CurrTokenIs(TokenKind.Text) || CurrTokenIsKeyword())
            {
                minusRun.Add(_currToken);
                AdvanceTokens(1);
            }

            return new Text(JoinTokenValues(minusRun));
        }

        if (CurrTokenIs(TokenKind.Text))
        {
            var text = new Text(_currToken.Value);
            AdvanceTokens(1);
            return text;

        }

        throw new Exception($"Expected Minus, Text, got {_currToken.Kind}");
    }

    public static Text ParseText(IEnumerable<Token> tokens, out int readCount)
    {
        if (!tokens.Any())
        {
            throw new ArgumentException("Tokens collection is empty", nameof(tokens));
        }

        var minusRun = ParseMinusRun(tokens, out readCount);

        var nextToken = tokens.Skip(readCount).FirstOrDefault();
        if (nextToken == null)
        {
            return new Text(JoinTokenValues(minusRun));
        }

        if (nextToken.Kind == TokenKind.Text || nextToken.Kind.IsKeyword())
        {
            readCount++;
            return new Text(JoinTokenValues(minusRun.Append(nextToken)));
        }

        throw new Exception($"Expected Minus, Text, got {nextToken.Kind}");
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

    public static List<Token> ParseMinusRun(IEnumerable<Token> tokens, out int readCount)
    {
        var minusRun = new List<Token>();
        readCount = 0;
        foreach (var token in tokens)
        {
            if (token.Kind == TokenKind.Minus)
            {
                minusRun.Add(token);
                readCount++;
            }
            else
            {
                break;
            }
        }
        return minusRun;
    }

    private static string JoinTokenValues(IEnumerable<Token> tokens)
    {
        return string.Join("", tokens.Select(t => t.Value));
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
