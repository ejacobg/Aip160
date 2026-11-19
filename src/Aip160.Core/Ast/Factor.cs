namespace Aip160.Core.Ast;

public class Factor
{
    public IReadOnlyList<Term> Terms { get; }

    public Factor(Term term, params Term[] terms)
    {
        var list = new List<Term> { term };
        list.AddRange(terms);
        Terms = list;
    }
}
