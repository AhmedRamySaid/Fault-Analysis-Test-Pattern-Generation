using System;
using System.Collections.Generic;

namespace FATAG.Parsing
{
    public class Parser
    {
        public int InputPointer = 0;
        public List<Token> TokenStream = new List<Token>();

        // Start Parsing
        public void StartParsing(List<Token> tokens)
        {
            InputPointer = 0;
            TokenStream = tokens;

            Netlist();
        }

        // Netlist
        public void Netlist()
        {
            while (InputPointer < TokenStream.Count)
            {
                Statement();
                match(TokenType.ENDL_T);
            }
        }

        // Statement
        public void Statement()
        {
            TokenType? token = Peek();

            if (token == TokenType.INPUT_T &&
                Peek(1) != TokenType.EQUAL_T)
            {
                InputDeclaration();
            }
            else if (token == TokenType.OUTPUT_T &&
                     Peek(1) != TokenType.EQUAL_T)
            {
                OutputDeclaration();
            }
            else if (IsNetName(token))
            {
                GateDeclaration();
            }
            else
            {
                throw Error("E02", "Invalid statement");
            }
        }

        // Input Declaration
        public void InputDeclaration()
        {
            match(TokenType.INPUT_T);
            match(TokenType.L_BRACKET_T);
            MatchNet();
            match(TokenType.R_BRACKET_T);
        }

        // Output Declaration
        public void OutputDeclaration()
        {
            match(TokenType.OUTPUT_T);
            match(TokenType.L_BRACKET_T);
            MatchNet();
            match(TokenType.R_BRACKET_T);
        }

        // Gate Declaration
        public void GateDeclaration()
        {
            int line = CurrentLine();

            MatchNet();

            match(TokenType.EQUAL_T);

            Token gate = GateType();

            match(TokenType.L_BRACKET_T);

            int inputCount = 0;

            if (Peek() != TokenType.R_BRACKET_T)
            {
                inputCount = Arguments();
            }

            match(TokenType.R_BRACKET_T);

            if (Peek() != TokenType.ENDL_T)
            {
                throw Error("E02", "Expected end of line");
            }

            CheckGateInputCount(
                gate.TokenType,
                inputCount,
                line
            );
        }

        // Gate Type
        public Token GateType()
        {
            TokenType? token = Peek();

            if (token == TokenType.DFF_T)
            {
                throw Error("E10", "DFF is unsupported");
            }

            if (IsGate(token))
            {
                return match(token.Value);
            }

            if (IsNetName(token))
            {
                throw Error(
                    "E01",
                    "Unknown gate type: " +
                    TokenStream[InputPointer].Lex
                );
            }

            throw Error("E02", "Expected gate type");
        }

        // Arguments
        public int Arguments()
        {
            MatchNet();

            return 1 + MoreArguments();
        }

        // More Arguments
        public int MoreArguments()
        {
            int count = 0;

            while (Peek() == TokenType.COMMA_T)
            {
                match(TokenType.COMMA_T);

                MatchNet();

                count++;
            }

            return count;
        }

        // Check number of gate inputs
        public void CheckGateInputCount(
            TokenType gate,
            int count,
            int line)
        {
            if (gate == TokenType.NOT_T ||
                gate == TokenType.BUFFER_T)
            {
                if (count != 1)
                {
                    throw new FormatException(
                        $"ERROR E03 line {line}: " +
                        "Gate requires exactly one input"
                    );
                }
            }
            else if (count < 2)
            {
                throw new FormatException(
                    $"ERROR E03 line {line}: " +
                    "Gate requires at least two inputs"
                );
            }
        }

        // Check whether token is a supported gate
        private bool IsGate(TokenType? type)
        {
            return type == TokenType.AND_T ||
                   type == TokenType.OR_T ||
                   type == TokenType.NAND_T ||
                   type == TokenType.NOR_T ||
                   type == TokenType.XOR_T ||
                   type == TokenType.XNOR_T ||
                   type == TokenType.NOT_T ||
                   type == TokenType.BUFFER_T;
        }

        // Check whether token can represent a net name
        private bool IsNetName(TokenType? type)
        {
            return type == TokenType.NET_T ||
                   type == TokenType.INPUT_T ||
                   type == TokenType.OUTPUT_T ||
                   type == TokenType.DFF_T ||
                   type == TokenType.VDD_T ||
                   type == TokenType.GND_T ||
                   IsGate(type);
        }

        // Match net name
        private Token MatchNet()
        {
            if (IsNetName(Peek()))
            {
                Token token = TokenStream[InputPointer];

                InputPointer++;

                return token;
            }

            throw Error("E02", "Expected net name");
        }

        // Match expected token
        public Token match(TokenType expectedToken)
        {
            if (Peek() == expectedToken)
            {
                Token token = TokenStream[InputPointer];

                InputPointer++;

                return token;
            }

            throw Error(
                "E02",
                "Expected " + expectedToken +
                ", found " +
                (Peek()?.ToString() ?? "End of file")
            );
        }

        // Peek at token without consuming it
        private TokenType? Peek(int offset = 0)
        {
            int index = InputPointer + offset;

            if (index >= 0 && index < TokenStream.Count)
            {
                return TokenStream[index].TokenType;
            }

            return null;
        }

        // Get current line number
        private int CurrentLine()
        {
            if (InputPointer < TokenStream.Count)
            {
                return TokenStream[InputPointer].LineNumber;
            }

            if (TokenStream.Count > 0)
            {
                return TokenStream[
                    TokenStream.Count - 1
                ].LineNumber;
            }

            return 1;
        }

        // Generate error message
        private FormatException Error(
            string code,
            string message)
        {
            return new FormatException(
                $"ERROR {code} line {CurrentLine()}: {message}"
            );
        }
    }
}