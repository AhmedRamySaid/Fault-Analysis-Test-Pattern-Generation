using System;
using System.Collections.Generic;
using System.Text;

public enum TokenType
{
    NET_T,
    AND_T, OR_T, XOR_T,
    NAND_T, NOR_T, XNOR_T, NOT_T,
    BUFFER_T, DFF_T,
    VDD_T, GND_T, EQUAL_T,
    L_BRACKET_T, R_BRACKET_T, COMMA_T,
    INPUT_T, OUTPUT_T,
    ENDL_T, INVALID_T
}

namespace FATAG.Parsing
{
    public class Token
    {
        public string Lex = "";
        public TokenType TokenType;
        public int LineNumber = 1;

        public Token(TokenType tokenType, string lex, int lineNumber = 1)
        {
            TokenType = tokenType;
            Lex = lex;
            LineNumber = lineNumber;
        }

        public Token() { }
    }

    public class Scanner
    {
        public List<Token> Tokens = new List<Token>();
        public static List<string> ErrorList = new List<string>();

        private int currentLine = 1;

        private Dictionary<string, TokenType> reservedWords =
            new Dictionary<string, TokenType>(StringComparer.OrdinalIgnoreCase);

        private Dictionary<string, TokenType> operators =
            new Dictionary<string, TokenType>();

        public Scanner()
        {
            reservedWords.Add("and", TokenType.AND_T);
            reservedWords.Add("or", TokenType.OR_T);
            reservedWords.Add("xor", TokenType.XOR_T);
            reservedWords.Add("nand", TokenType.NAND_T);
            reservedWords.Add("nor", TokenType.NOR_T);
            reservedWords.Add("xnor", TokenType.XNOR_T);
            reservedWords.Add("not", TokenType.NOT_T);
            reservedWords.Add("buf", TokenType.BUFFER_T);
            reservedWords.Add("buff", TokenType.BUFFER_T);
            reservedWords.Add("dff", TokenType.DFF_T);
            reservedWords.Add("vdd", TokenType.VDD_T);
            reservedWords.Add("gnd", TokenType.GND_T);
            reservedWords.Add("input", TokenType.INPUT_T);
            reservedWords.Add("output", TokenType.OUTPUT_T);

            operators.Add("=", TokenType.EQUAL_T);
            operators.Add("(", TokenType.L_BRACKET_T);
            operators.Add(")", TokenType.R_BRACKET_T);
            operators.Add(",", TokenType.COMMA_T);
        }

        public void StartScanning(string sourceCode)
        {
            Tokens.Clear();
            ErrorList.Clear();
            currentLine = 1;
            sourceCode = sourceCode.Replace("\r\n", "\n").Replace('\r', '\n');

            int i = 0;
            bool emptyLine = true;

            while (i < sourceCode.Length)
            {
                char currentChar = sourceCode[i];

                if (currentChar == '\n')
                {
                    if (!emptyLine)
                        Tokens.Add(new Token(TokenType.ENDL_T, "\n", currentLine));

                    currentLine++;
                    emptyLine = true;
                    i++;
                    continue;
                }

                if (char.IsWhiteSpace(currentChar))
                {
                    i++;
                    continue;
                }

                if (currentChar == '#')
                {
                    while (i < sourceCode.Length && sourceCode[i] != '\n')
                        i++;
                    continue;
                }

                emptyLine = false;

                if (IsIdentifierChar(currentChar))
                {
                    StringBuilder currentLexeme = new StringBuilder();
                    while (i < sourceCode.Length && IsIdentifierChar(sourceCode[i]))
                    {
                        currentLexeme.Append(sourceCode[i]);
                        i++;
                    }
                    FindTokenClass(currentLexeme.ToString());
                }
                else
                {
                    FindTokenClass(currentChar.ToString());
                    i++;
                }
            }

            // Handle the last statement even without a final newline.
            if (!emptyLine)
                Tokens.Add(new Token(TokenType.ENDL_T, "\n", currentLine));
        }

        private bool IsIdentifierChar(char c)
        {
            return (c >= 'a' && c <= 'z') ||
                   (c >= 'A' && c <= 'Z') ||
                   (c >= '0' && c <= '9') ||
                   c == '_' || c == '.' || c == '[' || c == ']' || c == '$';
        }

        private bool IsIdentifier(string lex)
        {
            if (string.IsNullOrEmpty(lex))
                return false;

            foreach (char c in lex)
                if (!IsIdentifierChar(c))
                    return false;

            return true;
        }

        public virtual void FindTokenClass(string lex)
        {
            TokenType type;
            if (reservedWords.TryGetValue(lex, out type))
                Tokens.Add(new Token(type, lex, currentLine));
            else if (IsIdentifier(lex))
                Tokens.Add(new Token(TokenType.NET_T, lex, currentLine));
            else if (operators.TryGetValue(lex, out type))
                Tokens.Add(new Token(type, lex, currentLine));
            else
            {
                Tokens.Add(new Token(TokenType.INVALID_T, lex, currentLine));
                ErrorList.Add($"ERROR E02 line {currentLine}: Invalid token '{lex}'");
            }
        }
    }
}
