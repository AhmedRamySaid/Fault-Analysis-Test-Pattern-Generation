using FATAG.FaultList;
using FATAG.Parsing;
using FATAG.Reporting;
using FATAG.Shared;
using FATAG.Simulation;
using FluentAssertions;

namespace FATAG_Tests.tests;

// The one-pattern Simulator is the reference: both must agree on every pattern and fault.
public class ParallelSimulatorTester
{
    // Every gate type, 3-input gates, constants, forward references,
    // outputs that also feed gates, and an input that is an output
    private const string AllGates = """
        INPUT(a)
        INPUT(b)
        INPUT(c)
        INPUT(d)
        OUTPUT(a)
        OUTPUT(p)
        OUTPUT(q)
        OUTPUT(r)
        OUTPUT(s)
        p = NAND(n1, n2, c)
        q = XNOR(p, n3, d)
        r = NOR(n4, n1, gnd)
        s = BUFF(n5)
        n1 = AND(a, b, vdd)
        n2 = OR(b, c, d)
        n3 = XOR(a, n2, c)
        n4 = NOT(q)
        n5 = AND(n4, n3)
        """;

    private static Circuit Build() => ParserFrontend.GenerateCircuit(AllGates);

    private static List<Fault> Faults(Circuit circuit) =>
        new FaultListGenerator().Generate(circuit).OfType<Fault>().ToList();

    private static List<State[]> RandomPatterns(Circuit circuit, int count)
    {
        var random = new Random(1);
        return Enumerable.Range(0, count)
            .Select(_ => circuit.Inputs.Select(_ => random.Next(2) == 1 ? State.High : State.Low).ToArray())
            .ToList();
    }

    private static List<int> SerialDetections(Circuit circuit, List<State[]> patterns, Fault fault)
    {
        var simulator = new Simulator(circuit);
        var finder = new TestPatternFinder(circuit, []);
        return Enumerable.Range(0, patterns.Count)
            .Where(k => !finder.FindOutputs(simulator.Simulate(patterns[k]))
                .SequenceEqual(finder.FindOutputs(simulator.SimulateFault(patterns[k], fault))))
            .ToList();
    }

    [Fact]
    public void TestGoodValuesMatchTheSerialSimulator()
    {
        var circuit = Build();
        var patterns = RandomPatterns(circuit, 64);
        var parallel = new ParallelSimulator(circuit);
        ulong[] words = parallel.Simulate(parallel.Pack(patterns, 0));

        for (int k = 0; k < patterns.Count; k++)
        {
            State[] serial = new Simulator(circuit).Simulate(patterns[k]);
            foreach (Net net in circuit.Nets)
                ((words[net.Id] >> k & 1) == 1).Should()
                    .Be(serial[net.StemLine.Id] == State.High, $"{net.Name} in pattern {k}");
        }
    }

    // Counts around the batch size check the padding bits and the batch offsets
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(150)]
    public void TestDetectionsMatchTheSerialSimulator(int count)
    {
        var circuit = Build();
        var faults = Faults(circuit);
        var patterns = RandomPatterns(circuit, count);
        var finder = new TestPatternFinder(circuit, []);

        var all = finder.FindDetections(patterns, faults, all: true);
        var first = finder.FindDetections(patterns, faults, all: false);

        for (int j = 0; j < faults.Count; j++)
        {
            var expected = SerialDetections(circuit, patterns, faults[j]);
            all[j].Should().Equal(expected, faults[j].ToString());
            first[j].Should().Equal(expected.Take(1), faults[j].ToString());
        }
    }

    // More than 63 faults, so they need several words
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TestParallelFaultMatchesTheSerialSimulator(bool all)
    {
        var circuit = Build();
        var faults = Faults(circuit);
        faults.Count.Should().BeGreaterThan(ParallelFaultSimulator.FaultsPerWord);
        var patterns = RandomPatterns(circuit, 40);

        var parallel = new ParallelFaultSimulator(circuit).FindDetections(patterns, faults, all);
        var serial = new TestPatternFinder(circuit, []).FindDetectionsSerial(patterns, faults, all);

        for (int j = 0; j < faults.Count; j++)
        {
            var expected = SerialDetections(circuit, patterns, faults[j]);
            if (!all) expected = expected.Take(1).ToList();
            parallel[j].Should().Equal(expected, faults[j].ToString());
            serial[j].Should().Equal(expected, faults[j].ToString());
        }
    }

    // timeLimit 0: no time left, so nothing may be thrown away
    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(0)]
    public void TestCompactionKeepsEveryDetection(int timeLimit)
    {
        var circuit = Build();
        var faults = Faults(circuit);
        var patterns = RandomPatterns(circuit, 150);
        var finder = new TestPatternFinder(circuit, []);
        var detections = finder.FindDetections(patterns, faults, all: false);
        var results = faults.Select((fault, j) => new FaultResult(fault,
            detections[j].Count > 0 ? FaultStatus.Detected : FaultStatus.Undetectable, detections[j])).ToList();

        var (compacted, updated) = finder.CompactTestPatterns(patterns, results, timeLimit);

        if (timeLimit == 0) compacted.Should().HaveCount(patterns.Count);
        else compacted.Count.Should().BeLessThan(patterns.Count);

        for (int j = 0; j < faults.Count; j++)
        {
            updated[j].Status.Should().Be(results[j].Status);
            if (updated[j].Status == FaultStatus.Detected)
                SerialDetections(circuit, compacted, faults[j]).Should().Contain(updated[j].Vectors[0]);
        }
    }
}
