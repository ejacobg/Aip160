namespace Aip160.Core;

/// <summary>
/// The kinds of tokens produced when tokenizing an AIP-160 filter (see docs/ebnf-grammar.txt).
/// </summary>
public enum TokenKind
{
    // Whitespace

    /// <summary>One or more whitespace characters (grammar: <c>WS</c>).</summary>
    Whitespace,

    // Comparators

    /// <summary><c>&lt;=</c></summary>
    LessEquals,

    /// <summary><c>&lt;</c></summary>
    LessThan,

    /// <summary><c>&gt;=</c></summary>
    GreaterEquals,

    /// <summary><c>&gt;</c></summary>
    GreaterThan,

    /// <summary><c>!=</c></summary>
    NotEquals,

    /// <summary><c>=</c></summary>
    Equals,

    /// <summary><c>:</c></summary>
    Has,

    // Punctuation

    /// <summary><c>-</c></summary>
    Minus,

    /// <summary><c>.</c></summary>
    Dot,

    /// <summary><c>(</c></summary>
    LParen,

    /// <summary><c>)</c></summary>
    RParen,

    /// <summary><c>,</c></summary>
    Comma,

    // Literals

    /// <summary>Free-form characters without whitespace or <c>.</c> (dot).</summary>
    Text,

    /// <summary>A single- or double-quoted string.</summary>
    String,

    // Keywords (case-sensitive)

    /// <summary><c>AND</c></summary>
    And,

    /// <summary><c>OR</c></summary>
    Or,

    /// <summary><c>NOT</c></summary>
    Not,

    // Control

    /// <summary>End of input.</summary>
    End,
}

public static class TokenKindExtensions
{
    public static bool IsComparator(this TokenKind kind) => kind is
        TokenKind.LessEquals or
        TokenKind.LessThan or
        TokenKind.GreaterEquals or
        TokenKind.GreaterThan or
        TokenKind.NotEquals or
        TokenKind.Equals or
        TokenKind.Has;

    public static bool IsKeyword(this TokenKind kind) => kind is
        TokenKind.And or
        TokenKind.Or or
        TokenKind.Not;
}
