namespace Aip160.Core;

/// <summary>
/// An "unexpected token Y, expected X" error, where <see cref="Found"/> is Y.
/// </summary>
public class UnexpectedTokenException : ParserException
{
    /// <summary>The token that was found instead of what was expected.</summary>
    public Token Found { get; }

    public UnexpectedTokenException(string reason, int position, int length, Token found, Exception? innerException = null)
        : base(reason, position, length, innerException)
    {
        Found = found;
    }

    public UnexpectedTokenException(string reason, Token found, Exception? innerException = null)
        : this(reason, found.Start, found.Length, found, innerException)
    {
    }
}
