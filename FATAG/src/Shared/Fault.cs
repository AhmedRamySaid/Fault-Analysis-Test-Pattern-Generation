namespace FATAG.Shared
{
    public class Fault
    {
        
        public Line Line;
        public State Type;

        public Fault( Line line, State type)
        {
            
            Line = line;
            Type = type;
        }
    }
}