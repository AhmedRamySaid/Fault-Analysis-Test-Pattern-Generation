using FATAG.Shared;

namespace FATAG.Parsing
{
    public class ParserFrontend
    {
        public static Circuit GenerateCircuit(string file)
        {
            Scanner scanner = new Scanner();
            Parser parser = new Parser();
            SemanticAnalyzer analyzer = new SemanticAnalyzer();
            
            scanner.StartScanning(file);
            Netlist nets = parser.Parse(scanner.Tokens);
            Circuit circuit = analyzer.Analyze(nets);

            return circuit;
        }
    }
}