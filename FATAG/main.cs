using FATAG.Parsing;
using FATAG.Shared;

namespace FATAG
{
    public class Program
    {
        public static void Main(string[] args)
        {
            String code = """
                          # c17.bench
                          INPUT(G1gat)
                          INPUT(G2gat)
                          INPUT(G3gat)
                          INPUT(G6gat)
                          INPUT(G7gat)
                          OUTPUT(G22gat)
                          OUTPUT(G23gat)
                          G10gat = NAND(G1gat, G3gat)
                          G11gat = NAND(G3gat, G6gat)
                          G16gat = NAND(G2gat, G11gat)
                          G19gat = NAND(G11gat, G7gat)
                          G22gat = NAND(G10gat, G16gat)
                          G23gat = NAND(G16gat, G19gat)
                          """;
            Scanner scanner = new Scanner();
            Parser parser = new Parser();
            SemanticAnalyzer analyzer = new SemanticAnalyzer();
            
            scanner.StartScanning(code);
            Netlist nets = parser.Parse(scanner.Tokens);
            Circuit circuit = analyzer.Analyze(nets);
            
            foreach (Net net in circuit.Nets) Console.WriteLine(net);
            Console.WriteLine();
            foreach (Line line in circuit.Lines) Console.WriteLine(line);
        }
    }
}