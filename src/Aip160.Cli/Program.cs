using System.Text;
using Aip160.Core;

// Reads a filter from stdin and writes one token per line to stdout:
//   <Kind> "<value>"
// The trailing newline that `echo` and most shells add is dropped so it
// doesn't show up as a Whitespace token.

var input = Console.In.ReadToEnd().TrimEnd('\r', '\n');
var lexer = new Lexer(input);

try
{
    Token token;
    do
    {
        token = lexer.NextToken();
        Console.WriteLine($"{token.Kind,-14} {Quote(token.Value)}");
    } while (token.Kind != TokenKind.End);
}
catch (FilterSyntaxException ex)
{
    Console.Error.WriteLine($"error: {ex.Format(input)}");
    return 1;
}

return 0;

// Wraps a value in double quotes and escapes characters that would otherwise
// be invisible or ambiguous in the output.
static string Quote(string value)
{
    var builder = new StringBuilder(value.Length + 2);
    builder.Append('"');
    foreach (var c in value)
    {
        builder.Append(c switch
        {
            '"' => "\\\"",
            '\\' => "\\\\",
            '\t' => "\\t",
            '\n' => "\\n",
            '\r' => "\\r",
            _ when char.IsControl(c) => $"\\u{(int)c:x4}",
            _ => c.ToString(),
        });
    }
    builder.Append('"');
    return builder.ToString();
}
