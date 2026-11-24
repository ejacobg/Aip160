namespace Aip160.Core;

/// <summary>
/// Thrown by the <see cref="Parser"/> when a filter isn't valid. A specific error that callers
/// pass through unchanged.
/// </summary>
public class ParserException : FilterSyntaxException
{
    /// <inheritdoc cref="FilterSyntaxException(string, int, int, Exception?)"/>
    public ParserException(string reason, int position, int length, Exception? innerException = null)
        : base(reason, position, length, innerException)
    {
    }

    /// <param name="reason">What went wrong, without the position.</param>
    /// <param name="at">The token where the problem is.</param>
    /// <param name="innerException">The error this one rewords, if any.</param>
    public ParserException(string reason, Token at, Exception? innerException = null)
        : this(reason, at.Start, at.Length, innerException)
    {
    }
}
