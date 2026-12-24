using System.Runtime.ExceptionServices;
using FATAG.Parsing;
using FATAG.Shared;
using FluentAssertions;
 
namespace FATAG_Tests.tests;
 
// Parser tests: text -> Scanner -> BenchParser -> Netlist (or BenchError).
//
// Scope: the parser owns the SYNTAX errors only:
//   E01 unknown gate, E02 malformed line, E03 wrong input count, E10 DFF.
// E04-E09 (duplicate driver, undriven, bad OUTPUT, loop, duplicate decl, no IO)
// need the whole file and belong to the graph builder. Section 7 checks that
// the parser lets those through instead of reporting them early.
//
// Requires Token to carry a Line number (physical line in the file, counting
// blank and comment lines), because every error must report one (§6).
public class ParserTester
{
    private static string Src(params string[] lines) => string.Join("\n", lines) + "\n";
 
    private static T RunWithTimeout<T>(Func<T> work, int ms = 3000)
    {
        var task = Task.Run(work);
        try
        {
            if (!task.Wait(ms))
                throw new TimeoutException($"Parser did not finish within {ms} ms (infinite loop?)");
        }
        catch (AggregateException ae)
        {
            ExceptionDispatchInfo.Capture(ae.InnerException!).Throw();
        }
        return task.Result;
    }
 
    private static Netlist Parse(string input, int timeoutMs = 3000) =>
        RunWithTimeout(() =>
        {
            var scanner = new Scanner();
            scanner.StartScanning(input);
            return new Parser().Parse(scanner.Tokens);
        }, timeoutMs);
 
    // Parses and returns the error; fails the test if the input was accepted
    private static BenchError ParseError(string input)
    {
        var ex = Record.Exception(() => Parse(input));
        ex.Should().NotBeNull($"input should be rejected:\n{input}");
        ex.Should().BeOfType<BenchError>();
        return (BenchError)ex!;
    }
 
    private static void ShouldFailWith(string input, string code)
    {
        ParseError(input).Code.Should().Be(code, $"wrong code for:\n{input}");
    }
 
    private static string[] Names(List<Decl> decls) => decls.Select(d => d.Net).ToArray();
 
    // Gates without the INPUT/VDD/GND pseudo-gates
    private static List<Gate> Logic(Netlist nl) =>
        nl.Gates.Where(g => g.Type is not (GateType.INPUT or GateType.VDD or GateType.GND)).ToList();
 
    // ======================= 0. INPUT GATES =======================
 
    [Fact]
    public void TestEachInputBecomesAnInputGate()
    {
        var nl = Parse(Src("INPUT(c)", "y = AND(c, a)", "INPUT(a)"));
        var inputs = nl.Gates.Where(g => g.Type == GateType.INPUT).ToList();
 
        inputs.Select(g => g.Output).Should().Equal("c", "a");
        inputs.Select(g => g.Line).Should().Equal(1, 3);
        inputs.Should().OnlyContain(g => g.Inputs.Count == 0);
        nl.Gates.Should().HaveCount(3);
        Names(nl.Inputs).Should().Equal("c", "a");
    }
 
    [Fact]
    public void TestOutputDeclarationAddsNoGate()
    {
        var nl = Parse(Src("INPUT(a)", "OUTPUT(a)"));
        nl.Gates.Should().ContainSingle().Which.Type.Should().Be(GateType.INPUT);
    }
 
    // INPUT is a declaration, never a gate keyword
    [Fact]
    public void TestInputCannotBeUsedAsAGate()
    {
        ShouldFailWith(Src("y = INPUT(a)"), "E02");
    }
 
    // ======================= 1. VALID NETLISTS =======================
 
    // Golden: the c17 netlist from the spec (section 5.1)
    [Fact]
    public void TestC17Netlist()
    {
        var nl = Parse(Src(
            "# c17.bench",
            "INPUT(G1gat)", "INPUT(G2gat)", "INPUT(G3gat)", "INPUT(G6gat)", "INPUT(G7gat)",
            "OUTPUT(G22gat)", "OUTPUT(G23gat)",
            "G10gat = NAND(G1gat, G3gat)",
            "G11gat = NAND(G3gat, G6gat)",
            "G16gat = NAND(G2gat, G11gat)",
            "G19gat = NAND(G11gat, G7gat)",
            "G22gat = NAND(G10gat, G16gat)",
            "G23gat = NAND(G16gat, G19gat)"));
 
        Names(nl.Inputs).Should().Equal("G1gat", "G2gat", "G3gat", "G6gat", "G7gat");
        Names(nl.Outputs).Should().Equal("G22gat", "G23gat");
        Logic(nl).Should().HaveCount(6);
        Logic(nl).Select(g => g.Type).Should().OnlyContain(t => t == GateType.NAND);
        Logic(nl).Select(g => g.Output).Should()
            .Equal("G10gat", "G11gat", "G16gat", "G19gat", "G22gat", "G23gat");
        Logic(nl)[2].Inputs.Should().Equal("G2gat", "G11gat");
    }
 
    // Classic numeric naming (ispras-style c17) must work too (§9.1)
    [Fact]
    public void TestC17NumericNames()
    {
        var nl = Parse(Src(
            "INPUT(1)", "INPUT(2)", "INPUT(3)", "INPUT(6)", "INPUT(7)",
            "OUTPUT(22)", "OUTPUT(23)",
            "10 = NAND(1, 3)", "11 = NAND(3, 6)", "16 = NAND(2, 11)",
            "19 = NAND(11, 7)", "22 = NAND(10, 16)", "23 = NAND(16, 19)"));
 
        nl.Inputs.Should().HaveCount(5);
        nl.Outputs.Should().HaveCount(2);
        Logic(nl).Should().HaveCount(6);
        Logic(nl)[0].Output.Should().Be("10");
        Logic(nl)[0].Inputs.Should().Equal("1", "3");
    }
 
    [Theory]
    [InlineData("AND", GateType.AND)]
    [InlineData("OR", GateType.OR)]
    [InlineData("NAND", GateType.NAND)]
    [InlineData("NOR", GateType.NOR)]
    [InlineData("XOR", GateType.XOR)]
    [InlineData("XNOR", GateType.XNOR)]
    [InlineData("nand", GateType.NAND)]
    [InlineData("Xor", GateType.XOR)]
    public void TestMultiInputGateTypes(string keyword, GateType expected)
    {
        var nl = Parse(Src($"y = {keyword}(a, b)"));
        Logic(nl).Should().HaveCount(1);
        Logic(nl)[0].Type.Should().Be(expected);
        Logic(nl)[0].Output.Should().Be("y");
        Logic(nl)[0].Inputs.Should().Equal("a", "b");
    }
 
    [Theory]
    [InlineData("NOT", GateType.NOT)]
    [InlineData("BUFF", GateType.BUFF)]
    [InlineData("BUF", GateType.BUFF)]    // spec: BUF is an alias
    [InlineData("buf", GateType.BUFF)]
    [InlineData("not", GateType.NOT)]
    public void TestSingleInputGateTypes(string keyword, GateType expected)
    {
        var nl = Parse(Src($"y = {keyword}(a)"));
        Logic(nl)[0].Type.Should().Be(expected);
        Logic(nl)[0].Inputs.Should().Equal("a");
    }
 
    [Theory]
    [InlineData("AND", 5)]
    [InlineData("NAND", 9)]
    [InlineData("XOR", 3)]    // XOR/XNOR accept 2+ inputs with parity semantics
    [InlineData("XNOR", 4)]
    public void TestWideGates(string keyword, int n)
    {
        var inputs = Enumerable.Range(1, n).Select(i => $"i{i}").ToArray();
        var nl = Parse(Src($"y = {keyword}({string.Join(", ", inputs)})"));
        Logic(nl)[0].Inputs.Should().Equal(inputs);
    }
 
    [Fact]
    public void TestKeywordsAreCaseInsensitive()
    {
        var nl = Parse(Src("input(a)", "Input(b)", "output(y)", "y = aNd(a, b)"));
        Names(nl.Inputs).Should().Equal("a", "b");
        Names(nl.Outputs).Should().Equal("y");
        Logic(nl)[0].Type.Should().Be(GateType.AND);
    }
 
    // Order matters: vectors follow declared INPUT order (§5.2), and collapsing
    // breaks ties by "first input in netlist order" (§4.3)
    [Fact]
    public void TestOrderIsPreserved()
    {
        var nl = Parse(Src("INPUT(c)", "INPUT(a)", "INPUT(b)", "OUTPUT(z)", "z = OR(b, c, a)"));
        Names(nl.Inputs).Should().Equal("c", "a", "b");
        Logic(nl)[0].Inputs.Should().Equal("b", "c", "a");
    }
 
    [Fact]
    public void TestDeclarationsAndGatesMayInterleave()
    {
        var nl = Parse(Src("INPUT(a)", "y = NOT(a)", "OUTPUT(y)", "INPUT(b)", "z = BUFF(b)", "OUTPUT(z)"));
        Names(nl.Inputs).Should().Equal("a", "b");
        Names(nl.Outputs).Should().Equal("y", "z");
        Logic(nl).Should().HaveCount(2);
    }
 
    // Forward references are legal; linking happens later in the builder
    [Fact]
    public void TestForwardReference()
    {
        var nl = Parse(Src("OUTPUT(y)", "y = NOT(x)", "x = BUFF(a)", "INPUT(a)"));
        Logic(nl).Select(g => g.Output).Should().Equal("y", "x");
    }
 
    [Fact]
    public void TestPrimaryInputMayAlsoBeOutput()
    {
        var nl = Parse(Src("INPUT(a)", "OUTPUT(a)"));
        Names(nl.Inputs).Should().Equal("a");
        Names(nl.Outputs).Should().Equal("a");
    }
 
    [Fact]
    public void TestSameNetMayFeedAGateTwice()
    {
        var nl = Parse(Src("y = AND(a, a)"));
        Logic(nl)[0].Inputs.Should().Equal("a", "a");
    }
 
    [Theory]
    [InlineData("_1inputwire")]
    [InlineData("n.1")]
    [InlineData("a[3]")]
    [InlineData("x$y")]
    [InlineData("nand_out")]   // contains a keyword but is a net
    [InlineData("input_a")]
    public void TestUnusualNetNames(string name)
    {
        var nl = Parse(Src($"INPUT({name})", $"y = NOT({name})"));
        Names(nl.Inputs).Should().Equal(name);
        Logic(nl)[0].Inputs.Should().Equal(name);
    }
 
    [Fact]
    public void TestNetNamesKeepTheirCase()
    {
        var nl = Parse(Src("y = AND(g1, G1)"));
        Logic(nl)[0].Inputs.Should().Equal("g1", "G1");
    }
 
    // ======================= 2. LAYOUT, COMMENTS, LINE ENDINGS =======================
 
    [Fact]
    public void TestBlankLinesAndCommentsBetweenStatements()
    {
        var nl = Parse("# header\n\nINPUT(a)   # pi\n\n   \n# middle\ny = NOT(a)\n\nOUTPUT(y)\n# end");
        Names(nl.Inputs).Should().Equal("a");
        Logic(nl).Should().HaveCount(1);
        Names(nl.Outputs).Should().Equal("y");
    }
 
    [Fact]
    public void TestLastLineWithoutNewline()
    {
        var nl = Parse("INPUT(a)\ny = NOT(a)");
        Logic(nl).Should().HaveCount(1);
        Logic(nl)[0].Inputs.Should().Equal("a");
    }
 
    [Fact]
    public void TestWindowsLineEndings()
    {
        var nl = Parse("INPUT(a)\r\ny = NOT(a)\r\nOUTPUT(y)\r\n");
        nl.Inputs.Should().HaveCount(1);
        Logic(nl).Should().HaveCount(1);
        nl.Outputs.Should().HaveCount(1);
    }
 
    [Fact]
    public void TestWhitespaceIsInsignificant()
    {
        var nl = Parse(Src("  y\t=NAND (  a ,b )  "));
        Logic(nl)[0].Type.Should().Be(GateType.NAND);
        Logic(nl)[0].Inputs.Should().Equal("a", "b");
    }
 
    // Empty files parse fine; "no INPUT/OUTPUT" (E09) is the builder's job
    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("# only a comment\n")]
    public void TestEmptyInputGivesEmptyNetlist(string input)
    {
        var nl = Parse(input);
        nl.Inputs.Should().BeEmpty();
        nl.Outputs.Should().BeEmpty();
        Logic(nl).Should().BeEmpty();
    }
 
    // ======================= 3. VDD / GND =======================
 
    [Fact]
    public void TestConstantsAsGateInputs()
    {
        var nl = Parse(Src("y = AND(a, vdd)", "z = OR(b, GND)"));
        Logic(nl)[0].Inputs.Should().Equal("a", Tied.VDD);
        Logic(nl)[1].Inputs.Should().Equal("b", Tied.GND);
        nl.UsesVdd.Should().BeTrue();
        nl.UsesGnd.Should().BeTrue();
    }
 
    [Fact]
    public void TestNoConstantsMeansFlagsStayFalse()
    {
        var nl = Parse(Src("y = AND(a, b)"));
        nl.UsesVdd.Should().BeFalse();
        nl.UsesGnd.Should().BeFalse();
    }
 
    [Theory]
    [InlineData("vdd = AND(a, b)")]   // a constant cannot be driven
    [InlineData("INPUT(gnd)")]
    public void TestConstantsCannotBeDeclaredOrDriven(string line)
    {
        ShouldFailWith(Src(line), "E02");
    }
 
    // ======================= 4. E01 UNKNOWN GATE TYPE =======================
 
    [Theory]
    [InlineData("y = FOO(a, b)")]
    [InlineData("y = MUX(a, b, c)")]
    [InlineData("y = AND2(a, b)")]      // scans as one NET token, not AND + 2
    [InlineData("y = NAN(a, b)")]
    [InlineData("y = BUFFER(a)")]       // only BUFF and BUF are valid
    [InlineData("y = INV(a)")]
    public void TestUnknownGateIsE01(string line)
    {
        ShouldFailWith(Src("INPUT(a)", line), "E01");
    }
 
    [Fact]
    public void TestE01MessageNamesTheGate()
    {
        ParseError(Src("y = MUX(a, b)")).Message.Should().Contain("MUX");
    }
 
    // ======================= 5. E02 MALFORMED LINE =======================
 
    [Theory]
    // declarations
    [InlineData("INPUT a)")]
    [InlineData("INPUT(a")]
    [InlineData("INPUT()")]
    [InlineData("INPUT(a, b)")]
    [InlineData("INPUT")]
    [InlineData("INPUT(a))")]
    [InlineData("INPUT((a)")]
    [InlineData("OUTPUT(=)")]
    [InlineData("INPUT(AND)")]          // a keyword is not a net name
    [InlineData("INPUT(a) INPUT(b)")]   // two statements on one line
    // gate definitions
    [InlineData("y AND(a, b)")]         // missing =
    [InlineData("y = AND a, b)")]       // missing (
    [InlineData("y = AND(a, b")]        // missing )
    [InlineData("y = AND(a, b))")]
    [InlineData("y = AND(a,, b)")]      // empty argument
    [InlineData("y = AND(a, b,)")]
    [InlineData("y = AND(, a, b)")]
    [InlineData("y = AND(a b)")]        // missing comma
    [InlineData("y =")]
    [InlineData("y = ")]
    [InlineData("y = = AND(a, b)")]
    [InlineData("= AND(a, b)")]         // missing output name
    [InlineData("AND(a, b)")]
    [InlineData("y")]                   // a lone name
    [InlineData("y = AND(a, b) z")]     // trailing junk
    [InlineData("y z = AND(a, b)")]
    [InlineData("y = AND(a, NOT)")]     // keyword as an argument
    [InlineData("(")]
    [InlineData(")")]
    [InlineData(",")]
    public void TestMalformedLineIsE02(string line)
    {
        ShouldFailWith(Src(line), "E02");
    }
 
    // A statement may not continue onto the next line: ENDL ends it
    [Fact]
    public void TestStatementCannotSpanLines()
    {
        ShouldFailWith(Src("y = AND(a,", "b)"), "E02");
    }
 
    [Fact]
    public void TestMissingParenAtEndOfFileWithoutNewline()
    {
        ShouldFailWith("INPUT(a)\ny = AND(a, b", "E02");
    }
 
    // Illegal characters: the scanner should raise E02 itself (BenchError),
    // since there is no error token type to hand to the parser
    [Theory]
    [InlineData("INPUT(a@b)")]
    [InlineData("y = AND(a; b)")]
    [InlineData("y = AND(a, é)")]
    public void TestIllegalCharacterIsE02(string line)
    {
        ShouldFailWith(Src(line), "E02");
    }
 
    // ======================= 6. E03 WRONG INPUT COUNT =======================
 
    [Theory]
    [InlineData("y = NOT()")]
    [InlineData("y = NOT(a, b)")]
    [InlineData("y = BUFF()")]
    [InlineData("y = BUFF(a, b)")]
    [InlineData("y = BUF(a, b, c)")]
    [InlineData("y = AND()")]
    [InlineData("y = AND(a)")]
    [InlineData("y = OR(a)")]
    [InlineData("y = NAND(a)")]
    [InlineData("y = NOR()")]
    [InlineData("y = XOR(a)")]
    [InlineData("y = XNOR(a)")]
    public void TestWrongInputCountIsE03(string line)
    {
        ShouldFailWith(Src(line), "E03");
    }
 
    // ======================= 7. E10 UNSUPPORTED CONSTRUCT =======================
 
    [Theory]
    [InlineData("y = DFF(a)")]
    [InlineData("y = dff(a)")]
    [InlineData("y = Dff(a, b)")]       // E10 wins over the input count
    public void TestDffIsE10(string line)
    {
        ShouldFailWith(Src("INPUT(a)", line), "E10");
    }
 
    // ======================= 8. SEMANTIC ERRORS ARE NOT THE PARSER'S JOB =======================
    // These are all syntactically valid; the builder reports E04-E09 later.
 
    [Theory]
    [InlineData("INPUT(a)\nINPUT(a)\n")]                     // E08 later
    [InlineData("OUTPUT(y)\nOUTPUT(y)\n")]                   // E08 later
    [InlineData("y = NOT(a)\ny = BUFF(a)\n")]                // E04 later
    [InlineData("INPUT(a)\na = NOT(b)\n")]                   // E04 later
    [InlineData("y = NOT(undriven)\n")]                      // E05 later
    [InlineData("OUTPUT(nowhere)\n")]                        // E06 later
    [InlineData("x = NOT(y)\ny = NOT(x)\n")]                 // E07 later
    [InlineData("y = NOT(y)\n")]                             // E07 later
    [InlineData("y = AND(a, b)\n")]                          // E09 later
    public void TestSemanticProblemsStillParse(string input)
    {
        var ex = Record.Exception(() => Parse(input));
        ex.Should().BeNull("the parser must leave semantic checks to the builder");
    }
 
    // ======================= 9. LINE NUMBERS AND ERROR FORMAT =======================
 
    [Fact]
    public void TestLineNumberOfFirstLine()
    {
        ParseError(Src("y = FOO(a)")).Line.Should().Be(1);
    }
 
    // Line numbers are physical lines: blank and comment lines still count,
    // even though they produce no ENDL token
    [Fact]
    public void TestLineNumberCountsBlankAndCommentLines()
    {
        var err = ParseError("# c17\n\nINPUT(a)\n\n# gates\n   \ny = FOO(a)\n");
        err.Code.Should().Be("E01");
        err.Line.Should().Be(7);
    }
 
    [Fact]
    public void TestLineNumberWithWindowsLineEndings()
    {
        ParseError("INPUT(a)\r\n\r\ny = NOT(a, b)\r\n").Line.Should().Be(3);
    }
 
    [Fact]
    public void TestLineNumberAfterTrailingComments()
    {
        ParseError(Src("INPUT(a) # one", "INPUT(b) # two", "INPUT(c")).Line.Should().Be(3);
    }
 
    [Fact]
    public void TestLineNumberAtEndOfFileWithoutNewline()
    {
        ParseError("INPUT(a)\nINPUT(b)\ny = AND(a,").Line.Should().Be(3);
    }
 
    // The tool stops at the first error (§5.3: a single ERROR line)
    [Fact]
    public void TestFirstErrorWins()
    {
        var err = ParseError(Src("INPUT(a)", "y = NOT(a, b)", "z = FOO(a)", "w = AND(a"));
        err.Code.Should().Be("E03");
        err.Line.Should().Be(2);
    }
 
    [Fact]
    public void TestErrorLineFormat()
    {
        ParseError("INPUT(a)\n\ny = MUX(a, b)\n").ToString()
            .Should().StartWith("ERROR E01 line 3: ");
    }
 
    [Theory]
    [InlineData("y = FOO(a, b)", 2)]   // E01
    [InlineData("y = AND(a,", 2)]      // E02
    [InlineData("y = NOT(a, b)", 2)]   // E03
    [InlineData("y = DFF(a)", 2)]      // E10
    public void TestSyntaxErrorsExitWithCode2(string line, int exitCode)
    {
        ParseError(Src(line)).ExitCode.Should().Be(exitCode);
    }
 
    // ======================= 10. ROBUSTNESS (FR8) =======================
 
    // Every input must end in a Netlist or a BenchError: never a hang,
    // an index/null exception, or any other unhandled crash
    [Theory]
    [InlineData("(((")]
    [InlineData(")))")]
    [InlineData("= = =")]
    [InlineData(",,,,")]
    [InlineData("y = AND(")]
    [InlineData("y = AND(a,")]
    [InlineData("y = AND")]
    [InlineData("y = (a, b)")]
    [InlineData("INPUT(")]
    [InlineData("OUTPUT")]
    [InlineData("vdd")]
    [InlineData("gnd = vdd")]
    [InlineData("DFF")]
    [InlineData("y = DFF")]
    [InlineData("NAND NAND NAND")]
    [InlineData("INPUT(a)\n\0\n")]
    [InlineData("\0")]
    [InlineData("@")]
    public void TestHostileInputNeverHangsOrCrashes(string input)
    {
        var ex = Record.Exception(() => Parse(input));
        (ex == null || ex is BenchError).Should()
            .BeTrue($"parser failed badly on {input.Replace("\0", "\\0")}: {ex}");
    }
 
    [Fact]
    public void TestSameInputGivesSameOutput()
    {
        string input = Src("INPUT(a)", "INPUT(b)", "y = NAND(a, b)", "OUTPUT(y)");
        var first = Parse(input);
        var second = Parse(input);
        Names(first.Inputs).Should().Equal(Names(second.Inputs));
        first.Gates.Select(g => $"{g.Output}={g.Type}({string.Join(",", g.Inputs)})").Should()
            .Equal(second.Gates.Select(g => $"{g.Output}={g.Type}({string.Join(",", g.Inputs)})"));
    }
 
    // Biggest ISCAS'85 circuit is ~3.5k gates; 50k should be near-instant
    [Fact]
    public void TestLargeFileFinishesQuickly()
    {
        const int n = 50_000;
        var sb = new System.Text.StringBuilder("INPUT(G0)\nINPUT(G1)\n");
        for (int i = 2; i <= n; i++)
            sb.Append($"G{i} = NAND(G{i - 1}, G{i - 2})\n");
        sb.Append($"OUTPUT(G{n})\n");
 
        var nl = Parse(sb.ToString(), timeoutMs: 5000);
        Logic(nl).Should().HaveCount(n - 1);
        Logic(nl)[^1].Line.Should().Be(n + 1);
    }
 
    [Fact]
    public void TestVeryWideGate()
    {
        var inputs = Enumerable.Range(0, 10_000).Select(i => $"x{i}").ToArray();
        var nl = Parse(Src($"y = AND({string.Join(", ", inputs)})"));
        Logic(nl)[0].Inputs.Should().HaveCount(10_000);
    }
 
    // Lines are recorded on gates and declarations for the builder's errors
    [Fact]
    public void TestStatementsRememberTheirLine()
    {
        var nl = Parse("# hdr\nINPUT(a)\n\ny = NOT(a)\nOUTPUT(y)\n");
        nl.Inputs[0].Line.Should().Be(2);
        Logic(nl)[0].Line.Should().Be(4);
        nl.Outputs[0].Line.Should().Be(5);
    }
    
    // ======================= VDD / GND GATES =======================

    [Theory]
    [InlineData("vdd", GateType.VDD, Tied.VDD)]
    [InlineData("VDD", GateType.VDD, Tied.VDD)]
    [InlineData("gnd", GateType.GND, Tied.GND)]
    [InlineData("Gnd", GateType.GND, Tied.GND)]
    public void TestConstantBecomesAGate(string keyword, GateType type, string name)
    {
        var nl = Parse(Src("INPUT(a)", $"y = AND(a, {keyword})"));

        var constant = nl.Gates.Should().ContainSingle(g => g.Type == type).Which;
        constant.Output.Should().Be(name);
        constant.Inputs.Should().BeEmpty();
        constant.Line.Should().Be(2);
    }

    [Fact]
    public void TestRepeatedConstantsGiveOneGateEach()
    {
        var nl = Parse(Src(
            "y = AND(vdd, VDD)",
            "z = OR(gnd, a)",
            "w = XOR(vdd, gnd)"));

        nl.Gates.Where(g => g.Type == GateType.VDD)
            .Should().ContainSingle().Which.Line.Should().Be(1);
        nl.Gates.Where(g => g.Type == GateType.GND)
            .Should().ContainSingle().Which.Line.Should().Be(2);
        nl.Gates.Should().HaveCount(5);   // 3 logic gates + 2 constants
    }

    [Fact]
    public void TestNoConstantGatesWhenUnused()
    {
        var nl = Parse(Src("INPUT(a)", "y = NOT(a)"));
        nl.Gates.Should().NotContain(g => g.Type == GateType.VDD || g.Type == GateType.GND);
    }

    // Constants are not primary inputs, so they take no vector bit
    [Fact]
    public void TestConstantsAreNotInputs()
    {
        var nl = Parse(Src("INPUT(a)", "y = AND(a, vdd)", "z = OR(a, gnd)"));
        Names(nl.Inputs).Should().Equal("a");
    }

    // The flags and gates must not carry over to the next parse
    [Fact]
    public void TestConstantsDoNotLeakBetweenParses()
    {
        var parser = new Parser();
        Netlist Run(string source)
        {
            var scanner = new Scanner();
            scanner.StartScanning(source);
            return parser.Parse(scanner.Tokens);
        }

        Run("y = AND(vdd, gnd)\n");
        var second = Run("y = AND(a, b)\n");

        second.UsesVdd.Should().BeFalse();
        second.UsesGnd.Should().BeFalse();
        second.Gates.Should().ContainSingle();
    }
}