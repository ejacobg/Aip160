namespace Aip160.Core.Ast;

public class Function(NameList nameList, ArgList? argList) : IComparable
{
    public NameList NameList { get; } = nameList;
    public ArgList? ArgList { get; } = argList;
}
