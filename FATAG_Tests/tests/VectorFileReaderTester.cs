using FATAG.Interfaces;
using FATAG.Parsing;
using FATAG.Shared;
using FluentAssertions;

namespace FATAG_Tests.tests;

public class VectorFileReaderTester
{
    private static List<State[]> Read(string content, int inputCount)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, content);
            return new VectorFileReader().Read(path, inputCount);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TestCommentsSpacesAndBlankLinesAreIgnored()
    {
        var vectors = Read("# header\n\n1 0 x # note\n01X\n", 3);
        vectors.Should().HaveCount(2);
        vectors[0].Should().Equal(State.High, State.Low, State.Unknown);
        vectors[1].Should().Equal(State.Low, State.High, State.Unknown);
    }

    // Main turns a UsageException into a one-line error and exit code 1
    [Theory]
    [InlineData("101\n10\n")]     // too short
    [InlineData("101\n1010\n")]   // too long
    [InlineData("101\n102\n")]    // not 0, 1 or x
    public void TestBadVectorIsAUsageErrorWithItsLine(string content)
    {
        Action act = () => Read(content, 3);
        act.Should().Throw<UsageException>().WithMessage("*line 2*");
    }
}
