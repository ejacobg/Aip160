namespace Aip160.Core.Ast;

public class Restriction(IComparable comparable, Condition? condition) : ISimple
{
    public IComparable Comparable { get; } = comparable;
    public Condition? Condition { get; } = condition;
}
