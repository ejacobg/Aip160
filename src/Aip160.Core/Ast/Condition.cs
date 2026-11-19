namespace Aip160.Core.Ast;

public class Condition(Comparator comparator, IArg arg)
{
    public Comparator Comparator { get; } = comparator;
    public IArg Arg { get; } = arg;
}
