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

            if (token == TokenType.INPUT_T)
            {
                InputDeclaration();
            }
            else if (token == TokenType.OUTPUT_T)
            {
                OutputDeclaration();
            }
            else if (token == TokenType.NET_T)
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
            match(TokenType.NET_T);
            match(TokenType.R_BRACKET_T);
        }

        // Output Declaration
        public void OutputDeclaration()
        {
            match(TokenType.OUTPUT_T);
            match(TokenType.L_BRACKET_T);
            match(TokenType.NET_T);
            match(TokenType.R_BRACKET_T);
        }

        // Gate Declaration
        public void GateDeclaration()
        {
            int line = CurrentLine();

            match(TokenType.NET_T);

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

            if (token == TokenType.NET_T ||
                token == TokenType.INPUT_T ||
                token == TokenType.OUTPUT_T ||
                token == TokenType.VDD_T ||
                token == TokenType.GND_T)
            {
                throw Error(
                    "E01",
                    "Unknown gate type: " +
                    TokenStream[InputPointer].Lex
                );
            }

            throw Error("E02", "Expected gate type");
        }

        // Single Argument
        public void Argument()
        {
            TokenType? token = Peek();

            if (token == TokenType.NET_T)
            {
                match(TokenType.NET_T);
            }
            else if (token == TokenType.VDD_T)
            {
                match(TokenType.VDD_T);
            }
            else if (token == TokenType.GND_T)
            {
                match(TokenType.GND_T);
            }
            else
            {
                throw Error("E02", "Invalid argument");
            }
        }

        // Arguments
        public int Arguments()
        {
            Argument();

            return 1 + MoreArguments();
        }

        // More Arguments
        public int MoreArguments()
        {
            int count = 0;

            while (Peek() == TokenType.COMMA_T)
            {
                match(TokenType.COMMA_T);

                Argument();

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

        // Peek at current token
        private TokenType? Peek()
        {
            if (InputPointer < TokenStream.Count)
            {
                return TokenStream[InputPointer].TokenType;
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