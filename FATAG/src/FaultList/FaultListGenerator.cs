using System.Collections.Generic;
using FATAG.Shared;

namespace FATAG.FaultList
{
    public class FaultListGenerator
    {
        public List<Fault?> Generate(Circuit circuit)
        {
            List<Fault?> faults = new List<Fault?>();

            // Initialize the list with empty slots
            for (int i = 0; i < circuit.Lines.Count * 2; i++)
            {
                faults.Add(null);
            }

            foreach (Line line in circuit.Lines)
            {
                // Skip constant lines
                if (line.SourceNet.Type == GateType.VDD ||
                    line.SourceNet.Type == GateType.GND)
                {
                    continue;
                }

                // Generate SA0 fault
                faults[line.Id * 2] =
                    new Fault(line, State.Low);

                // Generate SA1 fault
                faults[line.Id * 2 + 1] =
                    new Fault(line, State.High);
            }

            return faults;
        }
    }
}