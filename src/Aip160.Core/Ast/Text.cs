namespace Aip160.Core.Ast;

public class Text(string Value) : IValue, IName
{
    public string Value { get; } = Value;
}
