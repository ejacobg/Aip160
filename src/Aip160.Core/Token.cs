namespace Aip160.Core;

/// <param name="Kind">The kind of token.</param>
/// <param name="Value">
/// The token's value. For a <see cref="TokenKind.String"/> this is the contents without the quotes
/// or escaping backslashes, so it can be shorter than the source text.
/// </param>
/// <param name="Start">The zero-based offset in the input where the token starts.</param>
/// <param name="Length">
/// How many characters of the input the token covers. Zero for <see cref="TokenKind.End"/>.
/// </param>
public record Token(
    TokenKind Kind,
    string Value,
    int Start,
    int Length
);
