namespace Aip160.Core.Ast;

public class Sequence
{
    public IReadOnlyList<Factor> Factors { get; }

    public Sequence(Factor factor, params Factor[] factors)
    {
        var list = new List<Factor> { factor };
        list.AddRange(factors);
        Factors = list;
    }
}
