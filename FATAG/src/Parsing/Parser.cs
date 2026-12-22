using System;
using System.Collections.Generic;
using FATAG.Shared;

namespace FATAG.Parsing
{
    // ---------------------------------------------------------------
    // Data the parser produces (a flat netlist, not a parse tree).
    // The semantic checker builds the graph / levels from this.
    // ---------------------------------------------------------------

    public class Gate
    {
        public string Output;
        public GateType Type;
        public List<string> Inputs = new List<string>();
        public int Line;
    }

    public class Decl
    {
        public string Net;
        public int Line;
        public Decl(string net, int line) { Net = net; Line = line; }
    }

    public class Netlist
    {
        public List<Decl> Inputs = new List<Decl>();
        public List<Decl> Outputs = new List<Decl>();
        public List<Gate> Gates = new List<Gate>();
        public bool UsesVdd, UsesGnd;   // tied nets, excluded from the fault list (§5.1)
    }

    // Thrown at the first error; Main() prints
    //   ERROR <code> line <n>: <message>
    // to stderr and exits with ExitCode (no partial report, §5.3).
    public class BenchError : Exception
    {
        public string Code;
        public int Line;   // 0 = no line (e.g. E09)
        public BenchError(string code, int line, string msg) : base(msg) { Code = code; Line = line; }

        public int ExitCode =>
            (Code == "E01" || Code == "E02" || Code == "E03" || Code == "E10") ? 2 : 3;

        public override string ToString() =>
            Line > 0 ? $"ERROR {Code} line {Line}: {Message}" : $"ERROR {Code}: {Message}";
    }

    // Constant names used for VDD/GND inputs inside Gate.Inputs.
    public static class Tied
    {
        public const string VDD = "$VDD";
        public const string GND = "$GND";
    }

    // ---------------------------------------------------------------
    // Grammar (one statement per line, ENDL_T terminates it):
    //
    //   File      -> { Line }
    //   Line      -> ENDL                                   (blank line)
    //              | Decl ENDL
    //              | GateDef ENDL
    //   Decl      -> (INPUT | OUTPUT) ( NET )
    //   GateDef   -> NET = GateKw ( Args )
    //   GateKw    -> AND | OR | NAND | NOR | XOR | XNOR | NOT | BUFFER
    //   Args      -> Arg { , Arg }
    //   Arg       -> NET | VDD | GND
    //
    // The last line of the file may end without ENDL_T.
    // ---------------------------------------------------------------
    public class Parser
    {
        List<Token> toks;
        int p;

        static readonly Dictionary<TokenType, GateType> GateKeywords = new Dictionary<TokenType, GateType>
        {
            { TokenType.AND_T,    GateType.AND  },
            { TokenType.OR_T,     GateType.OR   },
            { TokenType.NAND_T,   GateType.NAND },
            { TokenType.NOR_T,    GateType.NOR  },
            { TokenType.XOR_T,    GateType.XOR  },
            { TokenType.XNOR_T,   GateType.XNOR },
            { TokenType.NOT_T,    GateType.NOT  },
            { TokenType.BUFFER_T, GateType.BUFF }   // scanner maps both BUFF and BUF here
        };

        Token Peek(int k = 0) => p + k < toks.Count ? toks[p + k] : null;
        bool AtLineEnd => Peek() == null || Peek().TokenType == TokenType.ENDL_T;

        static string Describe(Token t) =>
            t == null ? "end of file" :
            t.TokenType == TokenType.ENDL_T ? "end of line" : $"'{t.Lex}'";

        // Same role as the old match(): consume one expected token.
        // Differences: never crosses ENDL_T, and throws instead of logging + skipping.
        Token Match(TokenType expected, int line, string what)
        {
            Token t = Peek();
            if (t == null || t.TokenType != expected)
                throw new BenchError("E02", line, $"expected {what} but found {Describe(t)}");
            p++;
            return t;
        }

        public Netlist Parse(List<Token> tokens)
        {
            toks = tokens;
            p = 0;
            var nl = new Netlist();

            while (Peek() != null)
            {
                if (Peek().TokenType == TokenType.ENDL_T) { p++; continue; }   // blank / comment-only line
                ParseLine(nl);
            }
            return nl;
        }

        void ParseLine(Netlist nl)
        {
            Token first = Peek();
            int line = first.Line;

            switch (first.TokenType)
            {
                case TokenType.INPUT_T:
                case TokenType.OUTPUT_T:
                    ParseDecl(nl, line);
                    break;
                case TokenType.NET_T:
                    ParseGate(nl, line);
                    break;
                default:
                    throw new BenchError("E02", line,
                        $"line must start with INPUT, OUTPUT or a net name, found {Describe(first)}");
            }

            if (!AtLineEnd)
                throw new BenchError("E02", line, $"unexpected {Describe(Peek())} at end of statement");
            if (Peek() != null) p++;   // consume ENDL_T
        }

        void ParseDecl(Netlist nl, int line)
        {
            bool isInput = Peek().TokenType == TokenType.INPUT_T;
            p++;
            Match(TokenType.L_BRACKET_T, line, "'('");
            string net = Match(TokenType.NET_T, line, "net name").Lex;
            Match(TokenType.R_BRACKET_T, line, "')'");

            (isInput ? nl.Inputs : nl.Outputs).Add(new Decl(net, line));
            
            if (isInput)
                nl.Gates.Add(new Gate { Output = net, Type = GateType.INPUT, Line = line });
        }

        void ParseGate(Netlist nl, int line)
        {
            var g = new Gate { Line = line };
            g.Output = Match(TokenType.NET_T, line, "net name").Lex;
            Match(TokenType.EQUAL_T, line, "'='");

            // Gate keyword
            Token kw = Peek();
            if (kw == null || kw.TokenType == TokenType.ENDL_T)
                throw new BenchError("E02", line, "expected gate type after '='");
            if (kw.TokenType == TokenType.DFF_T)
                throw new BenchError("E10", line, "DFF is not supported (no scan mode)");
            if (kw.TokenType == TokenType.NET_T)   // an unknown word scans as NET_T
                throw new BenchError("E01", line, $"unknown gate type '{kw.Lex}'");
            if (!GateKeywords.TryGetValue(kw.TokenType, out g.Type))
                throw new BenchError("E02", line, $"expected gate type but found {Describe(kw)}");
            p++;

            // Argument list
            Match(TokenType.L_BRACKET_T, line, "'('");
            if (Peek() != null && Peek().TokenType != TokenType.R_BRACKET_T)
            {
                g.Inputs.Add(ParseArg(nl, line));
                while (Peek() != null && Peek().TokenType == TokenType.COMMA_T)
                {
                    p++;
                    g.Inputs.Add(ParseArg(nl, line));   // "a,,b" and "a,)" fail here with E02
                }
            }
            Match(TokenType.R_BRACKET_T, line, "')'");

            // Arity (E03)
            bool unary = g.Type == GateType.NOT || g.Type == GateType.BUFF;
            int n = g.Inputs.Count;
            if (n == 0 || (unary && n != 1) || (!unary && n < 2))
                throw new BenchError("E03", line,
                    $"{g.Type} expects {(unary ? "exactly 1 input" : "2 or more inputs")} but has {n}");

            nl.Gates.Add(g);
        }

        string ParseArg(Netlist nl, int line)
        {
            Token t = Peek();
            if (t != null && t.TokenType == TokenType.NET_T) { p++; return t.Lex; }

            if (t != null && t.TokenType == TokenType.VDD_T)
            {
                p++;
                if (!nl.UsesVdd)
                    nl.Gates.Add(new Gate { Output = Tied.VDD, Type = GateType.VDD, Line = line });
                nl.UsesVdd = true;
                return Tied.VDD;
            }

            if (t != null && t.TokenType == TokenType.GND_T)
            {
                p++;
                if (!nl.UsesGnd)
                    nl.Gates.Add(new Gate { Output = Tied.GND, Type = GateType.GND, Line = line });
                nl.UsesGnd = true;
                return Tied.GND;
            }
            throw new BenchError("E02", line, $"expected net name but found {Describe(t)}");
        }
    }
}