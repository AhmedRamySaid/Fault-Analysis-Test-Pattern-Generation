using System;
using System.Linq;
using System.Collections.Generic;
using FATAG.Shared;

using FATAG.FaultList;

class Program
{
    static void Main()
    {
        // Create circuit
        Circuit circuit = new Circuit();

        // Create nets
        Net A = new Net
        {
            Id = 1,
            Name = "A",
            Type = GateType.INPUT
        };

        Net B = new Net
        {
            Id = 2,
            Name = "B",
            Type = GateType.INPUT
        };

        Net Y = new Net
        {
            Id = 3,
            Name = "Y",
            Type = GateType.NAND,
            IsOutput = true,
            Level = 1
        };

        Net Z = new Net
        {
            Id = 4,
            Name = "Z",
            Type = GateType.NOT,
            IsOutput = true,
            Level = 1
        };

        // Add nets to circuit
        circuit.Nets.AddRange(new[] { A, B, Y, Z });

        // Add primary inputs
        circuit.Inputs.AddRange(new[] { A, B });

        // Create stem lines
        Line L1 = new Line { Id = 1, SourceNet = A };
        Line L2 = new Line { Id = 2, SourceNet = B };
        Line L3 = new Line { Id = 3, SourceNet = Y };
        Line L4 = new Line { Id = 4, SourceNet = Z };

        // Assign stem lines
        A.StemLine = L1;
        B.StemLine = L2;
        Y.StemLine = L3;
        Z.StemLine = L4;

        // Create branch from A to NAND gate
        Line L5 = new Line
        {
            Id = 5,
            SourceNet = A,
            DestinationNet = Y,
            Pin = 0
        };

        // Create branch from A to NOT gate
        Line L6 = new Line
        {
            Id = 6,
            SourceNet = A,
            DestinationNet = Z,
            Pin = 0
        };

        // Assign branch lines
        A.BranchLines.Add(L5);
        A.BranchLines.Add(L6);

        // Connect gate inputs
        Y.InputLines = new[] { L5, L2 };
        Z.InputLines = new[] { L6 };

        // Add all lines to circuit
        circuit.Lines.AddRange(
            new[] { L1, L2, L3, L4, L5, L6 }
        );

        // Generate fault list
        FaultListGenerator generator =
            new FaultListGenerator();

        List<Fault> faults = generator.Generate(circuit);

        // Print generated faults
        Console.WriteLine("===== FAULT LIST =====");

        foreach (Fault fault in faults)
        {
            Console.WriteLine(
                $"F{fault.Id:D3} | " +
                $"Line {fault.Line.Id} | " +
                $"{fault.Line.SourceNet.Name} | " +
                $"{fault.Type}"
            );
        }

        // Count SA0 and SA1 faults
        int sa0Count = faults.Count(
            f => f.Type == FaultType.SA0
        );

        int sa1Count = faults.Count(
            f => f.Type == FaultType.SA1
        );

        // Print statistics
        Console.WriteLine("\n===== STATISTICS =====");

        Console.WriteLine($"Nets: {circuit.Nets.Count}");
        Console.WriteLine($"Lines: {circuit.Lines.Count}");
        Console.WriteLine($"Total Faults: {faults.Count}");
        Console.WriteLine($"SA0 Faults: {sa0Count}");
        Console.WriteLine($"SA1 Faults: {sa1Count}");

        // Verify each line has exactly one SA0 and one SA1
        bool validLines = circuit.Lines.All(line =>
            faults.Count(f =>
                f.Line == line &&
                f.Type == FaultType.SA0) == 1
            &&
            faults.Count(f =>
                f.Line == line &&
                f.Type == FaultType.SA1) == 1
        );

        // Verify results
        if (faults.Count == 12 &&
            sa0Count == 6 &&
            sa1Count == 6 &&
            validLines)
        {
            Console.WriteLine("\nTEST PASSED");
        }
        else
        {
            Console.WriteLine("\nTEST FAILED");
        }
    }
}