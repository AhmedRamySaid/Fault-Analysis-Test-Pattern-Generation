namespace FATAG.Shared
{
    public class Line
    {
        public int Id;
        public Net SourceNet = null!;
        public Net? DestinationNet; // null for a stem or an output
        public int Pin; // 0-indexed
    }
}