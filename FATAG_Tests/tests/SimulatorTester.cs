using FATAG.Shared;       // GateType, Net, Line, Circuit
using FATAG.Simulation;   // Simulator
using FluentAssertions;

namespace FATAG_Tests.tests;

// Unit tests for the simulator alone: circuits are built by hand.
public class SimulatorUnitTester
{
    // Builds nets, stems, branches and levels the way the analyzer should
    private class TestCircuit
    {
        private readonly List<(string Name, GateType Type, string[] Sources)> _gates = new();
        private readonly HashSet<string> _outputs = new();

        public TestCircuit Input(params string[] names)
        {
            foreach (var n in names) _gates.Add((n, GateType.INPUT, Array.Empty<string>()));
            return this;
        }

        public TestCircuit Gate(string name, GateType type, params string[] sources)
        {
            _gates.Add((name, type, sources));
            return this;
        }

        public TestCircuit Output(params string[] names)
        {
            _outputs.UnionWith(names);
            return this;
        }

        public Circuit Build()
        {
            var ids = _gates.Select((g, i) => (g.Name, i)).ToDictionary(x => x.Name, x => x.i);
            var nets = _gates.Select((g, i) => new Net
            {
                Id = i, Name = g.Name, Type = g.Type,
                IsOutput = _outputs.Contains(g.Name),
                InputLines = new Line[g.Sources.Length]
            }).ToList();
            var lines = new List<Line>();

            Line AddLine(Net source, Net? destination, int pin)
            {
                var line = new Line { Id = lines.Count, SourceNet = source, DestinationNet = destination, Pin = pin };
                lines.Add(line);
                return line;
            }

            foreach (var net in nets)
            {
                var uses = _gates.SelectMany((g, sink) =>
                    g.Sources.Select((src, pin) => (src, sink, pin)))
                    .Where(u => u.src == net.Name).ToList();
                bool splits = uses.Count + (net.IsOutput ? 1 : 0) > 1;

                if (!splits && uses.Count == 1)
                {
                    net.StemLine = AddLine(net, nets[uses[0].sink], uses[0].pin);
                    nets[uses[0].sink].InputLines[uses[0].pin] = net.StemLine;
                    continue;
                }

                net.StemLine = AddLine(net, null, -1);
                if (!splits) continue;

                foreach (var (_, sink, pin) in uses)
                {
                    var branch = AddLine(net, nets[sink], pin);
                    net.BranchLines.Add(branch);
                    nets[sink].InputLines[pin] = branch;
                }
                if (net.IsOutput) net.BranchLines.Add(AddLine(net, null, -1));   // PO tap
            }

            var done = new HashSet<int>();
            int Level(int id)
            {
                if (!done.Add(id)) return nets[id].Level;
                var sources = _gates[id].Sources;
                return nets[id].Level = sources.Length == 0 ? 0 : 1 + sources.Max(s => Level(ids[s]));
            }
            foreach (var net in nets) Level(net.Id);

            return new Circuit
            {
                Nets = nets,
                NetsByLevel = nets.OrderBy(n => n.Level).ToList(),
                Lines = lines,
                Inputs = nets.Where(n => n.Type == GateType.INPUT).ToList()
            };
        }
    }

    private static State[] ToStates(string vector) => vector.Select(ch => ch switch
    {
        '0' => State.Low,
        '1' => State.High,
        _ => State.Unknown
    }).ToArray();

    // Assumes Simulate returns one State per line, indexed by Line.Id
    private static IReadOnlyDictionary<string, char> Run(Circuit c, string vector)
    {
        var values = new Simulator(c).Simulate(ToStates(vector));
        foreach (var net in c.Nets)
            foreach (var branch in net.BranchLines)
                values[branch.Id].Should().Be(values[net.StemLine.Id], $"branch of {net.Name}");
        return c.Nets.ToDictionary(n => n.Name, n => "01X"[(int)values[n.StemLine.Id]]);
    }

    private static Circuit C17() => new TestCircuit()
        .Input("G1", "G2", "G3", "G6", "G7")
        .Gate("G10", GateType.NAND, "G1", "G3")
        .Gate("G11", GateType.NAND, "G3", "G6")
        .Gate("G16", GateType.NAND, "G2", "G11")
        .Gate("G19", GateType.NAND, "G11", "G7")
        .Gate("G22", GateType.NAND, "G10", "G16")
        .Gate("G23", GateType.NAND, "G16", "G19")
        .Output("G22", "G23")
        .Build();
    
    private static Circuit C0() => new TestCircuit()
        .Input("A", "B", "C")
        .Gate("G1",  GateType.AND, "A", "B")
        .Gate("VDD", GateType.VDD)
        .Gate("GND", GateType.GND)
        .Gate("G2",  GateType.XOR, "G1", "GND")
        .Gate("Y",   GateType.AND, "G2", "VDD")
        .Output("Y")
        .Build();

    // Checks the helper itself (spec §4.2)
    [Fact]
    public void TestHelperBuildsSeventeenLinesForC17()
    {
        C17().Lines.Should().HaveCount(17);
    }

    [Theory]
    [InlineData("00000", "00")]
    [InlineData("10100", "10")]
    [InlineData("11111", "10")]
    [InlineData("XXXXX", "XX")]
    public void TestC17(string vector, string expected)
    {
        var v = Run(C17(), vector);
        $"{v["G22"]}{v["G23"]}".Should().Be(expected);
    }

    // Expected strings are for inputs 00, 01, 10, 11, 0X, 1X
    [Theory]
    [InlineData(GateType.AND, "00010X")]
    [InlineData(GateType.NAND, "11101X")]
    [InlineData(GateType.OR, "0111X1")]
    [InlineData(GateType.NOR, "1000X0")]
    [InlineData(GateType.XOR, "0110XX")]
    [InlineData(GateType.XNOR, "1001XX")]
    public void TestTwoInputGates(GateType type, string expected)
    {
        var c = new TestCircuit().Input("a", "b").Gate("y", type, "a", "b").Output("y").Build();
        var actual = new[] { "00", "01", "10", "11", "0X", "1X" }.Select(v => Run(c, v)["y"]);
        string.Concat(actual).Should().Be(expected);
    }

    [Theory]
    [InlineData(GateType.NOT, "10X")]
    [InlineData(GateType.BUFF, "01X")]
    public void TestOneInputGates(GateType type, string expected)
    {
        var c = new TestCircuit().Input("a").Gate("y", type, "a").Output("y").Build();
        string.Concat(new[] { "0", "1", "X" }.Select(v => Run(c, v)["y"])).Should().Be(expected);
    }

    // a feeds two gates and is also an output: every branch must carry its value
    [Theory]
    [InlineData("0", '1', '0')]
    [InlineData("1", '0', '1')]
    public void TestBranchesCarryTheStemValue(string vector, char x, char y)
    {
        var c = new TestCircuit().Input("a")
            .Gate("x", GateType.NOT, "a")
            .Gate("y", GateType.BUFF, "a")
            .Output("a", "x", "y").Build();

        var v = Run(c, vector);
        v["x"].Should().Be(x);
        v["y"].Should().Be(y);
    }

    [Theory]
    [InlineData("0", '0')]   // x must be computed before y reads it
    [InlineData("1", '1')]
    public void TestLevelOrderNotListOrder(string vector, char expected)
    {
        var c = new TestCircuit()
            .Gate("y", GateType.NOT, "x")
            .Gate("x", GateType.NOT, "a")
            .Input("a").Output("y").Build();

        Run(c, vector)["y"].Should().Be(expected);
    }

    // Same rule for the faulty circuit: n = 1 and b stuck at 1, so y = 1
    [Fact]
    public void TestFaultSimulationUsesLevelOrder()
    {
        var c = new TestCircuit()
            .Input("a", "b")
            .Gate("y", GateType.AND, "n", "b")
            .Gate("n", GateType.NOT, "a")
            .Output("y").Build();
        var b = c.Nets.Single(n => n.Name == "b");
        var y = c.Nets.Single(n => n.Name == "y");

        var values = new Simulator(c).SimulateFault(ToStates("00"), new Fault(b.StemLine, State.High));
        values[y.StemLine.Id].Should().Be(State.High);
    }

    [Fact]
    public void TestNoStateLeaksBetweenRuns()
    {
        var c = C17();
        var sim = new Simulator(c);
        sim.Simulate(ToStates("10100"));
        var second = sim.Simulate(ToStates("XXXXX"));
        var g22 = c.Nets.Single(n => n.Name == "G22");
        second[g22.StemLine.Id].Should().Be(State.Unknown);
    }

    [Theory]
    [InlineData("1010")]
    [InlineData("101000")]
    public void TestWrongInputCountIsRejected(string vector)
    {
        Action act = () => Run(C17(), vector);
        act.Should().Throw<ArgumentException>();
    }
    
    [Theory]
    [InlineData("111", '1')]
    [InlineData("110", '1')]
    [InlineData("101", '0')]
    [InlineData("011", '0')]
    [InlineData("000", '0')]
    [InlineData("11X", '1')]   // C is unused
    [InlineData("0XX", '0')]   // 0 controls the AND
    [InlineData("1XX", 'X')]
    public void TestC0(string vector, char expected)
    {
        Run(C0(), vector)["Y"].Should().Be(expected);
    }

    [Fact]
    public void TestConstantsIgnoreTheInputs()
    {
        var v = Run(C0(), "XXX");
        v["VDD"].Should().Be('1');
        v["GND"].Should().Be('0');
    }
}