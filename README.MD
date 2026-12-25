# FaTA-G

Fault analysis and test pattern generation for combinational ISCAS `.bench` netlists, using the single stuck-at model.

## Requirements
- .NET SDK 8.0
- Google.OrTools (NuGet, restored by the build)

## Build and run
Run from the project folder (the one containing `main.cs`).

```
dotnet build -c Release
dotnet run -c Release -- input/c17.bench --out output/c17.report.txt --json output/c17.report.json
```

## Options
| Option | Meaning | Default |
|---|---|---|
| `--mode atpg\|faultsim` | Generate tests, or grade a vector file | `atpg` |
| `--vectors <file>` | Vector file (required for `faultsim`, seeds `atpg`) | |
| `--out <file>` / `--json <file>` | Report paths | |
| `--collapse equiv\|none` | Structural equivalence collapsing | `equiv` |
| `--fill random\|zero` | Value for `x` bits in a vector file | `random` |
| `--seed <int>` | Random seed | `1` |
| `--backtrack-limit <int>` | CP-SAT conflict limit per fault | `1000` |
| `--time-limit <sec>` | CPU limit for test generation | `300` |
| `--no-drop` | List every detecting vector | off |

## Vector file
One vector per line, one character (`0`, `1`, `x`) per input, in `INPUT` order. `#` starts a comment.

```
10100
01x11
```

## Exit codes
`0` success, `1` usage or I/O error, `2` netlist syntax error, `3` netlist semantic error.

## Algorithms
1. **Parsing and analysis:** builds a line-level graph (stems and branches) and levelizes it.
2. **Fault collapsing:** structural equivalence, keeping the input-side fault.
3. **ATPG:** good/faulty circuit encoding solved with CP-SAT (one worker, fixed seed).
4. **Fault simulation and dropping:** parallel-pattern, 64 vectors per machine word, re-evaluating only the gates a fault reaches. Every new vector is simulated against the remaining faults.
5. **Compaction:** reverse-order. If the time limit is reached, the unchecked vectors are kept.
6. **Fan-out cone sharing:** Only gates in the affected cone get a faulty copy
7. **Parallel-pattern fault simulation:** Packs 64 test patterns per net into a ulong for single-instruction gate evaluation and XOR-based fault detection

## Tests
```
dotnet test
```
Run it from the folder that contains the test project or solution.

## Known limitations
- No sequential circuits (`DFF` is rejected).