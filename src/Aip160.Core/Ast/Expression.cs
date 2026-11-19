namespace Aip160.Core.Ast;

public class Expression
{
    public IReadOnlyList<Sequence> Sequences { get; }

    public Expression(Sequence sequence, params Sequence[] sequences)
    {
        var list = new List<Sequence> { sequence };
        list.AddRange(sequences);
        Sequences = list;
    }
}
