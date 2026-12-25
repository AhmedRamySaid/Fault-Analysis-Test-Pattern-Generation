using FATAG.Interfaces;
using FATAG.Shared;

namespace FATAG.Parsing
{
    public class VectorFileReader
    {
        public List<State[]> Read(
            string filePath,
            int inputCount)
        {
            List<State[]> patterns = new List<State[]>();

            int lineNumber = 0;

            foreach (string rawLine in File.ReadLines(filePath))
            {
                lineNumber++;

                // Remove comments
                string line = rawLine.Split('#')[0];

                // Remove whitespace
                line = new string(
                    line.Where(c => !char.IsWhiteSpace(c))
                        .ToArray()
                );

                // Skip empty lines
                if (line.Length == 0)
                    continue;

                // Validate vector length
                if (line.Length != inputCount)
                {
                    throw new UsageException(
                        $"vector file line {lineNumber}: expected {inputCount} bits but found {line.Length}"
                    );
                }

                State[] pattern = new State[inputCount];

                // Convert characters into logic states
                for (int i = 0; i < inputCount; i++)
                {
                    switch (line[i])
                    {
                        case '0':
                            pattern[i] = State.Low;
                            break;

                        case '1':
                            pattern[i] = State.High;
                            break;

                        case 'x':
                        case 'X':
                            pattern[i] = State.Unknown;
                            break;

                        default:
                            throw new UsageException(
                                $"vector file line {lineNumber}: invalid character '{line[i]}', expected 0, 1 or x"
                            );
                    }
                }

                patterns.Add(pattern);
            }

            return patterns;
        }

        // Fill unknown values using zero or random mode
        public void FillUnknowns(
            List<State[]> patterns,
            FillMode fillMode,
            Random random)
        {
            foreach (State[] pattern in patterns)
            {
                for (int i = 0; i < pattern.Length; i++)
                {
                    if (pattern[i] == State.Unknown)
                    {
                        if (fillMode == FillMode.Zero)
                        {
                            pattern[i] = State.Low;
                        }
                        else
                        {
                            pattern[i] = random.Next(2) == 0
                                ? State.Low
                                : State.High;
                        }
                    }
                }
            }
        }
    }
}