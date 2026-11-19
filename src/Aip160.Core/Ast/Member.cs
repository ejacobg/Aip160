namespace Aip160.Core.Ast;

public class Member(IValue value, IEnumerable<IField> fields) : IComparable
{
    public IValue Value { get; } = value;
    public IReadOnlyList<IField> Fields { get; } = [.. fields];
}
