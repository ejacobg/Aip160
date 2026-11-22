namespace Aip160.Core;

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
