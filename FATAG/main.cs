using FATAG.FaultList;
using FATAG.Parsing;
using FATAG.Shared;
using FATAG.Reporting;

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
            FaultListGenerator faultListGenerator = new FaultListGenerator();
            List<Fault?> faults = faultListGenerator.Generate(circuit);
            FaultCollapser faultCollapser = new FaultCollapser();
            List<Fault?> collapsedFaults = faultCollapser.CollapseFaultList(faults, circuit);
            
            TestPatternFinder patternFinder = new TestPatternFinder(circuit, faults);
            List<State[]> testPatterns = patternFinder.FindTestPatterns(collapsedFaults);
            List<State[]> compactedPatterns = patternFinder.CompactTestPatterns(testPatterns);
            
            var results = collapsedFaults
                .Select(f => new FaultResult(f, FaultStatus.Aborted, Array.Empty<int>()))
                .ToList();
            
            Console.WriteLine(compactedPatterns.Count);
            var input = new ReportInput(
                "c17.bench", circuit, faults!, collapsedFaults!, CollapseEnabled: true,
                results, Vectors: compactedPatterns,
                new AtpgInfo("SAT", Seed: 1, BacktrackLimit: 1000, TimeLimit: 60,
                    PatternsBeforeCompaction: testPatterns.Count, CpuSeconds: 0)
                );
            
            string netlistPath = Path.Combine("input", "c17.bench");
            string outputDir = "output";
            string name = Path.GetFileNameWithoutExtension(netlistPath);           // "c17"
            string textPath = Path.Combine(outputDir, $"{name}.report.txt");       // output\c17.report.txt
            string jsonPath = Path.Combine(outputDir, $"{name}.report.json");      // output\c17.report.json

            Directory.CreateDirectory(outputDir);

            var (text, json) = ReportGenerator.Generate(input, DateTime.Now);
            File.WriteAllText(textPath, text);     // not outputDir
            File.WriteAllText(jsonPath, json);     // not outputDir
        }
    }
}