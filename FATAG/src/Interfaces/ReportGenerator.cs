using System.Globalization;
using System.Text;
using System.Text.Json;
using FATAG.Shared;

namespace FATAG.Reporting
{
    public static class ReportGenerator
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static readonly GateType[] ReportedTypes =
        {
            GateType.AND, GateType.OR, GateType.NOT, GateType.NAND,
            GateType.NOR, GateType.XOR, GateType.XNOR, GateType.BUFF
        };

        private record Row(string Id, string Line, string Type, string[] Vectors, string Status);

        public static (string Text, string Json) Generate(ReportInput r, DateTime now)
        {
            var uncollapsed = r.Uncollapsed.Where(f => f != null).ToList();
            var collapsed = r.Collapsed.Where(f => f != null).ToList();
            var evaluated = r.CollapseEnabled ? collapsed : uncollapsed;
            var results = r.Results.OrderBy(x => x.Fault.Line.Id)
                                   .ThenBy(x => x.Fault.Type).ToList();

            if (results.Count != evaluated.Count)
                throw new InvalidOperationException("Results must cover the evaluated fault list");
            if (results.Any(x => x.Status == FaultStatus.Detected && x.Vectors.Count == 0))
                throw new InvalidOperationException("A detected fault has no detecting vector");

            // Tied nets are excluded from every count
            var nets = r.Circuit.Nets
                .Where(n => n.Type is not (GateType.VDD or GateType.GND)).ToList();
            var gates = nets.Where(n => n.Type != GateType.INPUT).ToList();

            var circuit = new List<(string Key, object Value)>
            {
                ("Primary inputs", r.Circuit.Inputs.Count),
                ("Primary outputs", nets.Count(n => n.IsOutput)),
                ("Gates", gates.Count),
                ("Gate types", string.Join(" ",
                    ReportedTypes.Select(t => $"{t}:{gates.Count(g => g.Type == t)}"))),
                ("Nets", nets.Count),
                ("Lines", nets.Sum(n => 1 + n.BranchLines.Count)),
                ("Levels (max depth)", nets.Count == 0 ? 0 : nets.Max(n => n.Level))
            };

            var faults = new List<(string Key, object Value)>
            {
                ("Uncollapsed faults", uncollapsed.Count),
                ("Uncollapsed SA0", uncollapsed.Count(f => f.Type == State.Low)),
                ("Uncollapsed SA1", uncollapsed.Count(f => f.Type == State.High)),
                ("Collapsing method", r.CollapseEnabled ? "equivalence" : "none"),
                ("Collapsed faults", evaluated.Count),
                ("Collapsed SA0", evaluated.Count(f => f.Type == State.Low)),
                ("Collapsed SA1", evaluated.Count(f => f.Type == State.High)),
                ("Evaluated list", r.CollapseEnabled ? "collapsed" : "uncollapsed")
            };

            int detected = results.Count(x => x.Status == FaultStatus.Detected);
            int undetectable = results.Count(x => x.Status == FaultStatus.Undetectable);
            var atpg = new List<(string Key, object Value)>
            {
                ("Algorithm", r.Atpg.Algorithm),
                ("Seed", r.Atpg.Seed),
                ("Backtrack limit", r.Atpg.BacktrackLimit),
                ("Time limit (s)", r.Atpg.TimeLimit),
                ("Patterns (before compaction)", r.Atpg.PatternsBeforeCompaction),
                ("Patterns (after compaction)", r.Vectors.Count),
                ("Faults detected", detected),
                ("Undetectable", undetectable),
                ("Aborted", results.Count - detected - undetectable),
                ("CPU time (s)", r.Atpg.CpuSeconds.ToString("F2", Inv))
            };

            var coverage = new List<(string Key, object Value)>
            {
                ("Fault coverage (FC)", Percent(detected, results.Count)),
                ("Test coverage (TC)", Percent(detected, results.Count - undetectable)),
                ("ATPG effectiveness (AE)", Percent(detected + undetectable, results.Count)),
                ("SA0 fault coverage", Coverage(results.Where(x => x.Fault.Type == State.Low))),
                ("SA1 fault coverage", Coverage(results.Where(x => x.Fault.Type == State.High))),
                ("Coverage by driver type", string.Join(" ", results
                    .GroupBy(x => DriverType(x.Fault.Line))
                    .OrderBy(g => g.Key == GateType.INPUT ? -1 : Array.IndexOf(ReportedTypes, g.Key))
                    .Select(g => $"{g.Key}:{Coverage(g)}"))),
                ("Coverage by level", string.Join(" ", results
                    .GroupBy(x => x.Fault.Line.SourceNet.Level)
                    .OrderBy(g => g.Key)
                    .Select(g => $"L{g.Key}:{Coverage(g)}")))
            };

            var vectors = r.Vectors.Select(v =>
                new string(v.Select(s => s == State.High ? '1' : '0').ToArray())).ToList();

            var table = results.Select((x, i) => new Row(
                $"F{i + 1:D3}",
                LineName(x.Fault.Line),
                x.Fault.Type == State.Low ? "SA0" : "SA1",
                x.Vectors.Select(v => $"v{v + 1:D3}").ToArray(),
                x.Status.ToString().ToLowerInvariant())).ToList();

            // ---------- text ----------
            var sb = new StringBuilder();
            void W(string s = "") => sb.Append(s).Append('\n');
            void Section(string title, List<(string Key, object Value)> rows)
            {
                W(title);
                foreach (var (key, value) in rows)
                    W($" {key} : {Convert.ToString(value, Inv)}");
                W();
            }

            string rule = new string('=', 53);
            W(rule);
            W(" FaTA-G Fault Analysis Report");
            W($" Netlist : {r.NetlistName}");
            W($" Date : {now.ToString("yyyy-MM-dd HH:mm", Inv)}");
            W(rule);
            Section("1. CIRCUIT STATISTICS", circuit);
            Section("2. FAULT LIST", faults);
            Section("3. TEST PATTERN GENERATION", atpg);
            Section("4. FAULT COVERAGE ANALYSIS", coverage);

            W("5. DETECTION TABLE (first detecting vector; optional)");
            W(" Fault id | Line | Type | Detecting vector(s)");
            foreach (var row in table)
                W($" {row.Id} | {row.Line} | {row.Type} | " +
                  (row.Vectors.Length > 0 ? string.Join(", ", row.Vectors) : "-"));
            W();

            W("APPENDIX A: TEST VECTORS");
            for (int i = 0; i < vectors.Count; i++) W($" v{i + 1:D3} {vectors[i]}");

            // ---------- JSON ----------
            static Dictionary<string, object> Obj(List<(string Key, object Value)> rows) =>
                rows.ToDictionary(x => x.Key, x => x.Value);

            string json = JsonSerializer.Serialize(new
            {
                circuit = Obj(circuit),
                faults = Obj(faults),
                atpg = Obj(atpg),
                coverage = Obj(coverage),
                detection_table = table,
                vectors
            }, new JsonSerializerOptions { WriteIndented = true });

            return (sb.ToString(), json);
        }

        // decimal + AwayFromZero = round half up
        private static string Percent(int part, int whole) =>
            whole == 0 ? "N/A"
            : Math.Round(100m * part / whole, 2, MidpointRounding.AwayFromZero)
                  .ToString("F2", Inv) + "%";

        private static string Coverage(IEnumerable<FaultResult> set)
        {
            var list = set.ToList();
            return Percent(list.Count(x => x.Status == FaultStatus.Detected), list.Count);
        }

        // Stem: the driving gate. Branch: the gate it feeds (PO tap: the driver).
        private static GateType DriverType(Line line) =>
            line == line.SourceNet.StemLine || line.DestinationNet == null
                ? line.SourceNet.Type
                : line.DestinationNet.Type;

        private static string LineName(Line line)
        {
            if (line == line.SourceNet.StemLine) return line.SourceNet.Name;
            if (line.DestinationNet == null) return $"{line.SourceNet.Name}->PO";

            var dest = line.DestinationNet;
            bool twice = dest.InputLines.Count(l => l.SourceNet == line.SourceNet) > 1;
            return $"{line.SourceNet.Name}->{dest.Name}" + (twice ? $".{line.Pin + 1}" : "");
        }
    }
}