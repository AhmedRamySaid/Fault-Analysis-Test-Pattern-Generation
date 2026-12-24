namespace FATAG.Shared
{
    public class Net
    {
        public int Id, Level;
        public string Name = "";
        public GateType Type;
        public bool IsOutput;
        
        public Line[] InputLines = [];
        public Line StemLine = null!;
        public List<Line> BranchLines = []; // empty if line doesn't branch
        
        public override string ToString()
        {
            return $"{Name} {Id} {Level} {Type} {IsOutput}";
        }
    }
}