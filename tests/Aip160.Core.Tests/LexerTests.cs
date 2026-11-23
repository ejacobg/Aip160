namespace Aip160.Core.Tests;

[TestClass]
public sealed class LexerTests
{
    private static Token[] Tokenize(string input)
    {
        var lexer = new Lexer(input);
        var tokens = new List<Token>();
        Token token;
        do
        {
            token = lexer.NextToken();
            tokens.Add(token);
        } while (token.Kind != TokenKind.End);
        return [.. tokens];
    }

    // Most tests only check kinds and values; the Positions tests check Start and Length.
    private static (TokenKind Kind, string Value) T(TokenKind kind, string value) => (kind, value);

    private static readonly (TokenKind, string) End = T(TokenKind.End, "");
    private static readonly (TokenKind, string) Space = T(TokenKind.Whitespace, " ");

    private static void AssertTokens(string input, params (TokenKind Kind, string Value)[] expected)
    {
        var actual = Tokenize(input).Select(t => (t.Kind, t.Value)).ToArray();
        CollectionAssert.AreEqual(expected, actual,
            $"Got: {string.Join(", ", actual.Select(t => $"{t.Kind}({t.Value})"))}");
    }

    [TestMethod]
    public void EmptyInput_ReturnsEnd() => AssertTokens("", End);

    [TestMethod]
    public void End_IsReturnedRepeatedly()
    {
        var lexer = new Lexer("a");
        lexer.NextToken();
        Assert.AreEqual(new Token(TokenKind.End, "", 1, 0), lexer.NextToken());
        Assert.AreEqual(new Token(TokenKind.End, "", 1, 0), lexer.NextToken());
    }

    [TestMethod]
    public void Positions_CoverTheSourceText()
    {
        // 0         1
        // 0123456789012345
        // a.b  <= 'x\'y' -1
        var tokens = Tokenize("a.b  <= 'x\\'y' -1");

        var expected = new[]
        {
            new Token(TokenKind.Text, "a", 0, 1),
            new Token(TokenKind.Dot, ".", 1, 1),
            new Token(TokenKind.Text, "b", 2, 1),
            new Token(TokenKind.Whitespace, "  ", 3, 2),
            new Token(TokenKind.LessEquals, "<=", 5, 2),
            new Token(TokenKind.Whitespace, " ", 7, 1),
            // The value drops the quotes and backslash, but the length covers the source text.
            new Token(TokenKind.String, "x'y", 8, 6),
            new Token(TokenKind.Whitespace, " ", 14, 1),
            new Token(TokenKind.Minus, "-", 15, 1),
            new Token(TokenKind.Text, "1", 16, 1),
            new Token(TokenKind.End, "", 17, 0),
        };
        CollectionAssert.AreEqual(expected, tokens);
    }

    [TestMethod]
    public void Whitespace_RunIsOneToken() =>
        AssertTokens("a \t b",
            T(TokenKind.Text, "a"), T(TokenKind.Whitespace, " \t "), T(TokenKind.Text, "b"), End);

    [TestMethod]
    [DataRow("<=", TokenKind.LessEquals)]
    [DataRow("<", TokenKind.LessThan)]
    [DataRow(">=", TokenKind.GreaterEquals)]
    [DataRow(">", TokenKind.GreaterThan)]
    [DataRow("!=", TokenKind.NotEquals)]
    [DataRow("=", TokenKind.Equals)]
    [DataRow(":", TokenKind.Has)]
    public void Comparator_BetweenTextWithoutWhitespace(string op, TokenKind kind) =>
        AssertTokens($"a{op}1", T(TokenKind.Text, "a"), T(kind, op), T(TokenKind.Text, "1"), End);

    [TestMethod]
    public void Keywords_AreRecognized() =>
        AssertTokens("a AND b OR NOT c",
            T(TokenKind.Text, "a"), Space, T(TokenKind.And, "AND"), Space,
            T(TokenKind.Text, "b"), Space, T(TokenKind.Or, "OR"), Space,
            T(TokenKind.Not, "NOT"), Space, T(TokenKind.Text, "c"), End);

    [TestMethod]
    [DataRow("and")]
    [DataRow("Or")]
    [DataRow("ANDROID")]
    [DataRow("NOTE")]
    public void KeywordLookalikes_AreText(string input) =>
        AssertTokens(input, T(TokenKind.Text, input), End);

    [TestMethod]
    public void Member_IsSplitOnDots() =>
        AssertTokens("expr.type_map.1.type",
            T(TokenKind.Text, "expr"), T(TokenKind.Dot, "."), T(TokenKind.Text, "type_map"),
            T(TokenKind.Dot, "."), T(TokenKind.Text, "1"), T(TokenKind.Dot, "."),
            T(TokenKind.Text, "type"), End);

    [TestMethod]
    public void Function_WithArguments() =>
        AssertTokens("regex(m.key, '^.*prod.*$')",
            T(TokenKind.Text, "regex"), T(TokenKind.LParen, "("), T(TokenKind.Text, "m"),
            T(TokenKind.Dot, "."), T(TokenKind.Text, "key"), T(TokenKind.Comma, ","), Space,
            T(TokenKind.String, "^.*prod.*$"), T(TokenKind.RParen, ")"), End);

    [TestMethod]
    public void LeadingMinus_IsMinus() =>
        AssertTokens("-file:\".java\"",
            T(TokenKind.Minus, "-"), T(TokenKind.Text, "file"), T(TokenKind.Has, ":"),
            T(TokenKind.String, ".java"), End);

    [TestMethod]
    public void NegativeNumber_IsMinusThenText() =>
        AssertTokens("-30", T(TokenKind.Minus, "-"), T(TokenKind.Text, "30"), End);

    [TestMethod]
    public void InnerMinus_StaysInText() =>
        AssertTokens("2024-01-01", T(TokenKind.Text, "2024-01-01"), End);

    [TestMethod]
    public void DecimalNumber_IsSplitOnDot() =>
        AssertTokens("2.5>=2.4",
            T(TokenKind.Text, "2"), T(TokenKind.Dot, "."), T(TokenKind.Text, "5"),
            T(TokenKind.GreaterEquals, ">="),
            T(TokenKind.Text, "2"), T(TokenKind.Dot, "."), T(TokenKind.Text, "4"), End);

    [TestMethod]
    [DataRow("'hello'", "hello")]
    [DataRow("\"hello\"", "hello")]
    [DataRow("''", "")]
    [DataRow("'a b.c(d)'", "a b.c(d)")]
    [DataRow("\"it's\"", "it's")]
    [DataRow("'say \\'hi\\''", "say 'hi'")]
    [DataRow("'back\\\\slash'", "back\\slash")]
    [DataRow("'*.java'", "*.java")]
    public void String_ContentsAreUnquotedAndUnescaped(string input, string expected) =>
        AssertTokens(input, T(TokenKind.String, expected), End);

    [TestMethod]
    public void String_FollowedByMoreTokens() =>
        AssertTokens("msg != 'hello'",
            T(TokenKind.Text, "msg"), Space, T(TokenKind.NotEquals, "!="), Space,
            T(TokenKind.String, "hello"), End);

    [TestMethod]
    [DataRow("'abc")]
    [DataRow("\"abc'")]
    [DataRow("'abc\\'")]
    [DataRow("'")]
    public void UnterminatedString_Throws(string input) =>
        Assert.ThrowsExactly<FilterSyntaxException>(() => Tokenize(input));

    [TestMethod]
    public void UnterminatedString_ErrorCoversRestOfInput()
    {
        var ex = Assert.ThrowsExactly<FilterSyntaxException>(() => Tokenize("a = 'abc"));
        Assert.AreEqual(4, ex.Position);
        Assert.AreEqual(4, ex.Length);
        StringAssert.Contains(ex.Reason, "Unterminated string");
    }

    [TestMethod]
    public void LoneBang_Throws()
    {
        var ex = Assert.ThrowsExactly<FilterSyntaxException>(() => Tokenize("a ! b"));
        Assert.AreEqual(2, ex.Position);
        StringAssert.Contains(ex.Reason, "Did you mean '!='?");
    }
}
