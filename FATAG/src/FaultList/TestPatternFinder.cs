using FATAG.Shared;
using FATAG.Simulation;
using Google.OrTools.Sat;

namespace FATAG.FaultList
{
    public class TestPatternFinder
    {
        private Circuit circuit;
        private Simulator simulator;
        private List<Line> outputLines;
        private List<Fault?> faults;
        private List<Fault?>? collapsedFaults;

        public TestPatternFinder(Circuit circuit, List<Fault?> faults)
        {
            this.circuit = circuit;
            this.faults = faults;
            simulator = new Simulator(circuit);
            outputLines = circuit.Lines
                .Where(line => line.SourceNet?.IsOutput == true)
                .ToList();
        }

        public List<State[]> FindTestPatterns(List<Fault?> collapsedFaults)
        {
            this.collapsedFaults = collapsedFaults;
            FaultCollapser faultCollapser = new FaultCollapser();
            collapsedFaults = faultCollapser.CollapseFaultList(faults, circuit);
            
            List<Fault?> collapsedFaultsBackup = collapsedFaults.ToList();
            
            List<State[]> testPatterns = new List<State[]>();
            
            for (int i = 0; i < collapsedFaultsBackup.Count; i++)
            {
                Fault? fault = collapsedFaultsBackup[i];
                if (fault == null) continue;
                
                (CpSolverStatus status, State[]? testPattern) =
                    ATPG.FindTest(circuit, fault);
                if (status == CpSolverStatus.Feasible || status == CpSolverStatus.Optimal)
                {
                    State[] outputs = simulator.Simulate(testPattern!);
                    State[] goldenOutput = FindOutputs(outputs);

                    for (int j = i + 1; j < collapsedFaultsBackup.Count; j++)
                    {
                        Fault? testedFault = collapsedFaultsBackup[j];
                        if (testedFault == null) continue;
                        
                        State[] faultyValues = 
                            simulator.SimulateFault(testPattern!, testedFault!);
                        State[] faultyOutput = FindOutputs(faultyValues);

                        for (int f = 0; f < faultyOutput.Length; f++)
                        {
                            if (goldenOutput[f] != faultyOutput[f])
                            {
                                collapsedFaultsBackup[j] = null;
                            }
                        }
                    }
                    testPatterns.Add(testPattern!);
                }
            }
            
            return testPatterns;
        }

        public List<State[]> CompactTestPatterns(List<State[]> inputPattern)
        {
            if (collapsedFaults == null) return new List<State[]>();
            List<Fault?> faults = collapsedFaults.ToList();
            List<State[]> compactedStates = new List<State[]>();
            bool needed;
            for (int i = inputPattern.Count - 1; i >= 0; i--)
            {
                needed = false;
                State[] outputs = simulator.Simulate(inputPattern[i]);
                State[] goldenOutput = FindOutputs(outputs);
                for (int j = 0; j < faults.Count; j++)
                {
                    Fault? fault = faults[j];
                    if (fault == null) continue;
                    
                    State[] faultyValues = simulator.SimulateFault(inputPattern[i], fault);
                    State[] faultyOutputs = FindOutputs(faultyValues);
                    
                    for (int k = 0; k < faultyOutputs.Length; k++)
                    {
                        if (goldenOutput[k] != faultyOutputs[k])
                        {
                            faults[j] = null;
                            needed = true;
                            break;
                        }
                    }
                }

                if (needed)
                {
                    compactedStates.Add(inputPattern[i]);
                }
            }

            return compactedStates;
        }

        private State[] FindOutputs(State[] outputs)
        {
            State[] goldenOutput = new State[outputLines.Count];
            int k = 0;
            foreach (Line line in outputLines)
            {
                goldenOutput[k++] = outputs[line.Id];
            }
            return goldenOutput;
        }
    }
}