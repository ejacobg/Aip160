namespace Aip160.Core.Ast;

public class Composite(Expression expression) : ISimple, IArg
{
    public Expression Expression { get; } = expression;
}
