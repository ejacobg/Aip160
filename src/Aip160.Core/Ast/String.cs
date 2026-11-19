namespace Aip160.Core.Ast;

public class String(string Value) : IValue
{
    public string Value { get; } = Value;
}
