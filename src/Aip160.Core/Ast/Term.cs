namespace Aip160.Core.Ast;

public class Term(bool isNegated, ISimple simple)
{
    public bool IsNegated { get; } = isNegated;
    public ISimple Simple { get; } = simple;
}
