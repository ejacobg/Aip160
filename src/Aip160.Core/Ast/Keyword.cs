namespace Aip160.Core.Ast;

public class Keyword(KeywordKind kind) : IField, IName
{
    public KeywordKind Kind { get; } = kind;
}
