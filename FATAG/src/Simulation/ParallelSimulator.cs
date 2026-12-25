using FATAG.Shared;

namespace FATAG.Simulation
{
    // Two-valued simulator that runs up to 64 patterns at once.
    // Every net has one ulong: bit k is its value in pattern k.
    public class ParallelSimulator
    {
        public const int BatchSize = 64;

        private readonly Circuit circuit;
        private readonly Line[] outputs;   // what is visible outside: PO tap, or the stem if the net doesn't split

        // Reused by every Detect call, so it doesn't allocate
        private readonly ulong[] bad;
        private readonly bool[] affected;

        public ParallelSimulator(Circuit circuit)
        {
            this.circuit = circuit;
            outputs = circuit.Nets
                .Where(net => net.IsOutput)
                .Select(net => net.BranchLines.FirstOrDefault(line => line.DestinationNet == null) ?? net.StemLine)
                .ToArray();
            bad = new ulong[circuit.Nets.Count];
            affected = new bool[circuit.Nets.Count];
        }

        // Packs patterns[start], patterns[start + 1], ... into one word per circuit input.
        // Patterns must not contain Unknown.
        public ulong[] Pack(List<State[]> patterns, int start)
        {
            var words = new ulong[circuit.Inputs.Count];
            int count = Math.Min(BatchSize, patterns.Count - start);

            for (int k = 0; k < count; k++)
            for (int i = 0; i < words.Length; i++)
                if (patterns[start + k][i] == State.High)
                    words[i] |= 1UL << k;

            return words;
        }

        // Bits that belong to real patterns when a batch holds only `count` of them
        public static ulong ValidBits(int count) =>
            count >= BatchSize ? ~0UL : (1UL << count) - 1;

        // Good circuit: returns one word per net, indexed by Net.Id
        public ulong[] Simulate(ulong[] inputs)
        {
            if (inputs.Length != circuit.Inputs.Count) throw new ArgumentException("Invalid number of inputs");

            var good = new ulong[circuit.Nets.Count];
            for (int i = 0; i < inputs.Length; i++)
                good[circuit.Inputs[i].Id] = inputs[i];

            foreach (Net net in circuit.NetsByLevel)
                if (net.Type != GateType.INPUT)   // already set
                    good[net.Id] = Evaluate(net, good, null);

            return good;
        }

        // Bit k is set if pattern k detects the fault. `good` comes from Simulate.
        // Padding bits are not cleared: the caller ANDs the result with ValidBits.
        public ulong Detect(ulong[] good, Fault fault)
        {
            // The line already has the stuck value in every pattern: nothing changes
            ulong stuck = StuckWord(fault);
            if (good[fault.Line.SourceNet.Id] == stuck) return 0;

            // Start from the good circuit and re-evaluate only the nets the fault reaches
            Array.Copy(good, bad, good.Length);
            foreach (Net net in circuit.NetsByLevel)
            {
                // Always assigned: the array still holds the previous fault's values
                affected[net.Id] = false;
                if (!ReadsChangedValue(net, fault)) continue;

                bad[net.Id] = Evaluate(net, bad, fault);
                affected[net.Id] = bad[net.Id] != good[net.Id];   // the effect may be masked here
            }

            ulong detected = 0;
            foreach (Line line in outputs)
                detected |= good[line.SourceNet.Id] ^ Read(line, bad, fault);
            return detected;
        }

        private bool ReadsChangedValue(Net net, Fault fault)
        {
            foreach (Line line in net.InputLines)
                if (IsStuck(line, fault) || affected[line.SourceNet.Id]) return true;
            return false;
        }

        // Value of the net's gate. `fault` is null for the good circuit.
        private static ulong Evaluate(Net net, ulong[] values, Fault? fault)
        {
            ulong result;
            switch (net.Type)
            {
                case GateType.VDD: return ~0UL;
                case GateType.GND: return 0UL;

                case GateType.AND or GateType.NAND or GateType.BUFF or GateType.NOT:
                    result = ~0UL;
                    foreach (Line line in net.InputLines) result &= Read(line, values, fault);
                    break;

                case GateType.OR or GateType.NOR:
                    result = 0UL;
                    foreach (Line line in net.InputLines) result |= Read(line, values, fault);
                    break;

                case GateType.XOR or GateType.XNOR:
                    result = 0UL;
                    foreach (Line line in net.InputLines) result ^= Read(line, values, fault);
                    break;

                default: throw new InvalidOperationException($"Cannot evaluate {net.Type}");
            }

            return net.Type is GateType.NAND or GateType.NOR or GateType.XNOR or GateType.NOT ? ~result : result;
        }

        // What a gate or output sees on this line
        private static ulong Read(Line line, ulong[] values, Fault? fault) =>
            fault != null && IsStuck(line, fault) ? StuckWord(fault) : values[line.SourceNet.Id];

        // A stem fault also reaches all of its branches
        private static bool IsStuck(Line line, Fault fault) =>
            line == fault.Line || line.SourceNet.StemLine == fault.Line;

        private static ulong StuckWord(Fault fault) => fault.Type == State.High ? ~0UL : 0UL;
    }
}
