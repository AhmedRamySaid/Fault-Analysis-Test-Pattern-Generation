using System.Collections.Generic;
using System.Linq;
using FATAG.Shared;

namespace FATAG.Parsing
{
    // Netlist -> Circuit: checks E04-E09, then builds nets, lines and levels.
    public class SemanticAnalyzer
    {
        public Circuit Analyze(Netlist nl)
        {
            CheckDuplicateDecls(nl.Inputs, "INPUT");    // E08 (before E04)
            CheckDuplicateDecls(nl.Outputs, "OUTPUT");

            // One net per gate (INPUT, VDD and GND are gates too)
            var circuit = new Circuit();
            var byName = new Dictionary<string, Net>();   // case-sensitive

            foreach (Gate g in nl.Gates)
            {
                var net = new Net { Id = circuit.Nets.Count, Name = g.Output, Type = g.Type };
                if (!byName.TryAdd(g.Output, net))
                    throw new BenchError("E04", g.Line, $"net '{g.Output}' has more than one driver");
                circuit.Nets.Add(net);
            }

            // uses[n] = every gate pin that net n drives
            var uses = circuit.Nets.Select(_ => new List<(Net Sink, int Pin)>()).ToList();

            foreach (Gate g in nl.Gates)
            {
                Net sink = byName[g.Output];
                sink.InputLines = new Line[g.Inputs.Count];

                for (int pin = 0; pin < g.Inputs.Count; pin++)
                {
                    if (!byName.TryGetValue(g.Inputs[pin], out var source))
                        throw new BenchError("E05", g.Line, $"net '{g.Inputs[pin]}' is never driven");
                    uses[source.Id].Add((sink, pin));
                }
            }

            foreach (Decl d in nl.Outputs)
            {
                if (!byName.TryGetValue(d.Net, out var net))
                    throw new BenchError("E06", d.Line, $"OUTPUT net '{d.Net}' does not exist");
                net.IsOutput = true;
            }

            if (nl.Inputs.Count == 0) throw new BenchError("E09", 0, "no INPUT declared");
            if (nl.Outputs.Count == 0) throw new BenchError("E09", 0, "no OUTPUT declared");

            Levelize(nl, circuit, byName, uses);        // E07
            circuit.NetsByLevel = circuit.Nets.OrderBy(n => n.Level).ToList();
            BuildLines(circuit, uses);

            circuit.Inputs = nl.Inputs.Select(d => byName[d.Net]).ToList();
            return circuit;
        }

        private static void CheckDuplicateDecls(List<Decl> decls, string kind)
        {
            var seen = new HashSet<string>();
            foreach (Decl d in decls)
                if (!seen.Add(d.Net))
                    throw new BenchError("E08", d.Line, $"duplicate {kind} '{d.Net}'");
        }

        // Kahn's algorithm: no recursion, so deep circuits are safe
        private static void Levelize(Netlist nl, Circuit circuit,
            Dictionary<string, Net> byName, List<List<(Net Sink, int Pin)>> uses)
        {
            int[] waiting = circuit.Nets.Select(n => n.InputLines.Length).ToArray();
            var ready = new Queue<Net>(circuit.Nets.Where(n => waiting[n.Id] == 0));

            while (ready.Count > 0)
            {
                Net net = ready.Dequeue();
                foreach (var (sink, _) in uses[net.Id])
                {
                    sink.Level = System.Math.Max(sink.Level, net.Level + 1);
                    if (--waiting[sink.Id] == 0) ready.Enqueue(sink);
                }
            }

            int stuck = System.Array.FindIndex(waiting, w => w > 0);
            if (stuck < 0) return;

            // Walk backwards through unresolved nets until one repeats: it is on the loop
            var visited = new HashSet<int>();
            while (visited.Add(stuck))
                stuck = nl.Gates[stuck].Inputs
                    .Select(name => byName[name].Id)
                    .First(id => waiting[id] > 0);

            Gate g = nl.Gates[stuck];
            throw new BenchError("E07", g.Line, $"combinational loop through '{g.Output}'");
        }

        private static void BuildLines(Circuit circuit, List<List<(Net Sink, int Pin)>> uses)
        {
            Line AddLine(Net source, Net? destination, int pin)
            {
                var line = new Line
                {
                    Id = circuit.Lines.Count,
                    SourceNet = source,
                    DestinationNet = destination,
                    Pin = pin
                };
                circuit.Lines.Add(line);
                return line;
            }

            foreach (Net net in circuit.Nets)
            {
                var sinks = uses[net.Id];
                int fanout = sinks.Count + (net.IsOutput ? 1 : 0);

                // One gate pin and nothing else: the stem goes straight into it
                if (fanout == 1 && sinks.Count == 1)
                {
                    var (sink, pin) = sinks[0];
                    net.StemLine = AddLine(net, sink, pin);
                    sink.InputLines[pin] = net.StemLine;
                    continue;
                }

                net.StemLine = AddLine(net, null, -1);
                if (fanout <= 1) continue;

                foreach (var (sink, pin) in sinks)
                {
                    Line branch = AddLine(net, sink, pin);
                    net.BranchLines.Add(branch);
                    sink.InputLines[pin] = branch;
                }
                if (net.IsOutput) net.BranchLines.Add(AddLine(net, null, -1));   // PO tap
            }
        }
    }
}