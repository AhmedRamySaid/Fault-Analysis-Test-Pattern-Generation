using FATAG.Shared;
using Google.OrTools.Sat;

namespace FATAG.FaultList
{
    public class ATPG
    {
        public static (CpSolverStatus Status, State[]? Vector) 
            FindTest(Circuit circuit, Fault fault, int seed = 1, int maxIterations = 1000)
        {
            var model = new CpModel();
            var good = new ILiteral[circuit.Nets.Count];
            var bad = new ILiteral[circuit.Nets.Count];
            var affected = new bool[circuit.Nets.Count]; // nets downstream of the fault
            var differences = new List<ILiteral>();
            ILiteral stuck = fault.Type == State.High ? model.TrueLiteral() : model.FalseLiteral();

            // the value seen on a line in the faulty circuit
            ILiteral Faulty(Line l) =>
                l.Id == fault.Line.Id || l.SourceNet.StemLine.Id == fault.Line.Id ? stuck : bad[l.SourceNet.Id];

            foreach (Net net in circuit.NetsByLevel)
            {
                int id = net.Id;
                if (net.Type == GateType.INPUT)
                    good[id] = bad[id] = model.NewBoolVar(net.Name);
                else
                {
                    good[id] = Encode(model, net.Type, net.InputLines.Select(l => good[l.SourceNet.Id]).ToArray());

                    // Only gates downstream of the fault can differ in the faulty circuit
                    affected[id] = net.InputLines.Any(l => l.Id == fault.Line.Id
                        || l.SourceNet.StemLine.Id == fault.Line.Id
                        || affected[l.SourceNet.Id]);
                    bad[id] = affected[id]
                        ? Encode(model, net.Type, net.InputLines.Select(Faulty).ToArray())
                        : good[id];
                }

                if (net.IsOutput)
                {
                    Line tap = net.BranchLines.FirstOrDefault(b => b.DestinationNet == null) ?? net.StemLine;
                    var diff = model.NewBoolVar("");
                    model.AddBoolXor(new[] { good[id], Faulty(tap), diff.Not() });
                    differences.Add(diff);
                }
            }
            model.AddBoolOr(differences);

            var solver = new CpSolver
            {
                StringParameters = $"num_workers:1,random_seed:{seed},max_number_of_conflicts:{maxIterations}"
            };
            var status = solver.Solve(model);
            if (status is not (CpSolverStatus.Optimal or CpSolverStatus.Feasible))
                return (status, null);

            return (status, circuit.Inputs
                .Select(n => solver.BooleanValue(good[n.Id]) ? State.High : State.Low).ToArray());
        }

        private static ILiteral Encode(CpModel model, GateType type, ILiteral[] ins)
        {
            if (type == GateType.VDD) return model.TrueLiteral();
            if (type == GateType.GND) return model.FalseLiteral();

            ILiteral y = model.NewBoolVar("");
            var nots = ins.Select(i => i.Not()).ToArray();
            
            if (type is GateType.AND or GateType.NAND or GateType.BUFF or GateType.NOT)
            {
                // If output is 1, inputs must all be 1
                model.AddBoolAnd(ins).OnlyEnforceIf(y);
                // If output is 0, inputs must contain 0
                model.AddBoolOr(nots).OnlyEnforceIf(y.Not());
            }
            else if (type is GateType.OR or GateType.NOR)
            {
                // If output is 1, inputs must contain 1
                model.AddBoolOr(ins).OnlyEnforceIf(y);
                // If output is 0, inputs must all contain 0
                model.AddBoolAnd(nots).OnlyEnforceIf(y.Not());
            }
            // If y = 1, y.Not() = 0, no change
            // If y = 0, y.Not() = 1, there is now an odd number of 1's
            else model.AddBoolXor(ins.Append(y.Not())); // XOR, XNOR
            
            return type is GateType.NAND or GateType.NOR or GateType.NOT or GateType.XNOR ? y.Not() : y;
        }
    }
}