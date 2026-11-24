using Aip160.Core.Ast;

namespace Aip160.Core.Tests;

/// <summary>
/// Parser tests. Trees are compared through <see cref="AstPrinter"/>, which renders them as
/// S-expressions; see its remarks for the format.
/// </summary>
[TestClass]
public sealed class ParserTests
{
    // For tests that guard against the parser looping forever. Those tests are also marked
    // [DoNotParallelize]: a timed test runs on a thread-pool thread, and alongside the parallel
    // test workers it can wait seconds for one, which made a 2-second limit flaky.
    private const int HangTimeoutMs = 10_000;

    private static Filter Parse(string input) => new Parser(new Lexer(input)).ParseFilter();

    private static void AssertParses(string input, string expected) =>
        Assert.AreEqual(expected, AstPrinter.Print(Parse(input)), $"Input: {input}");

    // Empty filter

    [TestMethod]
    public void EmptyInput_HasNoExpression() =>
        Assert.IsNull(Parse("").Expression);

    // Restrictions

    [TestMethod]
    [DataRow("a")]
    [DataRow("prod")]
    [DataRow("30")]
    public void GlobalRestriction_IsBareComparable(string input) =>
        AssertParses(input, input);

    [TestMethod]
    [DataRow("<=")]
    [DataRow("<")]
    [DataRow(">=")]
    [DataRow(">")]
    [DataRow("!=")]
    [DataRow("=")]
    [DataRow(":")]
    public void Restriction_EachComparator(string op) =>
        AssertParses($"a {op} 1", $"({op} a 1)");

    [TestMethod]
    [DataRow("a=1")]
    [DataRow("a =1")]
    [DataRow("a= 1")]
    [DataRow("a = 1")]
    public void Restriction_WhitespaceAroundComparatorIsOptional(string input) =>
        AssertParses(input, "(= a 1)");

    [TestMethod]
    public void Restriction_StringArg() =>
        AssertParses("msg != 'hello'", "(!= msg \"hello\")");

    [TestMethod]
    public void Restriction_HasWithWildcard() =>
        AssertParses("a:*", "(: a *)");

    [TestMethod]
    public void Restriction_NegativeNumberArg() =>
        AssertParses("a > -1", "(> a -1)");

    [TestMethod]
    public void Restriction_FunctionArg() =>
        AssertParses("a = f(x)", "(= a f(x))");

    [TestMethod]
    public void Restriction_CompositeArg() =>
        AssertParses("a = (b OR c)", "(= a (group (or b c)))");

    [TestMethod]
    public void Restriction_BuildsExpectedNodeTypes()
    {
        var filter = Parse("a.b = 'x'");

        var term = filter.Expression!.Sequences.Single().Factors.Single().Terms.Single();
        Assert.IsFalse(term.IsNegated);

        var restriction = (Restriction)term.Simple;
        var member = (Member)restriction.Comparable;
        Assert.AreEqual("a", ((Text)member.Value).Value);
        Assert.AreEqual("b", ((Text)member.Fields.Single()).Value);

        var condition = restriction.Condition!;
        Assert.AreEqual(ComparatorKind.Equals, condition.Comparator.Kind);
        var arg = (Member)condition.Arg;
        Assert.AreEqual("x", ((Ast.String)arg.Value).Value);
        Assert.AreEqual(0, arg.Fields.Count);
    }

    // Members

    [TestMethod]
    [DataRow("a.b")]
    [DataRow("expr.type_map.1.type")]
    [DataRow("2.5")]
    public void Member_TextPath(string input) =>
        AssertParses(input, input);

    [TestMethod]
    public void Member_StringFields() =>
        AssertParses("a.'b c'.d", "a.\"b c\".d");

    [TestMethod]
    public void Member_StringValue() =>
        AssertParses("'a'.b = 1", "(= \"a\".b 1)");

    [TestMethod]
    public void Member_KeywordFields() =>
        AssertParses("a.AND.OR.NOT", "a.AND.OR.NOT");

    // Functions

    [TestMethod]
    public void Function_NoArgs() =>
        AssertParses("f()", "f()");

    [TestMethod]
    public void Function_OneArg() =>
        AssertParses("f(x)", "f(x)");

    [TestMethod]
    public void Function_QualifiedName() =>
        AssertParses("math.mem('30mb')", "math.mem(\"30mb\")");

    [TestMethod]
    public void Function_KeywordName() =>
        AssertParses("NOT(x)", "NOT(x)");

    [TestMethod]
    public void Function_MultipleArgs() =>
        AssertParses("f(a.b,'c',g(d))", "f(a.b, \"c\", g(d))");

    [TestMethod]
    [DataRow("f( )", "f()")]
    [DataRow("f( a)", "f(a)")]
    [DataRow("f(a )", "f(a)")]
    [DataRow("f( a )", "f(a)")]
    [DataRow("f(x, y)", "f(x, y)")]
    [DataRow("f(a , b)", "f(a, b)")]
    [DataRow("f(a ,b)", "f(a, b)")]
    [DataRow("f( a , b )", "f(a, b)")]
    [DataRow("f(  a  ,  b  )", "f(a, b)")]
    [DataRow("f(\n a,\tb\n)", "f(a, b)")]
    [DataRow("f( (a OR b) , c )", "f((group (or a b)), c)")]
    [DataRow("f( g( x ) , 'y' )", "f(g(x), \"y\")")]
    [DataRow("f( -1 )", "f(-1)")]
    [DataRow("a = f( x ) AND b", "(and (= a f(x)) b)")]
    public void Function_OptionalWhitespaceAroundArgs(string input, string expected) =>
        AssertParses(input, expected);

    [TestMethod]
    public void Function_WhitespaceBeforeLParen_IsSequenceNotCall() =>
        AssertParses("f (a)", "(seq f (group a))");

    [TestMethod]
    public void Function_CompositeArg() =>
        AssertParses("f((a OR b))", "f((group (or a b)))");

    [TestMethod]
    public void Function_ComparedToValue() =>
        AssertParses("a.b.c(x) = 1", "(= a.b.c(x) 1)");

    // Negation

    [TestMethod]
    public void Not_NegatesTerm() =>
        AssertParses("NOT a", "(not a)");

    [TestMethod]
    public void Minus_NegatesTerm() =>
        AssertParses("-a", "(not a)");

    [TestMethod]
    public void Not_NegatesRestriction() =>
        AssertParses("NOT a = 1", "(not (= a 1))");

    [TestMethod]
    public void Not_NegatesComposite() =>
        AssertParses("NOT (a OR b)", "(not (group (or a b)))");

    [TestMethod]
    public void Not_BindsTighterThanOr() =>
        AssertParses("NOT a OR b", "(or (not a) b)");

    // Leading minus in text
    //
    // TEXT may contain `-`, but the lexer splits a leading one off as MINUS. Outside the start of a
    // term, the parser joins the run back into one text value: MINUS {MINUS} [TEXT | keyword].
    // The timeout turns a parser loop that never ends into a failure instead of a stuck run.

    [TestMethod]
    [Timeout(HangTimeoutMs)]
    [DoNotParallelize]
    [DataRow("a > -2.5", "(> a -2.5)")]
    [DataRow("a = ---1", "(= a ---1)")]
    [DataRow("a = -NOT", "(= a -NOT)")]
    [DataRow("a = -AND b", "(seq (= a -AND) b)")]
    [DataRow("a = -", "(= a -)")]
    [DataRow("x = -.b", "(= x -.b)")]
    [DataRow("f(-1)", "f(-1)")]
    public void LeadingMinus_InValue(string input, string expected) =>
        AssertParses(input, expected);

    [TestMethod]
    [Timeout(HangTimeoutMs)]
    [DoNotParallelize]
    [DataRow("a.-b", "a.-b")]
    [DataRow("a.--b.c", "a.--b.c")]
    [DataRow("a.b.-c = 1", "(= a.b.-c 1)")]
    [DataRow("x = -a.'b'", "(= x -a.\"b\")")]
    public void LeadingMinus_InMemberPath(string input, string expected) =>
        AssertParses(input, expected);

    [TestMethod]
    [Timeout(HangTimeoutMs)]
    [DoNotParallelize]
    [DataRow("x = -f(y)", "(= x -f(y))")]
    [DataRow("x = -a.b(y)", "(= x -a.b(y))")]
    [DataRow("x = a.-b(y)", "(= x a.-b(y))")]
    public void LeadingMinus_InFunctionName(string input, string expected) =>
        AssertParses(input, expected);

    [TestMethod]
    [Timeout(HangTimeoutMs)]
    [DoNotParallelize]
    [DataRow("--a", "(not -a)")]
    [DataRow("NOT -a", "(not -a)")]
    [DataRow("-f(x)", "(not f(x))")]
    public void LeadingMinus_AfterNegation(string input, string expected) =>
        AssertParses(input, expected);

    // OR

    [TestMethod]
    public void Or_TwoTerms() =>
        AssertParses("a OR b", "(or a b)");

    [TestMethod]
    public void Or_ManyTerms() =>
        AssertParses("a OR b OR c", "(or a b c)");

    [TestMethod]
    public void Or_OfRestrictions() =>
        AssertParses("a < 10 OR a >= 100", "(or (< a 10) (>= a 100))");

    // Sequences (whitespace-separated factors)

    [TestMethod]
    public void Sequence_TwoFactors() =>
        AssertParses("a b", "(seq a b)");

    [TestMethod]
    public void Sequence_OfRestrictions() =>
        AssertParses("a=1 b=2", "(seq (= a 1) (= b 2))");

    [TestMethod]
    public void Sequence_WithOrFactor() =>
        AssertParses("New York Giants OR Yankees", "(seq New York (or Giants Yankees))");

    // AND

    [TestMethod]
    public void And_TwoSequences() =>
        AssertParses("a AND b", "(and a b)");

    [TestMethod]
    public void And_ManySequences() =>
        AssertParses("a AND b AND c", "(and a b c)");

    [TestMethod]
    public void And_OfRestrictions() =>
        AssertParses("a=1 AND b=2", "(and (= a 1) (= b 2))");

    [TestMethod]
    public void And_OfSequences() =>
        AssertParses("a b AND c AND d", "(and (seq a b) c d)");

    // Precedence: OR binds tighter than AND (the reverse of SQL)

    [TestMethod]
    public void Precedence_OrBeforeAnd() =>
        AssertParses("a AND b OR c", "(and a (or b c))");

    [TestMethod]
    public void Precedence_AndAfterOr() =>
        AssertParses("a OR b AND c", "(and (or a b) c)");

    // Composites

    [TestMethod]
    public void Composite_Single() =>
        AssertParses("(a)", "(group a)");

    [TestMethod]
    public void Composite_Nested() =>
        AssertParses("((a))", "(group (group a))");

    [TestMethod]
    public void Composite_OverridesPrecedence() =>
        AssertParses("(a OR b) AND c", "(and (group (or a b)) c)");

    [TestMethod]
    public void Composite_InSequence() =>
        AssertParses("New York (Giants OR Yankees)", "(seq New York (group (or Giants Yankees)))");

    // Examples from docs/ebnf-grammar.txt

    [TestMethod]
    [DataRow("a b AND c AND d", "(and (seq a b) c d)")]
    [DataRow("(a b) AND c AND d", "(and (group (seq a b)) c d)")]
    [DataRow("New York Giants OR Yankees", "(seq New York (or Giants Yankees))")]
    [DataRow("New York (Giants OR Yankees)", "(seq New York (group (or Giants Yankees)))")]
    [DataRow("a < 10 OR a >= 100", "(or (< a 10) (>= a 100))")]
    [DataRow("NOT (a OR b)", "(not (group (or a b)))")]
    [DataRow("-file:\".java\"", "(not (: file \".java\"))")]
    [DataRow("-30", "(not 30)")]
    [DataRow("package=com.google", "(= package com.google)")]
    [DataRow("msg != 'hello'", "(!= msg \"hello\")")]
    [DataRow("1 > 0", "(> 1 0)")]
    [DataRow("2.5 >= 2.4", "(>= 2.5 2.4)")]
    [DataRow("yesterday < request.time", "(< yesterday request.time)")]
    [DataRow("experiment.rollout <= cohort(request.user)", "(<= experiment.rollout cohort(request.user))")]
    [DataRow("map:key", "(: map key)")]
    [DataRow("prod", "prod")]
    [DataRow("expr.type_map.1.type", "expr.type_map.1.type")]
    [DataRow("regex(m.key, '^.*prod.*$')", "regex(m.key, \"^.*prod.*$\")")]
    [DataRow("math.mem('30mb')", "math.mem(\"30mb\")")]
    [DataRow("(msg.endsWith('world') AND retries < 10)", "(group (and msg.endsWith(\"world\") (< retries 10)))")]
    public void GrammarDocExample(string input, string expected) =>
        AssertParses(input, expected);

    // Errors

    [TestMethod]
    [DataRow("a AND")]
    [DataRow("a OR")]
    [DataRow("AND a")]
    [DataRow("NOT")]
    [DataRow("=1")]
    [DataRow("a =")]
    [DataRow("a = = 1")]
    [DataRow("a.")]
    [DataRow("(a")]
    [DataRow("a)")]
    [DataRow("(a))")]
    [DataRow("f(a")]
    [DataRow("f(a,")]
    [DataRow("f(,a)")]
    [DataRow("f( , a)")]
    [DataRow("f(a,, b)")]
    [DataRow("f( a , )")]
    [DataRow("f(a b)")]
    [DataRow("f(a OR b)")]
    public void InvalidInput_Throws(string input) =>
        Assert.Throws<FilterSyntaxException>(() => Parse(input));

    // Error messages. Each row checks the 1-based column the error points at and a key part of the
    // reason, so the exact wording can change without breaking the test.

    [TestMethod]
    // Restrictions
    [DataRow("a =", 4, "Unexpected end of filter after '=', expected a value")]
    [DataRow("a = = 1", 5, "Unexpected token '=' after '=', expected a value")]
    [DataRow("=1", 1, "Unexpected token '=', expected a field or value before it")]
    [DataRow("a = 1 = 2", 7, "A restriction can only have one comparator")]
    [DataRow("a = AND", 5, "'AND' is a keyword")]
    // Members
    [DataRow("a.", 3, "Unexpected end of filter after '.', expected a field name")]
    [DataRow("a.'b'(x)", 6, "A function name can't contain a quoted string")]
    // AND, OR and NOT
    [DataRow("a AND", 6, "Unexpected end of filter after 'AND', expected a filter")]
    [DataRow("a AND ", 7, "Unexpected end of filter after 'AND', expected a filter")]
    [DataRow("a OR", 5, "Unexpected end of filter after 'OR', expected a filter")]
    [DataRow("(a OR)", 6, "Unexpected token ')' after 'OR', expected a filter")]
    [DataRow("AND a", 1, "'AND' needs a filter before it")]
    [DataRow("a AND AND b", 7, "Unexpected token 'AND' after 'AND', expected a filter")]
    [DataRow("NOT", 4, "Unexpected end of filter after 'NOT', expected a filter")]
    [DataRow("NOT NOT a", 5, "Unexpected token 'NOT' after 'NOT', expected a filter")]
    [DataRow("- a", 2, "Unexpected whitespace after '-', expected a filter")]
    // Parentheses
    [DataRow("(a", 1, "Missing ')' to close this '('")]
    [DataRow("(a,b)", 3, "Unexpected token ',', expected ')' to close the '(' at column 1")]
    [DataRow("()", 2, "Unexpected token ')' after '(', expected a filter")]
    [DataRow("a)", 2, "there's no '(' for it to close")]
    [DataRow("(a))", 4, "there's no '(' for it to close")]
    // Functions
    [DataRow("f(a", 2, "Missing ')' to close the arguments of 'f'")]
    [DataRow("math.mem(a", 9, "Missing ')' to close the arguments of 'math.mem'")]
    [DataRow("f(a,", 5, "Unexpected end of filter after ',', expected an argument")]
    [DataRow("f( a , )", 8, "Unexpected token ')' after ',', expected an argument")]
    [DataRow("f(,a)", 3, "Unexpected token ',' after '(', expected an argument")]
    [DataRow("f(a b)", 5, "Unexpected token 'b' after an argument, expected ',' or ')'")]
    [DataRow("msg.endsWith('x' AND b", 18, "Unexpected token 'AND' after an argument, expected ',' or ')'")]
    // Whitespace
    [DataRow(" a", 1, "A filter can't start with whitespace")]
    [DataRow("a ", 2, "A filter can't end with whitespace")]
    [DataRow("( a)", 2, "Whitespace isn't allowed after '('")]
    [DataRow("(a )", 3, "Whitespace isn't allowed before ')'")]
    // Leftovers
    [DataRow("f(x)y", 5, "Unexpected token 'y'. Separate filters with whitespace")]
    [DataRow("a ,b", 3, "Unexpected token ','")]
    // Lexer errors come through the parser too
    [DataRow("a !b", 3, "Did you mean '!='?")]
    [DataRow("a.b = 'x", 7, "Unterminated string")]
    public void InvalidInput_ErrorMessage(string input, int column, string reason)
    {
        var ex = Assert.Throws<FilterSyntaxException>(() => Parse(input));
        Assert.AreEqual(column, ex.Column, $"Input: {input}\n{ex.Message}");
        StringAssert.Contains(ex.Reason, reason, $"Input: {input}");
    }
}
