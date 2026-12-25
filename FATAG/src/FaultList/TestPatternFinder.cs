using System.Diagnostics;
using FATAG.Reporting;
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

        public (List<State[]> Patterns, List<FaultResult> Results) 
            FindTestPatterns(List<Fault> faults, List<State[]> seeds, int timeLimit, 
                int seed = 1, int maxIterations = 1000)
        {
            var patterns = new List<State[]>();
            var results = new List<FaultResult>();
            List<Fault?> remaining = faults.ToList<Fault?>(); // copy that we can null out
            
            foreach (State[] seedVector in seeds)
            {
                State[] golden = FindOutputs(simulator.Simulate(seedVector));
                int index = patterns.Count;
                bool useful = false;

                for (int j = 0; j < remaining.Count; j++)
                {
                    Fault? fault = remaining[j];
                    if (fault == null) continue;

                    State[] faulty = FindOutputs(simulator.SimulateFault(seedVector, fault));
                    if (golden.SequenceEqual(faulty)) continue;

                    results.Add(new FaultResult(fault, FaultStatus.Detected, new[] { index }));
                    remaining[j] = null;
                    useful = true;
                }
                if (useful) patterns.Add(seedVector);
            }
            
            for (int i = 0; i < remaining.Count; i++)
            {
                Fault? fault = remaining[i];
                if (fault == null) continue;          // already detected by an earlier pattern
                
                // add a parameter: int timeLimit
                var process = Process.GetCurrentProcess();

                // inside the for loop, after the null check
                process.Refresh();                        // re-read the CPU time
                if (process.TotalProcessorTime.TotalSeconds >= timeLimit)
                {
                    results.Add(new FaultResult(fault, FaultStatus.Aborted, Array.Empty<int>()));
                    continue;
                }
                
                var (status, pattern) = ATPG.FindTest(circuit, fault, seed, maxIterations);

                if (status == CpSolverStatus.Infeasible)
                {
                    results.Add(new FaultResult(fault, FaultStatus.Undetectable, Array.Empty<int>()));
                }
                else if (status == CpSolverStatus.Unknown)
                {
                    results.Add(new FaultResult(fault, FaultStatus.Aborted, Array.Empty<int>()));
                }
                else if (status is CpSolverStatus.Feasible or CpSolverStatus.Optimal)
                {
                    int index = patterns.Count;
                    patterns.Add(pattern!);
                    results.Add(new FaultResult(fault, FaultStatus.Detected, new[] { index }));

                    State[] golden = FindOutputs(simulator.Simulate(pattern!));

                    for (int j = i + 1; j < remaining.Count; j++)
                    {
                        Fault? other = remaining[j];
                        if (other == null) continue;

                        State[] faulty = FindOutputs(simulator.SimulateFault(pattern!, other));
                        if (!golden.SequenceEqual(faulty))        // any output differs
                        {
                            results.Add(new FaultResult(other, FaultStatus.Detected, new[] { index }));
                            remaining[j] = null;
                        }
                    }
                }
                else throw new InvalidOperationException($"Solver returned {status}");
            }

            return (patterns, results);
        }

        public (List<State[]> Patterns, List<FaultResult> Results) CompactTestPatterns(
            List<State[]> patterns, List<FaultResult> results)
        {
            var compacted = new List<State[]>();
            var updated = results.ToList();
            var covered = new bool[results.Count];

            for (int i = patterns.Count - 1; i >= 0; i--)
            {
                State[] golden = FindOutputs(simulator.Simulate(patterns[i]));
                int newIndex = compacted.Count;      // where this pattern will go if kept
                bool needed = false;

                for (int j = 0; j < results.Count; j++)
                {
                    if (covered[j] || results[j].Status == FaultStatus.Undetectable) continue;

                    State[] faulty = FindOutputs(simulator.SimulateFault(patterns[i], results[j].Fault));
                    if (golden.SequenceEqual(faulty)) continue;

                    covered[j] = true;
                    needed = true;
                    updated[j] = results[j] with
                    {
                        Status = FaultStatus.Detected,
                        Vectors = new[] { newIndex }
                    };
                }

                if (needed) compacted.Add(patterns[i]);
            }

            return (compacted, updated);
        }

        public State[] FindOutputs(State[] outputs)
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