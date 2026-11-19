namespace Aip160.Core.Ast;

public class ArgList
{
    public IReadOnlyList<IArg> Args { get; }

    public ArgList(IArg arg, params IArg[] args)
    {
        var list = new List<IArg> { arg };
        list.AddRange(args);
        Args = list;
    }
}
