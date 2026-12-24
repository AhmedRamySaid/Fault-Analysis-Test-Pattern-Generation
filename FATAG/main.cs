using FATAG.FaultList;
using FATAG.Parsing;
using FATAG.Shared;
using FATAG.Simulation;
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
            State[] inputs =
             {
                State.High,  // G1gat = 1
                State.Low,   // G2gat = 0
                State.High,  // G3gat = 1
                State.Low,   // G6gat = 0
                State.Low    // G7gat = 0
            };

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

            Simulator simulator = new Simulator(circuit);

            // Normal simulation
            State[] goodValues = simulator.Simulate(inputs);

            // Inject SA0 fault on the first primary input
            Fault fault1 = new Fault(
                circuit.Inputs[0].StemLine,
                State.Low
            );

            // Faulty simulation
            State[] faultyValues = simulator.SimulateFault(inputs, fault1);

            // Compare primary outputs
            foreach (Net net in circuit.Nets)
            {
                if (net.IsOutput)
                {
                    Console.WriteLine(
                        $"{net.Name}: " +
                        $"Good = {goodValues[net.StemLine.Id]}, " +
                        $"Faulty = {faultyValues[net.StemLine.Id]}"
                    );
                }
            }


        }
    }
}