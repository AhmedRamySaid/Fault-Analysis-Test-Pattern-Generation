using System.Collections.Generic;
using FATAG.Shared;

namespace FATAG.FaultList
{
    public class FaultListGenerator
    {
        public List<Fault> Generate(Circuit circuit)
        {
            List<Fault> faults = new List<Fault>();

            int faultId = 1;

            foreach (Line line in circuit.Lines)
            {
                // Generate stuck-at-0 fault
                faults.Add(
                    new Fault(faultId++, line, FaultType.SA0)
                );

                // Generate stuck-at-1 fault
                faults.Add(
                    new Fault(faultId++, line, FaultType.SA1)
                );
            }

            return faults;
        }
    }
}