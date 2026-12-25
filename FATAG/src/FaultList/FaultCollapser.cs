using FATAG.Shared;

namespace FATAG.FaultList
{
    public class FaultCollapser
    {
        public List<Fault?> CollapseFaultList(List<Fault?> faults, Circuit circuit)
        {
            var removed = new bool[faults.Count];

            foreach (Net net in circuit.Nets)                    // any order works
            foreach (var (v, o) in Rules(net.Type))
            {
                var ins = Inputs(net);
                if (ins.Length == 0) continue;

                removed[net.StemLine.Id * 2 + o] = true;
                foreach (Line input in ins.Skip(1))
                    removed[Representative(input, v)] = true;
            }

            return faults.Where((f, i) => f != null && !removed[i]).ToList();
        }

        // (stuck value on an input, equivalent stuck value on the output)
        static (int, int)[] Rules(GateType type) => type switch
        {
            GateType.AND  => [(0, 0)],
            GateType.NAND => [(0, 1)],
            GateType.OR   => [(1, 1)],
            GateType.NOR  => [(1, 0)],
            GateType.BUFF => [(0, 0), (1, 1)],
            GateType.NOT  => [(0, 1), (1, 0)],
            _             => []
        };

        static Line[] Inputs(Net net) => net.InputLines
            .Where(l => l.SourceNet.Type is not (GateType.VDD or GateType.GND))
            .ToArray();

        // walk back while this fault is the output side of an earlier rule
        static int Representative(Line line, int v)
        {
            while (line == line.SourceNet.StemLine)
            {
                var ins = Inputs(line.SourceNet);
                var match = Rules(line.SourceNet.Type).Where(r => r.Item2 == v).ToArray();
                if (ins.Length == 0 || match.Length == 0) break;
                (line, v) = (ins[0], match[0].Item1);
            }
            return line.Id * 2 + v;
        }
    }
}