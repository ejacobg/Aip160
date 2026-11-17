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

    private static Token T(TokenKind kind, string value) => new(kind, value);

    private static readonly Token End = T(TokenKind.End, "");
    private static readonly Token Space = T(TokenKind.Whitespace, " ");

    private static void AssertTokens(string input, params Token[] expected)
    {
        var actual = Tokenize(input);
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
        Assert.AreEqual(End, lexer.NextToken());
        Assert.AreEqual(End, lexer.NextToken());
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
        Assert.ThrowsExactly<InvalidOperationException>(() => Tokenize(input));

    [TestMethod]
    public void LoneBang_Throws() =>
        Assert.ThrowsExactly<InvalidOperationException>(() => Tokenize("a ! b"));
}
