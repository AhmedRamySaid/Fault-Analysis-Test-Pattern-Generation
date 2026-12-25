using System.Globalization;

namespace FATAG.Interfaces
{
    public enum RunMode { Atpg, FaultSim }
    public enum CollapseMode { Equiv, None }
    public enum FillMode { Random, Zero }
    public enum SimMethod { ParallelPattern, ParallelFault, Serial }

    // Usage errors: print the message and exit with code 1
    public class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }

    public class CliOptions
    {
        public string NetlistPath = "";
        public RunMode Mode = RunMode.Atpg;
        public string? VectorsPath;
        public string OutPath = "";
        public string JsonPath = "";
        public CollapseMode Collapse = CollapseMode.Equiv;
        public FillMode Fill = FillMode.Random;
        public SimMethod Sim = SimMethod.ParallelPattern;   // faultsim only
        public int Seed = 1;
        public int BacktrackLimit = 1000;
        public int TimeLimitSeconds = 300;
        public bool NoDrop;

        public static CliOptions Parse(string[] args)
        {
            var o = new CliOptions();

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];

                // the value that follows an option
                string Value()
                {
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--"))
                        throw new UsageException($"{arg} needs a value");
                    return args[++i];
                }

                switch (arg)
                {
                    case "--mode":
                        o.Mode = Value() switch
                        {
                            "atpg" => RunMode.Atpg,
                            "faultsim" => RunMode.FaultSim,
                            var v => throw new UsageException($"--mode must be atpg or faultsim, not '{v}'")
                        };
                        break;
                    case "--collapse":
                        o.Collapse = Value() switch
                        {
                            "equiv" => CollapseMode.Equiv,
                            "none" => CollapseMode.None,
                            var v => throw new UsageException($"--collapse must be equiv or none, not '{v}'")
                        };
                        break;
                    case "--fill":
                        o.Fill = Value() switch
                        {
                            "random" => FillMode.Random,
                            "zero" => FillMode.Zero,
                            var v => throw new UsageException($"--fill must be random or zero, not '{v}'")
                        };
                        break;
                    case "--sim":
                        o.Sim = Value() switch
                        {
                            "pattern" => SimMethod.ParallelPattern,
                            "fault" => SimMethod.ParallelFault,
                            "serial" => SimMethod.Serial,
                            var v => throw new UsageException($"--sim must be pattern, fault or serial, not '{v}'")
                        };
                        break;
                    case "--vectors": o.VectorsPath = Value(); break;
                    case "--out": o.OutPath = Value(); break;
                    case "--json": o.JsonPath = Value(); break;
                    case "--seed": o.Seed = Int(arg, Value(), int.MinValue); break;
                    case "--backtrack-limit": o.BacktrackLimit = Int(arg, Value(), 0); break;
                    case "--time-limit": o.TimeLimitSeconds = Int(arg, Value(), 1); break;
                    case "--no-drop": o.NoDrop = true; break;
                    default:
                        if (arg.StartsWith("-"))
                            throw new UsageException($"unknown option '{arg}'");
                        if (o.NetlistPath != "")
                            throw new UsageException($"unexpected argument '{arg}'");
                        o.NetlistPath = arg;
                        break;
                }
            }

            if (o.NetlistPath == "")
                throw new UsageException("usage: fata-g <netlist.bench> [options]");
            if (o.Mode == RunMode.FaultSim && o.VectorsPath == null)
                throw new UsageException("--mode faultsim requires --vectors");

            // Defaults sit next to the netlist: c17.bench -> c17.report.txt
            if (o.OutPath == "") o.OutPath = Path.ChangeExtension(o.NetlistPath, ".report.txt");
            if (o.JsonPath == "") o.JsonPath = Path.ChangeExtension(o.NetlistPath, ".report.json");

            return o;
        }

        private static int Int(string option, string text, int min)
        {
            if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) || n < min)
                throw new UsageException($"invalid value '{text}' for {option}");
            return n;
        }
    }
}