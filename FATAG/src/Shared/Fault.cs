namespace FATAG.Shared
{
    public class Fault
    {
        public int Id;
        public Line Line;
        public FaultType Type;

        public Fault(int id, Line line, FaultType type)
        {
            Id = id;
            Line = line;
            Type = type;
        }
    }
}