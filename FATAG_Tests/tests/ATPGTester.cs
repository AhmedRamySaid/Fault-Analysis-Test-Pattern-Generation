using FATAG.FaultList;
using FATAG.Parsing;
using FATAG.Shared;
using FATAG.Simulation;
using FluentAssertions;
using Google.OrTools.Sat;

namespace FATAG_Tests.tests;

// Checks ATPG against brute force: on small circuits every input vector can be simulated.
public class ATPGTester
{
    private const string C17 = """
        INPUT(G1)
        INPUT(G2)
        INPUT(G3)
        INPUT(G6)
        INPUT(G7)
        OUTPUT(G22)
        OUTPUT(G23)
        G10 = NAND(G1, G3)
        G11 = NAND(G3, G6)
        G16 = NAND(G2, G11)
        G19 = NAND(G11, G7)
        G22 = NAND(G10, G16)
        G23 = NAND(G16, G19)
        """;

    // y is an output that also feeds other gates. z always equals a,
    // so the branch from y into z stuck at 0 is undetectable.
    private const string Redundant = """
        INPUT(a)
        INPUT(b)
        INPUT(c)
        OUTPUT(y)
        OUTPUT(z)
        OUTPUT(q)
        z = OR(a, y)
        q = XOR(y, c)
        y = AND(a, b)
        """;

    [Theory]
    [InlineData(C17, 0)]
    [InlineData(Redundant, 1)]
    public void TestEveryFaultMatchesBruteForce(string source, int expectedUndetectable)
    {
        var circuit = ParserFrontend.GenerateCircuit(source);
        var simulator = new Simulator(circuit);
        var finder = new TestPatternFinder(circuit, []);
        int undetectable = 0;

        bool Detects(State[] vector, Fault fault) =>
            !finder.FindOutputs(simulator.Simulate(vector))
                .SequenceEqual(finder.FindOutputs(simulator.SimulateFault(vector, fault)));

        foreach (Fault fault in new FaultListGenerator().Generate(circuit).OfType<Fault>())
        {
            var (status, vector) = ATPG.FindTest(circuit, fault);

            if (AllVectors(circuit.Inputs.Count).Any(v => Detects(v, fault)))
            {
                vector.Should().NotBeNull($"{fault} is detectable");
                Detects(vector!, fault).Should().BeTrue($"the vector must detect {fault}");
            }
            else
            {
                status.Should().Be(CpSolverStatus.Infeasible, $"{fault} is undetectable");
                undetectable++;
            }
        }

        undetectable.Should().Be(expectedUndetectable);
    }

    private static IEnumerable<State[]> AllVectors(int inputs) =>
        Enumerable.Range(0, 1 << inputs).Select(bits =>
            Enumerable.Range(0, inputs)
                .Select(i => (bits >> i & 1) == 1 ? State.High : State.Low)
                .ToArray());
}
