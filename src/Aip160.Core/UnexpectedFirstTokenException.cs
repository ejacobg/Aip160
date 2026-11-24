namespace Aip160.Core;

/// <summary>
/// An <see cref="UnexpectedTokenException"/> thrown by a rule before it consumed anything: nothing
/// it accepts starts at <see cref="UnexpectedTokenException.Found"/>. The caller knows more about
/// what was expected there, so it can catch this and reword it.
/// </summary>
public class UnexpectedFirstTokenException : UnexpectedTokenException
{
    public UnexpectedFirstTokenException(string reason, int position, int length, Token found, Exception? innerException = null)
        : base(reason, position, length, found, innerException)
    {
    }

    public UnexpectedFirstTokenException(string reason, Token found, Exception? innerException = null)
        : this(reason, found.Start, found.Length, found, innerException)
    {
    }
}
