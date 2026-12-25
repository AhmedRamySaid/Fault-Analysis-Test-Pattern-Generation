using System.Diagnostics;
using System.Numerics;
using FATAG.Reporting;
using FATAG.Shared;
using FATAG.Simulation;
using Google.OrTools.Sat;

namespace FATAG.FaultList
{
    public class TestPatternFinder
    {
        private Circuit circuit;
        private ParallelSimulator simulator;
        private List<Line> outputLines;
        private List<Fault?> faults;
        private List<Fault?>? collapsedFaults;

        public TestPatternFinder(Circuit circuit, List<Fault?> faults)
        {
            this.circuit = circuit;
            this.faults = faults;
            simulator = new ParallelSimulator(circuit);
            outputLines = circuit.Lines
                .Where(line => line.SourceNet?.IsOutput == true && line.DestinationNet == null)
                .ToList();
        }

        public (List<State[]> Patterns, List<FaultResult> Results)
            FindTestPatterns(List<Fault> faults, List<State[]> seeds, int timeLimit,
                int seed = 1, int maxIterations = 1000)
        {
            var patterns = new List<State[]>();
            var results = new List<FaultResult>();
            List<Fault?> remaining = faults.ToList<Fault?>(); // copy that we can null out

            // Seed vectors: each fault goes to the first vector that detects it,
            // and vectors that are never first are dropped
            var firstDetected = FindDetections(seeds, faults, all: false);
            foreach (var group in Enumerable.Range(0, faults.Count)
                         .Where(j => firstDetected[j].Count > 0)
                         .GroupBy(j => firstDetected[j][0])
                         .OrderBy(g => g.Key))
            {
                foreach (int j in group)
                {
                    results.Add(new FaultResult(faults[j], FaultStatus.Detected, new[] { patterns.Count }));
                    remaining[j] = null;
                }
                patterns.Add(seeds[group.Key]);
            }

            for (int i = 0; i < remaining.Count; i++)
            {
                Fault? fault = remaining[i];
                if (fault == null) continue;          // already detected by an earlier pattern

                if (OutOfTime(timeLimit))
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

                    ulong[] good = simulator.Simulate(simulator.Pack([pattern!], 0));

                    for (int j = i + 1; j < remaining.Count; j++)
                    {
                        Fault? other = remaining[j];
                        if (other == null) continue;

                        if ((simulator.Detect(good, other) & ParallelSimulator.ValidBits(1)) != 0)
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

        // Reverse-order compaction: go through the patterns from last to first and keep
        // those that detect a fault no later pattern detects.
        // If time runs out, the patterns that were not checked yet are all kept.
        public (List<State[]> Patterns, List<FaultResult> Results) CompactTestPatterns(
            List<State[]> patterns, List<FaultResult> results, int timeLimit)
        {
            // keeper[j] = last pattern that detects fault j, or -1
            var keeper = Enumerable.Repeat(-1, results.Count).ToArray();
            int start = patterns.Count;   // patterns from here on have been checked

            while (start > 0 && !OutOfTime(timeLimit))
            {
                int count = Math.Min(ParallelSimulator.BatchSize, start);
                start -= count;
                ulong[] good = simulator.Simulate(simulator.Pack(patterns, start));

                for (int j = 0; j < results.Count; j++)
                {
                    if (keeper[j] >= 0 || results[j].Status == FaultStatus.Undetectable) continue;

                    ulong detected = simulator.Detect(good, results[j].Fault) & ParallelSimulator.ValidBits(count);
                    if (detected != 0) keeper[j] = start + BitOperations.Log2(detected);   // highest set bit
                }
            }

            // Out of time: faults not covered yet keep the pattern that first detected them
            for (int j = 0; j < results.Count; j++)
                if (keeper[j] < 0 && results[j].Status == FaultStatus.Detected)
                    keeper[j] = results[j].Vectors[0];

            var needed = keeper.Where(k => k >= 0).ToHashSet();
            var newIndex = new int[patterns.Count];
            var compacted = new List<State[]>();
            for (int k = patterns.Count - 1; k >= 0; k--)
            {
                if (k >= start && !needed.Contains(k)) continue;
                newIndex[k] = compacted.Count;
                compacted.Add(patterns[k]);
            }

            var updated = results.Select((result, j) => keeper[j] < 0 ? result : result with
            {
                Status = FaultStatus.Detected,
                Vectors = new[] { newIndex[keeper[j]] }
            }).ToList();

            return (compacted, updated);
        }

        // For each fault, the indices of the patterns that detect it: every one, or only the first
        public List<int>[] FindDetections(List<State[]> patterns, List<Fault> faults, bool all)
        {
            var detections = faults.Select(_ => new List<int>()).ToArray();

            for (int start = 0; start < patterns.Count; start += ParallelSimulator.BatchSize)
            {
                ulong valid = ParallelSimulator.ValidBits(patterns.Count - start);
                ulong[] good = simulator.Simulate(simulator.Pack(patterns, start));

                for (int j = 0; j < faults.Count; j++)
                {
                    if (!all && detections[j].Count > 0) continue;

                    ulong detected = simulator.Detect(good, faults[j]) & valid;
                    while (detected != 0)
                    {
                        detections[j].Add(start + BitOperations.TrailingZeroCount(detected));   // lowest set bit
                        if (!all) break;
                        detected &= detected - 1;   // clear it
                    }
                }
            }

            return detections;
        }

        // Same as FindDetections, one pattern and one fault at a time. Only used to compare run times.
        public List<int>[] FindDetectionsSerial(List<State[]> patterns, List<Fault> faults, bool all)
        {
            var serial = new Simulator(circuit);
            var good = patterns.Select(p => FindOutputs(serial.Simulate(p))).ToList();

            return faults.Select(fault =>
            {
                var detections = new List<int>();
                for (int k = 0; k < patterns.Count && (all || detections.Count == 0); k++)
                    if (!FindOutputs(serial.SimulateFault(patterns[k], fault)).SequenceEqual(good[k]))
                        detections.Add(k);
                return detections;
            }).ToArray();
        }

        private static bool OutOfTime(int timeLimit) =>
            Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds >= timeLimit;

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