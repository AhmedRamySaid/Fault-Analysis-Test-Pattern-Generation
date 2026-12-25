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
            catch (Exception e) when (e is UsageException or IOException or UnauthorizedAccessException)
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
            var (compacted, finalResults) = generator.CompactTestPatterns(
                patterns, results, options.TimeLimitSeconds);
            
            if (options.NoDrop)
            {
                var detections = generator.FindDetections(
                    compacted, finalResults.Select(r => r.Fault).ToList(), all: true);
                finalResults = finalResults.Select((r, j) =>
                    r.Status == FaultStatus.Detected ? r with { Vectors = detections[j] } : r).ToList();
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

            // Same detections from all three, only the run time differs
            var generator = new TestPatternFinder(circuit, allFaults);
            var detectedBy = options.Sim switch
            {
                SimMethod.Serial => generator.FindDetectionsSerial(vectors, evaluated, all: options.NoDrop),
                SimMethod.ParallelFault => new ParallelFaultSimulator(circuit)
                    .FindDetections(vectors, evaluated, all: options.NoDrop),
                _ => generator.FindDetections(vectors, evaluated, all: options.NoDrop)
            };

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