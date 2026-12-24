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

        // Normal circuit simulation
        public State[] Simulate(State[] inputs)
        {
            if (inputs.Length != circuit.Inputs.Count)
                throw new ArgumentException("Invalid number of inputs");

            State[] values = new State[circuit.Lines.Count];

            // Assign primary input values
            for (int i = 0; i < circuit.Inputs.Count; i++)
                Drive(values, circuit.Inputs[i], inputs[i]);

            // Evaluate circuit gates
            foreach (Net net in circuit.Nets)
            {
                if (net.Type == GateType.INPUT)
                    continue;

                State[] gateInputs = Array.ConvertAll(
                    net.InputLines,
                    line => values[line.Id]
                );

                Drive(values, net, EvaluateNet(net, gateInputs));
            }

            return values;
        }

        // Circuit simulation with a single stuck-at fault
        public State[] SimulateFault(State[] inputs, Fault fault)
        {
            if (inputs.Length != circuit.Inputs.Count)
                throw new ArgumentException("Invalid number of inputs");

            State[] values = new State[circuit.Lines.Count];

            // Assign primary inputs with fault injection
            for (int i = 0; i < circuit.Inputs.Count; i++)
            {
                DriveWithFault(
                    values,
                    circuit.Inputs[i],
                    inputs[i],
                    fault
                );
            }

            // Evaluate circuit gates with fault injection
            foreach (Net net in circuit.Nets)
            {
                if (net.Type == GateType.INPUT)
                    continue;

                State[] gateInputs = Array.ConvertAll(
                    net.InputLines,
                    line => values[line.Id]
                );

                DriveWithFault(
                    values,
                    net,
                    EvaluateNet(net, gateInputs),
                    fault
                );
            }

            return values;
        }

        // Evaluate the output of a logic gate
        private State EvaluateNet(Net net, State[] values)
        {
            switch (net.Type)
            {
                case GateType.BUFF:
                    return values[0];

                case GateType.NOT:
                    return Logic.Not(values[0]);

                case GateType.AND:
                    return Logic.And(values);

                case GateType.OR:
                    return Logic.Or(values);

                case GateType.NAND:
                    return Logic.Not(Logic.And(values));

                case GateType.NOR:
                    return Logic.Not(Logic.Or(values));

                case GateType.XOR:
                    return Logic.Xor(values);

                case GateType.XNOR:
                    return Logic.Not(Logic.Xor(values));

                case GateType.VDD:
                    return State.High;

                case GateType.GND:
                    return State.Low;

                default:
                    throw new InvalidOperationException(
                        $"Cannot evaluate {net.Type}"
                    );
            }
        }

        // Drive stem and branches without faults
        private void Drive(State[] values, Net net, State v)
        {
            values[net.StemLine.Id] = v;

            foreach (Line line in net.BranchLines)
            {
                values[line.Id] = v;
            }
        }

        // Drive stem and branches with fault injection
        private void DriveWithFault(
            State[] values, Net net, State v, Fault fault)
        {
            // Inject stem fault
            if (net.StemLine.Id == fault.Line.Id)
            {
                v = fault.Type;
            }

            // Assign stem value
            values[net.StemLine.Id] = v;

            // Assign branch values
            foreach (Line line in net.BranchLines)
            {
                // Inject branch fault
                if (line.Id == fault.Line.Id)
                {
                    values[line.Id] = fault.Type;
                }
                else
                {
                    values[line.Id] = v;
                }
            }
        }
    }
}