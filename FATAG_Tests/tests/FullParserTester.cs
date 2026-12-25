using FATAG.Parsing;
using FATAG.Shared;
using FluentAssertions;

namespace FATAG_Tests.tests;

// Source text -> Scanner -> Parser -> SemanticAnalyzer -> Circuit
public class FullParserTester
{
    private static string Src(params string[] lines) => string.Join("\n", lines) + "\n";

    private static Circuit Build(params string[] lines)
    {
        var c = ParserFrontend.GenerateCircuit(Src(lines));
        CheckInvariants(c);
        return c;
    }

    private static Net N(Circuit c, string name) => c.Nets.Single(n => n.Name == name);

    // Rules every circuit must satisfy
    private static void CheckInvariants(Circuit c)
    {
        c.Nets.Select(n => n.Id).Should().Equal(Enumerable.Range(0, c.Nets.Count));
        c.Lines.Select(l => l.Id).Should().Equal(Enumerable.Range(0, c.Lines.Count));
        c.Lines.Count.Should().Be(c.Nets.Count + c.Nets.Sum(n => n.BranchLines.Count));

        c.NetsByLevel.Should().HaveCount(c.Nets.Count);
        c.NetsByLevel.Select(n => n.Level).Should().BeInAscendingOrder();

        foreach (var net in c.Nets)
        {
            net.StemLine.SourceNet.Should().BeSameAs(net);
            net.BranchLines.Should().OnlyContain(b => b.SourceNet == net);
            net.BranchLines.Count.Should().NotBe(1, $"{net.Name}: one destination needs no branch");

            for (int pin = 0; pin < net.InputLines.Length; pin++)
            {
                Line line = net.InputLines[pin];
                line.DestinationNet.Should().BeSameAs(net);
                line.Pin.Should().Be(pin);
                c.Lines[line.Id].Should().BeSameAs(line);
            }

            int expected = net.InputLines.Length == 0
                ? 0
                : 1 + net.InputLines.Max(l => l.SourceNet.Level);
            net.Level.Should().Be(expected, $"level of {net.Name}");
        }
    }

    private static BenchError Fails(string code, params string[] lines)
    {
        var ex = Record.Exception(() => ParserFrontend.GenerateCircuit(Src(lines)));
        var error = ex.Should().BeOfType<BenchError>().Which;
        error.Code.Should().Be(code, Src(lines));
        return error;
    }

    private static readonly string[] C17 =
    {
        "INPUT(G1)", "INPUT(G2)", "INPUT(G3)", "INPUT(G6)", "INPUT(G7)",
        "OUTPUT(G22)", "OUTPUT(G23)",
        "G10 = NAND(G1, G3)", "G11 = NAND(G3, G6)", "G16 = NAND(G2, G11)",
        "G19 = NAND(G11, G7)", "G22 = NAND(G10, G16)", "G23 = NAND(G16, G19)"
    };

    // ======================= STRUCTURE =======================

    [Fact]
    public void TestC17Counts()
    {
        var c = Build(C17);
        c.Nets.Should().HaveCount(11);
        c.Lines.Should().HaveCount(17);
        c.Nets.Max(n => n.Level).Should().Be(3);
        c.Inputs.Select(n => n.Name).Should().Equal("G1", "G2", "G3", "G6", "G7");
        c.Nets.Where(n => n.IsOutput).Select(n => n.Name).Should().BeEquivalentTo("G22", "G23");
        c.Nets.Where(n => n.BranchLines.Count > 0).Select(n => n.Name)
            .Should().BeEquivalentTo("G3", "G11", "G16");
    }

    [Fact]
    public void TestSingleDestinationUsesTheStem()
    {
        var c = Build("INPUT(a)", "OUTPUT(y)", "y = NOT(a)");
        N(c, "y").InputLines[0].Should().BeSameAs(N(c, "a").StemLine);
        N(c, "y").StemLine.DestinationNet.Should().BeNull();
        c.Lines.Should().HaveCount(2);
    }

    [Fact]
    public void TestOutputThatAlsoFeedsAGateGetsATap()
    {
        var c = Build("INPUT(a)", "OUTPUT(a)", "OUTPUT(y)", "y = NOT(a)");
        var a = N(c, "a");
        a.StemLine.DestinationNet.Should().BeNull();
        a.BranchLines.Should().HaveCount(2);
        a.BranchLines.Should().ContainSingle(b => b.DestinationNet == null);
    }

    [Fact]
    public void TestSameNetTwiceMakesTwoBranches()
    {
        var c = Build("INPUT(a)", "OUTPUT(y)", "y = AND(a, a)");
        N(c, "a").BranchLines.Should().HaveCount(2);
        N(c, "y").InputLines.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void TestUnusedInputStillHasAStem()
    {
        var c = Build("INPUT(a)", "INPUT(b)", "OUTPUT(y)", "y = NOT(a)");
        N(c, "b").StemLine.DestinationNet.Should().BeNull();
        c.Inputs.Should().HaveCount(2);
    }

    [Fact]
    public void TestForwardReferencesAndInputOrder()
    {
        var c = Build("OUTPUT(y)", "y = AND(x, b)", "x = NOT(a)", "INPUT(b)", "INPUT(a)");
        c.Inputs.Select(n => n.Name).Should().Equal("b", "a");
        N(c, "y").InputLines.Select(l => l.SourceNet.Name).Should().Equal("x", "b");
        N(c, "y").Level.Should().Be(2);
    }

    [Fact]
    public void TestNamesAreCaseSensitive()
    {
        var c = Build("INPUT(a)", "INPUT(A)", "OUTPUT(y)", "y = AND(a, A)");
        c.Inputs.Should().HaveCount(2);
    }

    [Fact]
    public void TestConstants()
    {
        var c = Build("INPUT(a)", "OUTPUT(y)", "OUTPUT(z)", "y = AND(a, vdd)", "z = OR(vdd, gnd)");
        N(c, Tied.VDD).Type.Should().Be(GateType.VDD);
        N(c, Tied.VDD).BranchLines.Should().HaveCount(2);
        N(c, Tied.GND).Level.Should().Be(0);
        c.Inputs.Select(n => n.Name).Should().Equal("a");
    }

    [Fact]
    public void TestDeepChainDoesNotOverflow()
    {
        var lines = new List<string> { "INPUT(n0)", "OUTPUT(n50000)" };
        for (int i = 1; i <= 50000; i++) lines.Add($"n{i} = NOT(n{i - 1})");
        Build(lines.ToArray()).Nets.Max(n => n.Level).Should().Be(50000);
    }

    // ======================= SYNTAX ERRORS =======================

    [Theory]
    [InlineData("y = AND(a, @b)")]
    [InlineData("y = AND(a, b);")]
    [InlineData("y-1 = AND(a, b)")]
    public void TestIllegalCharacterIsAnError(string gate)
    {
        Fails("E02", "INPUT(a)", "INPUT(b)", "OUTPUT(y)", gate).Line.Should().Be(4);
    }

    [Theory]
    [InlineData("y = FOO(a)", "E01")]
    [InlineData("y = AND(a,", "E02")]
    [InlineData("y = NOT(a, a)", "E03")]
    [InlineData("y = DFF(a)", "E10")]
    public void TestSyntaxErrorsComeThrough(string bad, string code)
    {
        var error = Fails(code, "INPUT(a)", "OUTPUT(y)", bad);
        error.Line.Should().Be(3);
        error.ExitCode.Should().Be(2);
    }

    // ======================= SEMANTIC ERRORS =======================

    [Theory]
    [InlineData("y = BUFF(a)")]    // two gates
    [InlineData("a = NOT(y)")]     // gate drives an INPUT
    public void TestDuplicateDriver(string extra)
    {
        var error = Fails("E04", "INPUT(a)", "OUTPUT(y)", "y = NOT(a)", extra);
        error.Line.Should().Be(4);
        error.ExitCode.Should().Be(3);
    }

    [Fact]
    public void TestUndrivenNet()
    {
        Fails("E05", "INPUT(a)", "OUTPUT(y)", "y = AND(a, ghost)").Line.Should().Be(3);
    }

    [Fact]
    public void TestOutputOfMissingNet()
    {
        Fails("E06", "INPUT(a)", "OUTPUT(ghost)", "OUTPUT(y)", "y = NOT(a)").Line.Should().Be(2);
    }

    [Theory]
    [InlineData("y = AND(a, y)")]
    [InlineData("y = AND(a, x)\nx = NOT(y)")]
    [InlineData("y = AND(a, x)\nx = NOT(w)\nw = BUFF(y)")]
    public void TestCombinationalLoop(string loop)
    {
        var error = Fails("E07", "INPUT(a)", "OUTPUT(y)", loop);
        error.Line.Should().BeInRange(3, 2 + loop.Split('\n').Length);
    }

    // The reported line must be on the loop, not merely downstream of it
    [Fact]
    public void TestLoopLineSkipsDownstreamGates()
    {
        Fails("E07", "INPUT(a)", "OUTPUT(z)", "z = NOT(y)", "y = AND(a, y)").Line.Should().Be(4);
    }

    [Theory]
    [InlineData("INPUT(a)")]
    [InlineData("OUTPUT(y)")]
    public void TestDuplicateDeclaration(string again)
    {
        Fails("E08", "INPUT(a)", "OUTPUT(y)", "y = NOT(a)", again).Line.Should().Be(4);
    }

    [Theory]
    [InlineData("")]
    [InlineData("INPUT(a)")]
    [InlineData("y = AND(vdd, gnd)\nOUTPUT(y)")]
    public void TestMissingInputsOrOutputs(string source)
    {
        Fails("E09", source).Line.Should().Be(0);
    }

    [Fact]
    public void TestNoStateCarriesBetweenBuilds()
    {
        Build(C17);
        Build(C17).Nets.Should().HaveCount(11);
    }
}