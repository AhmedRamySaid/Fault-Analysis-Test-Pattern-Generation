using FATAG.Shared;

namespace FATAG.Reporting
{
    public enum FaultStatus { Detected, Undetectable, Aborted }

    // Vectors = 0-based indices into ReportInput.Vectors (first one only, unless --no-drop)
    public record FaultResult(Fault Fault, FaultStatus Status, IReadOnlyList<int> Vectors);

    public record AtpgInfo(string Algorithm, int Seed, int BacktrackLimit, double TimeLimit,
        int PatternsBeforeCompaction, double CpuSeconds);

    public record ReportInput(
        string NetlistName,
        Circuit Circuit,
        IReadOnlyList<Fault> Uncollapsed,
        IReadOnlyList<Fault> Collapsed,
        bool CollapseEnabled,                 // false for --collapse none
        IReadOnlyList<FaultResult> Results,   // one per fault in the evaluated list
        IReadOnlyList<State[]> Vectors,       // after compaction
        AtpgInfo Atpg
    );
}