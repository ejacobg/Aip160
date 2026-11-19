namespace Aip160.Core.Ast;

public class NameList
{
    public IReadOnlyList<IName> Args { get; }

    public NameList(IName arg, params IName[] args)
    {
        var list = new List<IName> { arg };
        list.AddRange(args);
        Args = list;
    }
}
