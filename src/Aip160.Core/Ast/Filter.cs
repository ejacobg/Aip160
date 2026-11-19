namespace Aip160.Core.Ast;

public class Filter(Expression? expression)
{
    public Expression? Expression { get; } = expression;
}
