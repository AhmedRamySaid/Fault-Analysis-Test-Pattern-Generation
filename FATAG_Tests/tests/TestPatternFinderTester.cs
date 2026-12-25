using FATAG.FaultList;
using FATAG.Parsing;
using FATAG.Shared;
using FATAG.Simulation;
using FluentAssertions;

namespace FATAG_Tests.tests;

public class TestPatternFinderTester
{
    // y is an output and also feeds z, so it has a PO tap and a branch into z.
    // Only the branch into z is stuck at 0.
    [Theory]
    [InlineData(State.Low, false)]   // c = 0: z is 0 either way
    [InlineData(State.High, true)]
    public void TestBranchFaultIsOnlySeenAtRealOutputs(State c, bool detected)
    {
        var circuit = ParserFrontend.GenerateCircuit(
            "INPUT(a)\nINPUT(b)\nINPUT(c)\nOUTPUT(y)\nOUTPUT(z)\ny = AND(a, b)\nz = AND(y, c)\n");
        var y = circuit.Nets.Single(n => n.Name == "y");
        var branchIntoZ = y.BranchLines.Single(l => l.DestinationNet != null);
        var fault = new Fault(branchIntoZ, State.Low);

        var simulator = new Simulator(circuit);
        var finder = new TestPatternFinder(circuit, []);
        State[] inputs = [State.High, State.High, c];

        var good = finder.FindOutputs(simulator.Simulate(inputs));
        var bad = finder.FindOutputs(simulator.SimulateFault(inputs, fault));

        good.SequenceEqual(bad).Should().Be(!detected);
    }
}