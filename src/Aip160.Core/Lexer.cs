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
        Token? token = null;

        switch (CurrentChar)
        {
            case '\0':
                token = new Token(TokenKind.End, "");
                break;

            case char c when char.IsWhiteSpace(c):
                return new Token(TokenKind.Whitespace, ReadWhitespace());

            // Comparators
            case '<':
                if (PeekChar() == '=')
                {
                    ReadChar();
                    token = new Token(TokenKind.LessEquals, "<=");
                }
                else
                {
                    token = new Token(TokenKind.LessThan, "<");
                }
                break;
            case '>':
                if (PeekChar() == '=')
                {
                    ReadChar();
                    token = new Token(TokenKind.GreaterEquals, ">=");
                }
                else
                {
                    token = new Token(TokenKind.GreaterThan, ">");
                }
                break;
            case '!':
                if (PeekChar() == '=')
                {
                    ReadChar();
                    token = new Token(TokenKind.NotEquals, "!=");
                }
                else
                {
                    throw new InvalidOperationException($"Unexpected character: {CurrentChar}");
                }
                break;
            case '=':
                token = new Token(TokenKind.Equals, "=");
                break;
            case ':':
                token = new Token(TokenKind.Has, ":");
                break;


            // Punctuation
            case '-':
                token = new Token(TokenKind.Minus, "-");
                break;
            case '.':
                token = new Token(TokenKind.Dot, ".");
                break;
            case '(':
                token = new Token(TokenKind.LParen, "(");
                break;
            case ')':
                token = new Token(TokenKind.RParen, ")");
                break;
            case ',':
                token = new Token(TokenKind.Comma, ",");
                break;

            // Strings
            case '\'' or '\"':
                return new Token(TokenKind.String, ReadString());

            default:
                var value = ReadText();
                var kind = value switch
                {
                    "AND" => TokenKind.And,
                    "OR" => TokenKind.Or,
                    "NOT" => TokenKind.Not,
                    _ => TokenKind.Text
                };
                return new Token(kind, value);
        }

        ReadChar();
        return token;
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
                throw new InvalidOperationException($"Unterminated string starting at position {start}");
            }

            if (CurrentChar == '\\')
            {
                ReadChar();
                if (Position >= Input.Length)
                {
                    throw new InvalidOperationException($"Unterminated string starting at position {start}");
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
