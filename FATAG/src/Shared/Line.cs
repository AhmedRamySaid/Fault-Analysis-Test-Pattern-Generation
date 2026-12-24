namespace FATAG.Shared
{
    public class Line
    {
        public int Id;
        public Net SourceNet = null!;
        public Net? DestinationNet; // null for a stem or an output
        public int Pin; // 0-indexed
        
        public override string ToString()
        {
            return $"ID:{Id} Source:{SourceNet.Id} Destination:{DestinationNet?.Id} Pin:{Pin}";
        }
    }
}