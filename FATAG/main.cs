using System.Diagnostics;
using FATAG.FaultList;
using FATAG.Interfaces;
using FATAG.Parsing;
using FATAG.Reporting;
using FATAG.Shared;
using FATAG.Simulation;

namespace FATAG
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            try
            {
                Run(CliOptions.Parse(args));
                return 0;
            }
            catch (BenchError e)          // netlist errors: exit 2 or 3
            {
                Console.Error.WriteLine(e.ToString());
                return e.ExitCode;
            }
            catch (Exception e) when (e is UsageException or IOException
                                        or UnauthorizedAccessException or NotImplementedException)
            {
                Console.Error.WriteLine($"ERROR: {e.Message}");
                return 1;
            }
        }

        private static void Run(CliOptions options)
        {
            Circuit circuit = ParserFrontend.GenerateCircuit(File.ReadAllText(options.NetlistPath));

            List<Fault?> allFaults = BuildFaultList(circuit);
            List<Fault> evaluated = options.Collapse == CollapseMode.Equiv
                ? new FaultCollapser().CollapseFaultList(allFaults, circuit)
                : allFaults.OfType<Fault>().ToList();

            switch (options.Mode)
            {
                case RunMode.Atpg:
                    RunAtpg(options, circuit, allFaults, evaluated);
                    break;
                case RunMode.FaultSim:
                    RunFaultSim(options, circuit, allFaults, evaluated);
                    break;
            }
        }

        private static void RunAtpg(CliOptions options, Circuit circuit,
            List<Fault?> allFaults, List<Fault> evaluated)
        {
            List<State[]> startingInput;
            if (options.VectorsPath != null)
            {
                VectorFileReader vectorReader = new VectorFileReader();
                startingInput = vectorReader.Read(options.VectorsPath, circuit.Inputs.Count);
                vectorReader.FillUnknowns(startingInput, options.Fill, new Random(options.Seed));
            }
            else
            {
                startingInput = new List<State[]>();
            }

            
            var generator = new TestPatternFinder(circuit, allFaults);

            var (patterns, results) = generator.FindTestPatterns(
                evaluated, startingInput, options.TimeLimitSeconds, options.Seed, options.BacktrackLimit);
            var (compacted, finalResults) = generator.CompactTestPatterns(patterns, results);
            
            if (options.NoDrop)
            {
                var simulator = new Simulator(circuit);
                var golden = compacted.Select(p => generator.FindOutputs(simulator.Simulate(p))).ToList();

                finalResults = finalResults.Select(r => r.Status != FaultStatus.Detected ? r : r with
                {
                    Vectors = Enumerable.Range(0, compacted.Count)
                        .Where(v => !golden[v].SequenceEqual(
                            generator.FindOutputs(simulator.SimulateFault(compacted[v], r.Fault))))
                        .ToList()
                }).ToList();
            }
            var input = new ReportInput(
                NetlistName: Path.GetFileName(options.NetlistPath),
                Circuit: circuit,
                Uncollapsed: allFaults,
                Collapsed: evaluated,
                CollapseEnabled: options.Collapse == CollapseMode.Equiv,
                Results: finalResults,
                Vectors: compacted,
                Atpg: new AtpgInfo(
                    Algorithm: "SAT (CP-SAT)",
                    Seed: options.Seed,
                    BacktrackLimit: options.BacktrackLimit,
                    TimeLimit: options.TimeLimitSeconds,
                    PatternsBeforeCompaction: patterns.Count,
                    CpuSeconds: Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds));

            var (text, json) = ReportGenerator.Generate(input, DateTime.Now);
            Write(options.OutPath, text);
            Write(options.JsonPath, json);
        }
        
        private static void RunFaultSim(CliOptions options, Circuit circuit,
            List<Fault?> allFaults, List<Fault> evaluated)
        {
            var reader = new VectorFileReader();
            var vectors = reader.Read(options.VectorsPath!, circuit.Inputs.Count);
            reader.FillUnknowns(vectors, options.Fill, new Random(options.Seed));

            var simulator = new Simulator(circuit);
            var generator = new TestPatternFinder(circuit, allFaults); // for FindOutputs
            var detectedBy = evaluated.Select(_ => new List<int>()).ToList();

            for (int v = 0; v < vectors.Count; v++)
            {
                State[] golden = generator.FindOutputs(simulator.Simulate(vectors[v]));

                for (int f = 0; f < evaluated.Count; f++)
                {
                    if (!options.NoDrop && detectedBy[f].Count > 0) continue;

                    State[] faulty = generator.FindOutputs(
                        simulator.SimulateFault(vectors[v], evaluated[f]));
                    if (!golden.SequenceEqual(faulty)) detectedBy[f].Add(v);
                }
            }

            var results = evaluated.Select((fault, f) => new FaultResult(
                fault,
                detectedBy[f].Count > 0 ? FaultStatus.Detected : FaultStatus.Aborted,
                detectedBy[f])).ToList();

            var input = new ReportInput(
                Path.GetFileName(options.NetlistPath), circuit, allFaults, evaluated,
                options.Collapse == CollapseMode.Equiv, results, vectors,
                new AtpgInfo("fault simulation", options.Seed, options.BacktrackLimit,
                    options.TimeLimitSeconds, vectors.Count,
                    Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds));

            var (text, json) = ReportGenerator.Generate(input, DateTime.Now);
            Write(options.OutPath, text);
            Write(options.JsonPath, json);
        }

        // Index = line.Id * 2 (SA0), line.Id * 2 + 1 (SA1); null for tied lines
        private static List<Fault?> BuildFaultList(Circuit circuit)
        {
            var faults = new List<Fault?>();
            foreach (Line line in circuit.Lines.OrderBy(l => l.Id))
                foreach (State stuck in new[] { State.Low, State.High })
                    faults.Add(line.SourceNet.Type is GateType.VDD or GateType.GND
                        ? null
                        : new Fault(line, stuck));
            return faults;
        }

        private static void Write(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, content);
        }
    }
}