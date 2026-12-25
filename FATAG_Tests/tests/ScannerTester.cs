using System.Runtime.ExceptionServices;
using FATAG.Parsing;
using FluentAssertions;
using Moq;

namespace FATAG_Tests.tests;

public class ScannerTester
{
    private const string Endl = "\n";

    // Builds source with explicit '\n' so tests don't depend on the file's CRLF/LF
    private static string Src(params string[] lines) => string.Join("\n", lines) + "\n";

    // Expected lexemes for one statement line (adds the ENDL)
    private static List<string> Line(params string[] lexemes) => lexemes.Append(Endl).ToList();
    private static List<string> Join(params List<string>[] parts) => parts.SelectMany(p => p).ToList();
    
    // An infinite loop fails the test instead of freezing the test run
    private static T RunWithTimeout<T>(Func<T> work, int ms = 300000000)
    {
        var task = Task.Run(work);
        try
        {
            if (!task.Wait(ms))
                throw new TimeoutException($"Scanner did not finish within {ms} ms (infinite loop?)");
        }
        catch (AggregateException ae)
        {
            ExceptionDispatchInfo.Capture(ae.InnerException!).Throw();
        }
        return task.Result;
    }
    
    // Test Scanner
    private static List<(string Lex, TokenType Type)> ScanClasses(string input, int timeoutMs = 3000) =>
        RunWithTimeout(() =>
        {
            var scanner = new Scanner();
            scanner.StartScanning(input);
            return scanner.Tokens
                .Select(t => (Lex: t.Lex, Type: t.TokenType))
                .ToList();
        }, timeoutMs);

    // Lexemes only, with line breaks shown as Endl
    private static List<string> ScanTokens(string input, int timeoutMs = 3000) =>
        ScanClasses(input, timeoutMs)
            .Select(t => t.Type == TokenType.ENDL_T ? Endl : t.Lex)
            .ToList();
    
    [Fact]
    public void TestInputDeclaration()
    {
        ScanTokens(Src("INPUT(G1gat)"))
            .Should().Equal(Line("INPUT", "(", "G1gat", ")"));
    }

    [Fact]
    public void TestOutputDeclaration()
    {
        ScanTokens(Src("OUTPUT(G22gat)"))
            .Should().Equal(Line("OUTPUT", "(", "G22gat", ")"));
    }

    [Fact]
    public void TestGateAssignment()
    {
        ScanTokens(Src("G10gat = NAND(G1gat, G3gat)"))
            .Should().Equal(Line("G10gat", "=", "NAND", "(", "G1gat", ",", "G3gat", ")"));
    }

    [Fact]
    public void TestGateWithManyInputs()
    {
        ScanTokens(Src("y = AND(a, b, c, d)"))
            .Should().Equal(Line("y", "=", "AND", "(", "a", ",", "b", ",", "c", ",", "d", ")"));
    }

    // Golden: the c17 netlist from the spec (section 5.1)
    [Fact]
    public void TestC17Netlist()
    {
        string input = Src(
            "INPUT(G1gat)", "INPUT(G2gat)", "INPUT(G3gat)", "INPUT(G6gat)", "INPUT(G7gat)",
            "OUTPUT(G22gat)", "OUTPUT(G23gat)",
            "G10gat = NAND(G1gat, G3gat)",
            "G11gat = NAND(G3gat, G6gat)",
            "G16gat = NAND(G2gat, G11gat)",
            "G19gat = NAND(G11gat, G7gat)",
            "G22gat = NAND(G10gat, G16gat)",
            "G23gat = NAND(G16gat, G19gat)");

        var expected = Join(
            Line("INPUT", "(", "G1gat", ")"), Line("INPUT", "(", "G2gat", ")"),
            Line("INPUT", "(", "G3gat", ")"), Line("INPUT", "(", "G6gat", ")"),
            Line("INPUT", "(", "G7gat", ")"),
            Line("OUTPUT", "(", "G22gat", ")"), Line("OUTPUT", "(", "G23gat", ")"),
            Line("G10gat", "=", "NAND", "(", "G1gat", ",", "G3gat", ")"),
            Line("G11gat", "=", "NAND", "(", "G3gat", ",", "G6gat", ")"),
            Line("G16gat", "=", "NAND", "(", "G2gat", ",", "G11gat", ")"),
            Line("G19gat", "=", "NAND", "(", "G11gat", ",", "G7gat", ")"),
            Line("G22gat", "=", "NAND", "(", "G10gat", ",", "G16gat", ")"),
            Line("G23gat", "=", "NAND", "(", "G16gat", ",", "G19gat", ")"));

        ScanTokens(input).Should().Equal(expected);
    }

    // Forward references are legal, so the scanner must not care about definition order
    [Fact]
    public void TestForwardReferenceIsJustTokens()
    {
        ScanTokens(Src("y = NOT(x)", "x = BUFF(a)"))
            .Should().Equal(Join(
                Line("y", "=", "NOT", "(", "x", ")"),
                Line("x", "=", "BUFF", "(", "a", ")")));
    }

    // ======================= 2. NET NAMES =======================

    // Allowed characters: letters, digits and _ . [ ] $  (a name may start with a digit or _)
    [Theory]
    [InlineData("G1gat")]
    [InlineData("_1inputwire")]
    [InlineData("10")]
    [InlineData("1input")]
    [InlineData("N_1_2")]
    [InlineData("n.1")]
    [InlineData("a[3]")]
    [InlineData("bus[12]_x")]
    [InlineData("x$y")]
    public void TestValidNetNamesAreOneToken(string name)
    {
        ScanTokens(Src($"INPUT({name})"))
            .Should().Equal(Line("INPUT", "(", name, ")"));
    }

    [Fact]
    public void TestNetNamesAreCaseSensitive()
    {
        // Lexemes must come through exactly as written: g1 and G1 are different nets
        ScanTokens(Src("y = AND(g1, G1)"))
            .Should().Equal(Line("y", "=", "AND", "(", "g1", ",", "G1", ")"));
    }

    [Fact]
    public void TestVeryLongNetName()
    {
        string name = new string('a', 200_000);
        ScanTokens(Src(name)).Should().Equal(Line(name));
    }

    // ======================= 3. WHITESPACE =======================

    [Fact]
    public void TestWhitespaceAroundTokensIsInsignificant()
    {
        var expected = Line("G10gat", "=", "NAND", "(", "G1gat", ",", "G3gat", ")");

        ScanTokens(Src("G10gat=NAND(G1gat,G3gat)")).Should().Equal(expected);
        ScanTokens(Src("  G10gat\t=   NAND (  G1gat ,G3gat )   ")).Should().Equal(expected);
        ScanTokens(Src("\t\tG10gat = NAND(G1gat, G3gat)")).Should().Equal(expected);
    }

    [Fact]
    public void TestWindowsLineEndings()
    {
        ScanTokens("INPUT(a)\r\nINPUT(b)\r\n")
            .Should().Equal(Join(Line("INPUT", "(", "a", ")"), Line("INPUT", "(", "b", ")")));
    }

    // ======================= 4. LINE BREAKS =======================

    [Fact]
    public void TestEachLineEndsWithOneEndl()
    {
        var result = ScanTokens(Src("INPUT(a)", "INPUT(b)", "INPUT(c)"));
        result.Count(t => t == Endl).Should().Be(3);
        result.Should().Equal(Join(
            Line("INPUT", "(", "a", ")"),
            Line("INPUT", "(", "b", ")"),
            Line("INPUT", "(", "c", ")")));
    }

    // Design decision encoded here: "blank lines are ignored" (spec) => no ENDL for them.
    // If your scanner emits ENDL per blank line and your parser skips empty statements,
    // relax this test; otherwise fix the scanner.
    [Fact]
    public void TestBlankLinesProduceNoTokens()
    {
        ScanTokens("INPUT(a)\n\n\n   \n\t\nINPUT(b)\n")
            .Should().Equal(Join(Line("INPUT", "(", "a", ")"), Line("INPUT", "(", "b", ")")));
    }

    // Last line has no trailing newline: only the real tokens are asserted,
    // so this passes whether or not you synthesize a final ENDL.
    [Fact]
    public void TestLastLineWithoutNewline()
    {
        ScanTokens("INPUT(a)\nINPUT(b)")
            .Where(t => t != Endl)
            .Should().Equal("INPUT", "(", "a", ")", "INPUT", "(", "b", ")");
    }

    // ======================= 5. COMMENTS =======================

    [Fact]
    public void TestFullLineCommentIsRemoved()
    {
        ScanTokens(Src("# c17.bench", "INPUT(a)"))
            .Should().Equal(Line("INPUT", "(", "a", ")"));
    }

    [Fact]
    public void TestTrailingCommentIsRemovedButStatementStillEnds()
    {
        ScanTokens(Src("INPUT(a) # first input", "INPUT(b)"))
            .Should().Equal(Join(Line("INPUT", "(", "a", ")"), Line("INPUT", "(", "b", ")")));
    }

    [Fact]
    public void TestCommentWithoutSpaceBeforeHash()
    {
        ScanTokens(Src("INPUT(a)#note"))
            .Should().Equal(Line("INPUT", "(", "a", ")"));
    }

    // Everything after # is ignored, even keywords, symbols and garbage
    [Fact]
    public void TestCommentContentIsNotScanned()
    {
        ScanTokens(Src("# INPUT(x) = NAND(,,) @@ ;;; ((", "OUTPUT(y)"))
            .Should().Equal(Line("OUTPUT", "(", "y", ")"));
    }

    [Fact]
    public void TestOnlyComments()
    {
        ScanTokens(Src("# one", "   # two", "#three")).Should().BeEmpty();
    }

    // Replaces the old project's "infinite loop at end of input" failure
    [Fact]
    public void TestCommentAtEndOfFileWithoutNewline()
    {
        ScanTokens("INPUT(a)\n# trailing comment, no newline")
            .Where(t => t != Endl)
            .Should().Equal("INPUT", "(", "a", ")");
    }

    [Fact]
    public void TestHashAloneIsAComment()
    {
        ScanTokens("#").Should().BeEmpty();
    }

    // ======================= 6. EMPTY AND ROBUSTNESS (FR8) =======================

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n")]
    [InlineData("\n\n\n")]
    [InlineData("\r\n\r\n")]
    [InlineData("\t \t")]
    public void TestNoTokensInEmptyInput(string input)
    {
        ScanTokens(input).Should().BeEmpty();
    }

    // The scanner may either tolerate these (parser rejects them later) or throw your own
    // controlled error. It must never hang or crash with an unhandled low-level exception.
    [Theory]
    [InlineData("(")]
    [InlineData(")")]
    [InlineData("=")]
    [InlineData(",")]
    [InlineData("(((")]
    [InlineData("= = =")]
    [InlineData("@")]
    [InlineData("INPUT(a) ; INPUT(b)")]
    [InlineData("G1 =")]
    [InlineData("G1gat = NAND(G1gat,")]
    [InlineData("G1gat = NAND(,)")]
    [InlineData("\0")]
    [InlineData("INPUT(é)")]
    [InlineData("INPUT(a)\n\0\n")]
    public void TestHostileInputNeverHangsOrCrashesUncontrolled(string input)
    {
        var ex = Record.Exception(() => ScanTokens(input));

        bool uncontrolled = ex is TimeoutException
                         || ex is IndexOutOfRangeException
                         || ex is ArgumentOutOfRangeException
                         || ex is NullReferenceException;
        uncontrolled.Should().BeFalse($"scanner failed badly on {input.Replace("\0", "\\0")}: {ex}");
    }

    [Fact]
    public void TestSameInputGivesSameOutput()
    {
        string input = Src("INPUT(a)", "y = NOT(a)", "OUTPUT(y)");
        ScanTokens(input).Should().Equal(ScanTokens(input));
    }

    // Biggest ISCAS circuit is a few thousand lines, so 50k lines should be near-instant
    [Fact]
    public void TestLargeFileFinishesQuickly()
    {
        const int n = 50_000;
        var sb = new System.Text.StringBuilder();
        for (int i = 1; i <= n; i++)
            sb.Append($"G{i} = NAND(G{i - 1}, G1)\n");

        var result = ScanTokens(sb.ToString(), timeoutMs: 5000);

        result.Count.Should().Be(9 * n);   // G,=,NAND,(,G,,,G,),ENDL per line
    }

    // ======================= 7. TOKEN CLASSIFICATION (real scanner) =======================

    // Keywords are case-insensitive: every casing must map to the same token class
    [Theory]
    [InlineData("INPUT", TokenType.INPUT_T)]
    [InlineData("OUTPUT", TokenType.OUTPUT_T)]
    [InlineData("AND", TokenType.AND_T)]
    [InlineData("OR", TokenType.OR_T)]
    [InlineData("NAND", TokenType.NAND_T)]
    [InlineData("NOR", TokenType.NOR_T)]
    [InlineData("XOR", TokenType.XOR_T)]
    [InlineData("XNOR", TokenType.XNOR_T)]
    [InlineData("NOT", TokenType.NOT_T)]
    [InlineData("BUFF", TokenType.BUFFER_T)]
    [InlineData("BUF", TokenType.BUFFER_T)]   // spec: BUF is an accepted alias
    [InlineData("DFF", TokenType.DFF_T)]
    [InlineData("VDD", TokenType.VDD_T)]
    [InlineData("GND", TokenType.GND_T)]
    public void TestKeywordsAreCaseInsensitive(string keyword, TokenType expected)
    {
        string lower = keyword.ToLowerInvariant();
        string capitalized = char.ToUpperInvariant(lower[0]) + lower.Substring(1);
        string mixed = string.Concat(lower.Select((c, i) => i % 2 == 0 ? char.ToUpperInvariant(c) : c));

        foreach (var variant in new[] { keyword, lower, capitalized, mixed })
        {
            var result = ScanClasses(Src(variant));
            result.Should().HaveCountGreaterThanOrEqualTo(1);
            result[0].Type.Should().Be(expected, $"'{variant}' should be {expected}");
        }
    }

    // A keyword inside a longer name must not be split off (longest match wins)
    [Theory]
    [InlineData("NAND1")]
    [InlineData("nand_out")]
    [InlineData("input_a")]
    [InlineData("outputs")]
    [InlineData("andy")]
    [InlineData("orange")]
    [InlineData("xor2")]
    [InlineData("not_a")]
    [InlineData("buffer1")]
    [InlineData("vdd1")]
    [InlineData("gnd_net")]
    [InlineData("DFF2")]
    [InlineData("1and")]
    public void TestNamesContainingKeywordsAreSingleNetTokens(string name)
    {
        var result = ScanClasses(Src(name));
        result[0].Type.Should().Be(TokenType.NET_T);
        result[0].Lex.Should().Be(name);
        result.Count(t => t.Type != TokenType.ENDL_T).Should().Be(1);
    }

    [Theory]
    [InlineData("G1gat")]
    [InlineData("_1inputwire")]
    [InlineData("10")]
    [InlineData("a[3]")]
    [InlineData("n.1")]
    [InlineData("x$y")]
    public void TestNetNamesClassifyAsNet(string name)
    {
        ScanClasses(Src(name))[0].Type.Should().Be(TokenType.NET_T);
    }

    [Fact]
    public void TestNetNameLexemeKeepsItsCase()
    {
        var result = ScanClasses(Src("y = AND(g1, G1)"));
        result.Where(t => t.Type == TokenType.NET_T).Select(t => t.Lex)
              .Should().Equal("y", "g1", "G1");
    }

    [Fact]
    public void TestPunctuationClasses()
    {
        ScanClasses(Src("( ) , ="))
            .Select(t => t.Type)
            .Should().Equal(
                TokenType.L_BRACKET_T, TokenType.R_BRACKET_T,
                TokenType.COMMA_T, TokenType.EQUAL_T, TokenType.ENDL_T);
    }

    [Fact]
    public void TestGateAssignmentClassSequence()
    {
        ScanClasses(Src("G10gat = NAND(G1gat, G3gat)"))
            .Select(t => t.Type)
            .Should().Equal(
                TokenType.NET_T, TokenType.EQUAL_T, TokenType.NAND_T,
                TokenType.L_BRACKET_T, TokenType.NET_T, TokenType.COMMA_T,
                TokenType.NET_T, TokenType.R_BRACKET_T, TokenType.ENDL_T);
    }

    [Fact]
    public void TestDeclarationClassSequence()
    {
        ScanClasses(Src("input(G1gat)"))
            .Select(t => t.Type)
            .Should().Equal(
                TokenType.INPUT_T, TokenType.L_BRACKET_T, TokenType.NET_T,
                TokenType.R_BRACKET_T, TokenType.ENDL_T);
    }
}