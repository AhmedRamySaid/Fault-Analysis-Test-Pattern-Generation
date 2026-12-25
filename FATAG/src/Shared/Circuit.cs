namespace FATAG.Shared
{
    public class Circuit
    {
        public List<Net> Nets = [];          // file order, Nets[i].Id == i
        public List<Net> NetsByLevel = [];   // evaluation order: inputs before the gates they feed
        public List<Line> Lines = [];
        public List<Net> Inputs = [];
    }
}