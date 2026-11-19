namespace Aip160.Core.Ast;

public class Comparator(ComparatorKind kind)
{
    public ComparatorKind Kind { get; } = kind;
}
