namespace Aip160.Core.Tests;

[TestClass]
public sealed class FilterSyntaxExceptionTests
{
    [TestMethod]
    public void Message_EndsWithOneBasedColumn()
    {
        var ex = new FilterSyntaxException("Something went wrong", 3, 1);
        Assert.AreEqual("Something went wrong (column 4)", ex.Message);
        Assert.AreEqual(4, ex.Column);
    }

    [TestMethod]
    public void Format_PutsCaretUnderEndOfInput()
    {
        var ex = new FilterSyntaxException("Expected a value after '=', but the filter ended", 3, 0);
        Assert.AreEqual(
            "Expected a value after '=', but the filter ended (column 4)\n" +
            "  a =\n" +
            "     ^",
            ex.Format("a ="));
    }

    [TestMethod]
    public void Format_UnderlinesWholeToken()
    {
        var ex = new FilterSyntaxException("Unexpected 'AND'", 6, 3);
        Assert.AreEqual(
            "Unexpected 'AND' (column 7)\n" +
            "  a AND AND b\n" +
            "        ^^^",
            ex.Format("a AND AND b"));
    }

    [TestMethod]
    public void Format_ShowsTabsAndNewlinesAsSpaces()
    {
        var ex = new FilterSyntaxException("Unexpected ','", 3, 1);
        Assert.AreEqual(
            "Unexpected ',' (column 4)\n" +
            "  a  ,b\n" +
            "     ^",
            ex.Format("a\t\n,b"));
    }
}
