using System.Numerics;
using FATAG.Shared;

namespace FATAG.Simulation
{
    // Two-valued simulator that runs one pattern on up to 64 copies of the circuit at once.
    // Every line has one ulong: bit 0 is the good circuit, bit k is the circuit with fault k.
    public class ParallelFaultSimulator
    {
        public const int FaultsPerWord = 63;

        private readonly Circuit circuit;
        private readonly Line[] outputs;   // what is visible outside: PO tap, or the stem if the net doesn't split
        private readonly ulong[] values;

        // Which copies have this line stuck at 0 / stuck at 1
        private readonly ulong[] stuckLow;
        private readonly ulong[] stuckHigh;

        public ParallelFaultSimulator(Circuit circuit)
        {
            this.circuit = circuit;
            outputs = circuit.Nets
                .Where(net => net.IsOutput)
                .Select(net => net.BranchLines.FirstOrDefault(line => line.DestinationNet == null) ?? net.StemLine)
                .ToArray();
            values = new ulong[circuit.Lines.Count];
            stuckLow = new ulong[circuit.Lines.Count];
            stuckHigh = new ulong[circuit.Lines.Count];
        }

        // Bit k is set if the pattern detects faults[k - 1]. Bit 0 (the good circuit) is always 0.
        // The pattern must not contain Unknown.
        public ulong Detect(State[] pattern, IReadOnlyList<Fault> faults)
        {
            if (pattern.Length != circuit.Inputs.Count) throw new ArgumentException("Invalid number of inputs");
            if (faults.Count > FaultsPerWord) throw new ArgumentException("Too many faults for one word");

            for (int k = 0; k < faults.Count; k++)
                StuckMask(faults[k])[faults[k].Line.Id] |= 1UL << (k + 1);

            for (int i = 0; i < pattern.Length; i++)
                Drive(circuit.Inputs[i], pattern[i] == State.High ? ~0UL : 0UL);
            foreach (Net net in circuit.NetsByLevel)
                if (net.Type != GateType.INPUT)   // already set
                    Drive(net, Evaluate(net));

            ulong detected = 0;
            foreach (Line line in outputs)
            {
                ulong good = (values[line.Id] & 1) == 1 ? ~0UL : 0UL;   // bit 0 copied to every position
                detected |= values[line.Id] ^ good;
            }

            foreach (Fault fault in faults)
                StuckMask(fault)[fault.Line.Id] = 0;

            return detected;
        }

        // For each fault, the indices of the patterns that detect it: every one, or only the first
        public List<int>[] FindDetections(List<State[]> patterns, List<Fault> faults, bool all)
        {
            var detections = faults.Select(_ => new List<int>()).ToArray();
            var remaining = Enumerable.Range(0, faults.Count).ToList();

            for (int p = 0; p < patterns.Count && remaining.Count > 0; p++)
            {
                foreach (int[] group in remaining.Chunk(FaultsPerWord))
                {
                    ulong detected = Detect(patterns[p], Array.ConvertAll(group, j => faults[j]));
                    while (detected != 0)
                    {
                        detections[group[BitOperations.TrailingZeroCount(detected) - 1]].Add(p);
                        detected &= detected - 1;   // clear the lowest set bit
                    }
                }

                // Fault dropping; the faults that are left are packed again for the next pattern
                if (!all) remaining.RemoveAll(j => detections[j].Count > 0);
            }

            return detections;
        }

        private ulong[] StuckMask(Fault fault) => fault.Type == State.High ? stuckHigh : stuckLow;

        // A stem fault also reaches all of its branches
        private void Drive(Net net, ulong value)
        {
            value = Inject(net.StemLine, value);
            values[net.StemLine.Id] = value;
            foreach (Line line in net.BranchLines) values[line.Id] = Inject(line, value);
        }

        private ulong Inject(Line line, ulong value) => value & ~stuckLow[line.Id] | stuckHigh[line.Id];

        private ulong Evaluate(Net net)
        {
            ulong result;
            switch (net.Type)
            {
                case GateType.VDD: return ~0UL;
                case GateType.GND: return 0UL;

                case GateType.AND or GateType.NAND or GateType.BUFF or GateType.NOT:
                    result = ~0UL;
                    foreach (Line line in net.InputLines) result &= values[line.Id];
                    break;

                case GateType.OR or GateType.NOR:
                    result = 0UL;
                    foreach (Line line in net.InputLines) result |= values[line.Id];
                    break;

                case GateType.XOR or GateType.XNOR:
                    result = 0UL;
                    foreach (Line line in net.InputLines) result ^= values[line.Id];
                    break;

                default: throw new InvalidOperationException($"Cannot evaluate {net.Type}");
            }

            return net.Type is GateType.NAND or GateType.NOR or GateType.XNOR or GateType.NOT ? ~result : result;
        }
    }
}
