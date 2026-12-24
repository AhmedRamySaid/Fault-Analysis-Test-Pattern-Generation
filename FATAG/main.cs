using FATAG.FaultList;
using FATAG.Parsing;
using FATAG.Shared;
using FATAG.Simulation;
using Google.OrTools.Sat;

namespace FATAG
{
    public class Program
    {
        public static void Main(string[] args)
        {
            String code = """
                          # c17.bench
                          INPUT(G1gat)
                          INPUT(G2gat)
                          INPUT(G3gat)
                          INPUT(G6gat)
                          INPUT(G7gat)
                          OUTPUT(G22gat)
                          OUTPUT(G23gat)
                          G10gat = NAND(G1gat, G3gat)
                          G11gat = NAND(G3gat, G6gat)
                          G16gat = NAND(G2gat, G11gat)
                          G19gat = NAND(G11gat, G7gat)
                          G22gat = NAND(G10gat, G16gat)
                          G23gat = NAND(G16gat, G19gat)
                          """;
            
            Circuit circuit = ParserFrontend.GenerateCircuit(code);
            
            foreach (Net net in circuit.Nets) Console.WriteLine(net);
            Console.WriteLine();
            foreach (Line line in circuit.Lines) Console.WriteLine(line);
            Console.WriteLine();
            
            FaultListGenerator faultGenerator = new FaultListGenerator();
            List<Fault?> faults = faultGenerator.Generate(circuit);
            foreach (Fault? fault in faults) Console.WriteLine(fault?.ToString() ?? "null");
            Console.WriteLine(faults.Count);
            Console.WriteLine();
            
            FaultCollapser faultCollapser = new FaultCollapser();
            List<Fault?> collapsedFaults = faultCollapser.CollapseFaultList(faults, circuit);
            foreach (Fault? fault in collapsedFaults) Console.WriteLine(fault?.ToString() ?? "null");
            Console.WriteLine(collapsedFaults.Count);
            Console.WriteLine();

            State[] inputs = { State.Low, State.Low, State.Low, State.Low, State.Low };
            Simulator simulator = new Simulator(circuit);
            State[] values = simulator.Simulate(inputs);
            foreach (State state in values) Console.WriteLine(state);
            Console.WriteLine();

            Fault? stuck = faults[11 * 2];
            if (stuck == null) throw new Exception();
            values = simulator.SimulateFault(inputs, stuck);
            foreach (State state in values) Console.WriteLine(state);
            Console.WriteLine();

            (CpSolverStatus Status, State[]? Vector) =
                ATPG.FindTest(circuit, stuck);
            System.Console.WriteLine(Status);
            if (Vector == null)
                foreach(State state in Vector) Console.WriteLine(state);
        }
    }
}