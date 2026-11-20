using Aip160.Core.Ast;

namespace Aip160.Core;

public class Parser
{
    private readonly Lexer _lexer;
    private Token _currToken;
    private Token _nextToken;

    public Parser(Lexer lexer)
    {
        _lexer = lexer;
        _currToken = _lexer.NextToken();
        _nextToken = _lexer.NextToken();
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
        while (CurrTokenIs(TokenKind.Whitespace))
        {
            ParseTokens(TokenKind.Whitespace, TokenKind.And, TokenKind.Whitespace);
            var nextSequence = ParseSequence();
            nextSequences.Add(nextSequence);
        }

        return new Expression(sequence, [.. nextSequences]);
    }

    public Sequence ParseSequence()
    {
        var factor = ParseFactor();

        var nextFactors = new List<Factor>();
        while (CurrTokenIs(TokenKind.Whitespace))
        {
            AdvanceTokens();
            var nextFactor = ParseFactor();
            nextFactors.Add(nextFactor);
        }

        return new Sequence(factor, [.. nextFactors]);
    }

    public Factor ParseFactor()
    {
        var term = ParseTerm();

        var nextTerms = new List<Term>();
        while (CurrTokenIs(TokenKind.Whitespace))
        {
            ParseTokens(TokenKind.Whitespace, TokenKind.Or, TokenKind.Whitespace);
            var nextTerm = ParseTerm();
            nextTerms.Add(nextTerm);
        }

        return new Factor(term, [.. nextTerms]);
    }

    public Term ParseTerm()
    {
        var isNegated = false;

        if (CurrTokenIs(TokenKind.Not) && NextTokenIs(TokenKind.Whitespace))
        {
            isNegated = true;
            AdvanceTokens();
            AdvanceTokens();
        }
        else if (CurrTokenIs(TokenKind.Minus))
        {
            isNegated = true;
            AdvanceTokens();
        }

        var simple = ParseSimple();

        return new Term(isNegated, simple);
    }

    public ISimple ParseSimple()
    {
        if (CurrTokenIs(TokenKind.LParen))
            return ParseComposite();

        return ParseRestriction();
    }

    public Composite ParseComposite()
    {
        ParseTokens(TokenKind.LParen);
        var expression = ParseExpression();
        ParseTokens(TokenKind.RParen);

        return new Composite(expression);
    }

    public Restriction ParseRestriction()
    {
        var comparable = ParseComparable();

        if (CurrTokenIs(TokenKind.Whitespace))
            AdvanceTokens();

        if (TryParseComparator() is Comparator comparator)
        {
            if (CurrTokenIs(TokenKind.Whitespace))
                AdvanceTokens();
            var arg = ParseArg();

            return new Restriction(comparable, new Condition(comparator, arg));
        }

        return new Restriction(comparable, null);
    }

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
                AdvanceTokens();
                break;
            case TokenKind.String:
                return ParseMember();
            default:
                throw new Exception($"Expected Text, Not, And, Or, got {_currToken.Kind}");
        }

        var traversalHasString = false;
        while (CurrTokenIs(TokenKind.Dot))
        {
            switch (_nextToken.Kind)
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
                    throw new Exception($"Expected Text, Not, And, Or, String, got {_nextToken.Kind}");
            }

            traversal.Add(_currToken);
            traversal.Add(_nextToken);
            AdvanceTokens();
            AdvanceTokens();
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
            throw new Exception($"Expected LParen, got {_currToken.Kind}");
        }
    }

    public Comparator? TryParseComparator()
    {
        var comparator = _currToken.Kind switch
        {
            TokenKind.LessThan => new Comparator(ComparatorKind.LessThan),
            TokenKind.LessEquals => new Comparator(ComparatorKind.LessEquals),
            TokenKind.GreaterThan => new Comparator(ComparatorKind.GreaterThan),
            TokenKind.GreaterEquals => new Comparator(ComparatorKind.GreaterEquals),
            TokenKind.Equals => new Comparator(ComparatorKind.Equals),
            TokenKind.NotEquals => new Comparator(ComparatorKind.NotEquals),
            _ => null
        };

        if (comparator != null)
            AdvanceTokens();

        return comparator;
    }

    public IArg ParseArg()
    {
        if (CurrTokenIs(TokenKind.LParen))
            return ParseComposite();

        return ParseComparable();
    }

    public Member ParseMember()
    {
        var value = ParseValue();

        var fields = new List<IField>();
        while (CurrTokenIs(TokenKind.Dot))
        {
            AdvanceTokens();
            var field = ParseField();
            fields.Add(field);
        }

        return new Member(value, [.. fields]);
    }

    public Member ParseMember(IEnumerable<Token> tokens)
    {
        var value = ParseValue();

        var fields = new List<IField>();
        foreach (var token in tokens)
        {
            if (token.Kind != TokenKind.Dot)
            {
                throw new Exception($"Expected Dot, got {token.Kind}");
            }
            var field = ParseField();
            fields.Add(field);
        }

        return new Member(value, [.. fields]);
    }

    public Function ParseFunction(NameList nameList)
    {
        ParseTokens(TokenKind.LParen);
        var argList = ParseArgList();
        ParseTokens(TokenKind.RParen);

        return new Function(nameList, argList);
    }

    public IValue ParseValue()
    {
        return _currToken.Kind switch
        {
            TokenKind.Text => ParseText(),
            TokenKind.String => ParseString(),
            _ => throw new Exception($"Expected Text or String, got {_currToken.Kind}")
        };
    }

    public IField ParseField()
    {
        var keyword = TryParseKeyword();
        if (keyword != null)
        {
            return keyword;
        }

        return ParseValue();
    }

    public NameList ParseNameList(IEnumerable<Token> tokens)
    {
        var name = ParseName();

        var names = new List<IName>();
        foreach (var token in tokens)
        {
            if (token.Kind != TokenKind.Dot)
            {
                throw new Exception($"Expected Dot, got {token.Kind}");
            }
            var nextName = ParseName();
            names.Add(nextName);
        }

        return new NameList(name, [.. names]);
    }

    public ArgList ParseArgList()
    {
        var arg = ParseArg();

        var nextArgs = new List<IArg>();
        while (CurrTokenIs(TokenKind.Comma))
        {
            AdvanceTokens();
            var nextArg = ParseArg();
            nextArgs.Add(nextArg);
        }

        return new ArgList(arg, [.. nextArgs]);
    }

    public IName ParseName()
    {
        var keyword = TryParseKeyword();
        if (keyword != null)
        {
            return keyword;
        }

        return ParseText();
    }

    public Text ParseText()
    {
        if (CurrTokenIs(TokenKind.Text))
        {
            AdvanceTokens();
            return new Text(_currToken.Value);
        }

        throw new Exception($"Expected Text, got {_currToken.Kind}");
    }

    public Ast.String ParseString()
    {
        if (CurrTokenIs(TokenKind.String))
        {
            AdvanceTokens();
            return new Ast.String(_currToken.Value);
        }
        throw new Exception($"Expected String, got {_currToken.Kind}");
    }

    public Keyword? TryParseKeyword()
    {
        KeywordKind? kind = _currToken.Kind switch
        {
            TokenKind.Not => KeywordKind.Not,
            TokenKind.And => KeywordKind.And,
            TokenKind.Or => KeywordKind.Or,
            _ => null
        };

        if (kind == null)
            return null;

        AdvanceTokens();
        return new Keyword(kind.Value);
    }

    public void ParseTokens(params TokenKind[] kinds)
    {
        foreach (var kind in kinds)
        {
            if (CurrTokenIs(kind))
                AdvanceTokens();
            else
                throw new Exception($"Expected {kind}, got {_currToken.Kind}");
        }
    }

    private bool CurrTokenIs(TokenKind kind)
    {
        return _currToken.Kind == kind;
    }

    private bool NextTokenIs(TokenKind kind)
    {
        return _nextToken.Kind == kind;
    }

    private void AdvanceTokens()
    {
        _currToken = _nextToken;
        _nextToken = _lexer.NextToken();
    }
}
