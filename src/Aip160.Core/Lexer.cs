using System.Text;

namespace Aip160.Core;

public class Lexer
{
    public string Input { get; }
    public int Position { get; private set; }
    public int ReadPosition { get; private set; }
    public char CurrentChar { get; private set; }

    public Lexer(string input)
    {
        Input = input;
        Position = 0;
        ReadPosition = 0;
        CurrentChar = '\0';
        ReadChar();
    }

    public Token NextToken()
    {
        var start = Position;
        Token token;

        switch (CurrentChar)
        {
            case '\0':
                // Don't advance, so every later call returns End at the same position.
                return new Token(TokenKind.End, "", start, 0);

            case char c when char.IsWhiteSpace(c):
            {
                var whitespace = ReadWhitespace();
                return new Token(TokenKind.Whitespace, whitespace, start, Position - start);
            }

            // Comparators
            case '<':
                if (PeekChar() == '=')
                {
                    ReadChar();
                    token = Symbol(TokenKind.LessEquals, "<=");
                }
                else
                {
                    token = Symbol(TokenKind.LessThan, "<");
                }
                break;
            case '>':
                if (PeekChar() == '=')
                {
                    ReadChar();
                    token = Symbol(TokenKind.GreaterEquals, ">=");
                }
                else
                {
                    token = Symbol(TokenKind.GreaterThan, ">");
                }
                break;
            case '!':
                if (PeekChar() == '=')
                {
                    ReadChar();
                    token = Symbol(TokenKind.NotEquals, "!=");
                }
                else
                {
                    throw new FilterSyntaxException("Unexpected '!'. Did you mean '!='?", start, 1);
                }
                break;
            case '=':
                token = Symbol(TokenKind.Equals, "=");
                break;
            case ':':
                token = Symbol(TokenKind.Has, ":");
                break;


            // Punctuation
            case '-':
                token = Symbol(TokenKind.Minus, "-");
                break;
            case '.':
                token = Symbol(TokenKind.Dot, ".");
                break;
            case '(':
                token = Symbol(TokenKind.LParen, "(");
                break;
            case ')':
                token = Symbol(TokenKind.RParen, ")");
                break;
            case ',':
                token = Symbol(TokenKind.Comma, ",");
                break;

            // Strings
            case '\'' or '\"':
            {
                var @string = ReadString();
                return new Token(TokenKind.String, @string, start, Position - start);
            }

            default:
                var value = ReadText();
                var kind = value switch
                {
                    "AND" => TokenKind.And,
                    "OR" => TokenKind.Or,
                    "NOT" => TokenKind.Not,
                    _ => TokenKind.Text
                };
                return new Token(kind, value, start, Position - start);
        }

        ReadChar();
        return token;

        // A comparator or punctuation token. Its length is the length of its symbol.
        Token Symbol(TokenKind kind, string symbol) => new(kind, symbol, start, symbol.Length);
    }

    private void ReadChar()
    {
        if (ReadPosition >= Input.Length)
        {
            CurrentChar = '\0';
        }
        else
        {
            CurrentChar = Input[ReadPosition];
        }
        Position = ReadPosition;
        ReadPosition++;
    }

    private char PeekChar()
    {
        return ReadPosition >= Input.Length ? '\0' : Input[ReadPosition];
    }

    /// <summary>Reads a run of whitespace and returns it as-is.</summary>
    private string ReadWhitespace()
    {
        var start = Position;
        while (char.IsWhiteSpace(CurrentChar))
        {
            ReadChar();
        }
        return Input[start..Position];
    }

    /// <summary>
    /// Reads a single- or double-quoted string and returns its contents without
    /// the surrounding quotes. A backslash escapes the character after it, so
    /// <c>\"</c> gives <c>"</c> and <c>\\</c> gives <c>\</c>.
    /// </summary>
    private string ReadString()
    {
        var start = Position;
        var quote = CurrentChar;
        var builder = new StringBuilder();

        while (true)
        {
            ReadChar();
            if (Position >= Input.Length)
            {
                throw new FilterSyntaxException($"Unterminated string: missing the closing {quote} quote", start, Input.Length - start);
            }

            if (CurrentChar == '\\')
            {
                ReadChar();
                if (Position >= Input.Length)
                {
                    throw new FilterSyntaxException($"Unterminated string: missing the closing {quote} quote", start, Input.Length - start);
                }
                builder.Append(CurrentChar);
            }
            else if (CurrentChar == quote)
            {
                ReadChar();
                return builder.ToString();
            }
            else
            {
                builder.Append(CurrentChar);
            }
        }
    }

    /// <summary>
    /// Reads free-form text up to the next whitespace, dot, quote, comparator or
    /// punctuation character. A <c>-</c> inside text (as in <c>2024-01-01</c>) is
    /// part of the text; only a leading <c>-</c> is a <see cref="TokenKind.Minus"/>.
    /// </summary>
    private string ReadText()
    {
        var start = Position;
        while (IsTextChar(CurrentChar))
        {
            ReadChar();
        }
        return Input[start..Position];
    }

    private static bool IsTextChar(char c) => c switch
    {
        '\0' => false,
        '.' or '(' or ')' or ',' => false,
        '<' or '>' or '=' or '!' or ':' => false,
        '\'' or '"' => false,
        _ => !char.IsWhiteSpace(c),
    };

}
