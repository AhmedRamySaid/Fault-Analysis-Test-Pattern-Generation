using FATAG.Shared;

namespace FATAG.Simulation
{
    public class Simulator
    {
        private readonly Circuit circuit;

        public Simulator(Circuit circuit)
        {
            this.circuit = circuit;
        }

        public State[] Simulate(State[] inputs)
        {
            if (inputs.Length != circuit.Inputs.Count) throw new ArgumentException("Invalid number of inputs");
            
            State[] values = new State[circuit.Lines.Count];
            for (int i = 0; i < circuit.Inputs.Count; i++)
                Drive(values, circuit.Inputs[i], inputs[i]);
            
            foreach (Net net in circuit.Nets)
            {
                if (net.Type == GateType.INPUT) continue;   // already set

                State[] gateInputs = Array.ConvertAll(net.InputLines, line => values[line.Id]);
                Drive(values, net, EvaluateNet(net, gateInputs));
            }
            
            return values;
        }

        private State EvaluateNet(Net net, State[] values)
        {
            switch (net.Type)
            {
                case GateType.BUFF: return values[0];
                case GateType.NOT:  return Logic.Not(values[0]);
                case GateType.AND:  return Logic.And(values);
                case GateType.OR:   return Logic.Or(values);
                case GateType.NAND: return Logic.Not(Logic.And(values));
                case GateType.NOR:  return Logic.Not(Logic.Or(values));
                case GateType.XOR:  return Logic.Xor(values);
                case GateType.XNOR: return Logic.Not(Logic.Xor(values));
                case GateType.VDD:  return State.High;
                case GateType.GND:  return State.Low;
                default: throw new InvalidOperationException($"Cannot evaluate {net.Type}");
            }
        }
        
        private void Drive(State[] values, Net net, State v)
        {
            values[net.StemLine.Id] = v;
            foreach (Line l in net.BranchLines) values[l.Id] = v;
        }
    }
}