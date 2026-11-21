using Aip160.Core.Ast;

namespace Aip160.Core.Tests;

/// <summary>
/// Renders a parsed filter as a compact S-expression so tests can compare whole trees as strings.
/// </summary>
/// <remarks>
/// A list node with a single child (expression, sequence, factor) renders as just that child,
/// since the grammar always wraps one level in the next. Examples:
/// <list type="bullet">
/// <item><c>a b AND c</c> → <c>(and (seq a b) c)</c></item>
/// <item><c>NOT (a OR b)</c> → <c>(not (group (or a b)))</c></item>
/// <item><c>msg != 'hi'</c> → <c>(!= msg "hi")</c></item>
/// <item><c>f(a.b, 1)</c> → <c>f(a.b, 1)</c></item>
/// </list>
/// Text renders bare, strings in double quotes, keywords in capitals.
/// </remarks>
internal static class AstPrinter
{
    public static string Print(Filter filter) =>
        filter.Expression is null ? "" : PrintExpression(filter.Expression);

    private static string PrintExpression(Expression expression) =>
        PrintList("and", expression.Sequences.Select(PrintSequence));

    private static string PrintSequence(Sequence sequence) =>
        PrintList("seq", sequence.Factors.Select(PrintFactor));

    private static string PrintFactor(Factor factor) =>
        PrintList("or", factor.Terms.Select(PrintTerm));

    private static string PrintTerm(Term term) =>
        term.IsNegated ? $"(not {PrintSimple(term.Simple)})" : PrintSimple(term.Simple);

    private static string PrintSimple(ISimple simple) => simple switch
    {
        Composite composite => PrintComposite(composite),
        Restriction restriction => PrintRestriction(restriction),
        _ => throw Unexpected(simple),
    };

    private static string PrintComposite(Composite composite) =>
        $"(group {PrintExpression(composite.Expression)})";

    private static string PrintRestriction(Restriction restriction)
    {
        var comparable = PrintArg(restriction.Comparable);
        if (restriction.Condition is not { } condition)
            return comparable;

        return $"({PrintComparator(condition.Comparator.Kind)} {comparable} {PrintArg(condition.Arg)})";
    }

    private static string PrintArg(IArg arg) => arg switch
    {
        Composite composite => PrintComposite(composite),
        Member member => PrintMember(member),
        Function function => PrintFunction(function),
        _ => throw Unexpected(arg),
    };

    private static string PrintMember(Member member) =>
        string.Join(".", member.Fields.Select(PrintAtom).Prepend(PrintAtom(member.Value)));

    private static string PrintFunction(Function function)
    {
        var name = string.Join(".", function.NameList.Args.Select(PrintAtom));
        var args = function.ArgList is null
            ? ""
            : string.Join(", ", function.ArgList.Args.Select(PrintArg));
        return $"{name}({args})";
    }

    private static string PrintAtom(object atom) => atom switch
    {
        Text text => text.Value,
        Ast.String @string => $"\"{@string.Value}\"",
        Keyword keyword => keyword.Kind.ToString().ToUpperInvariant(),
        _ => throw Unexpected(atom),
    };

    private static string PrintComparator(ComparatorKind kind) => kind switch
    {
        ComparatorKind.LessEquals => "<=",
        ComparatorKind.LessThan => "<",
        ComparatorKind.GreaterEquals => ">=",
        ComparatorKind.GreaterThan => ">",
        ComparatorKind.NotEquals => "!=",
        ComparatorKind.Equals => "=",
        ComparatorKind.Has => ":",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string PrintList(string head, IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count == 1 ? list[0] : $"({head} {string.Join(" ", list)})";
    }

    private static InvalidOperationException Unexpected(object? node) =>
        new($"Unexpected AST node: {node?.GetType().Name ?? "null"}");
}
