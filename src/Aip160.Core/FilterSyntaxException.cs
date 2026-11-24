using System.Text;

namespace Aip160.Core;

/// <summary>
/// Thrown by the <see cref="Lexer"/> or <see cref="Parser"/> when a filter isn't valid.
/// </summary>
/// <remarks>
/// <see cref="Exception.Message"/> is one line ending with the 1-based column, for example
/// <c>Unexpected end of filter after '=', expected a value (column 4)</c>. Use
/// <see cref="Format"/> to also show the input with a caret under the problem.
/// </remarks>
public class FilterSyntaxException : Exception
{
    /// <param name="reason">What went wrong, without the position.</param>
    /// <param name="position">The zero-based offset in the input where the problem is.</param>
    /// <param name="length">How many characters the problem covers. Zero for the end of the input.</param>
    /// <param name="innerException">The error this one rewords, if any.</param>
    public FilterSyntaxException(string reason, int position, int length, Exception? innerException = null)
        : base($"{reason} (column {position + 1})", innerException)
    {
        Reason = reason;
        Position = position;
        Length = length;
    }

    /// <summary>What went wrong, without the position.</summary>
    public string Reason { get; }

    /// <summary>The zero-based offset in the input where the problem is.</summary>
    public int Position { get; }

    /// <summary>How many characters the problem covers. Zero for the end of the input.</summary>
    public int Length { get; }

    /// <summary>The 1-based column where the problem is, as shown in <see cref="Exception.Message"/>.</summary>
    public int Column => Position + 1;

    /// <summary>
    /// Formats the message followed by the input, with carets under the problem:
    /// <code>
    /// Unexpected end of filter after '=', expected a value (column 4)
    ///   a =
    ///      ^
    /// </code>
    /// </summary>
    /// <param name="input">The filter that was being parsed.</param>
    public string Format(string input)
    {
        // Show tabs and newlines as spaces so the caret line stays aligned with the input.
        var shown = new StringBuilder(input.Length);
        foreach (var c in input)
            shown.Append(char.IsWhiteSpace(c) || char.IsControl(c) ? ' ' : c);

        var caret = new string(' ', Position) + new string('^', Math.Max(1, Length));

        return $"{Message}\n  {shown}\n  {caret}";
    }
}
