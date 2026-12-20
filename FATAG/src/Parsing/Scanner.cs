using System.Text;
using System.Text.RegularExpressions;

public enum TokenType
{
    NET_T,
    AND_T, OR_T, XOR_T,
    NAND_T, NOR_T, XNOR_T, NOT_T,
    BUFFER_T, DFF_T,
    VDD_T, GND_T, EQUAL_T,
    L_BRACKET_T, R_BRACKET_T, COMMA_T, 
    INPUT_T, OUTPUT_T,
    ENDL_T
}

namespace FATAG.Parsing
{
    public class Token
    {
        public string Lex;
        public TokenType TokenType;
        public int Line;

        public Token(TokenType tokenType, string lex, int line)
        {
            this.Lex = lex;
            this.TokenType = tokenType;
            this.Line = line;
        }

        public Token() { }
    }    
    
    public class Scanner
    {
        public List<Token> Tokens = new List<Token>();
        Dictionary<string, TokenType> reservedWords = new Dictionary<string, TokenType>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, TokenType> operators = new Dictionary<string, TokenType>();
        public static List<string> ErrorList = new List<string>();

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
            operators.Add("=", TokenType.EQUAL_T);
            
            operators.Add("(", TokenType.L_BRACKET_T);
            operators.Add(")", TokenType.R_BRACKET_T);
            operators.Add(",", TokenType.COMMA_T);
            
            reservedWords.Add("input", TokenType.INPUT_T);
            reservedWords.Add("output", TokenType.OUTPUT_T);
        }
        
        public void StartScanning(string sourceCode)
        {
            int i = 0;
            bool emptyLine = true;
            int line = 1;
            
            while (i < sourceCode.Length)
            {
                // 'j' stands at the last correct character of a lexeme
                int j = i;
                char currentChar = sourceCode[i];
                StringBuilder currentLexime = new StringBuilder(currentChar.ToString());
                
                if (currentChar == '\n')
                {
                    line++;
                    if (emptyLine)
                    {
                        i++;
                        continue;
                    }
                    
                    TokenType type = TokenType.ENDL_T;
                    Token tok = new Token(type, "\n", line);
                    Tokens.Add(tok);
                    
                    // starting a new line
                    emptyLine = true;
                    i++;
                    continue;
                }
                
                if (Char.IsWhiteSpace(currentChar))
                {
                    i++;
                    continue;
                }
                
                // tokenizes identifiers
                if (IsIdentifierChar(currentChar))
                {
                    emptyLine = false;
                    while (j + 1 < sourceCode.Length)
                    {
                        currentChar = sourceCode[++j];
                        if (IsIdentifierChar(currentChar))
                        {
                            currentLexime.Append(currentChar);
                        }
                        else
                        {
                            // incorrect character, trace back
                            j--;
                            break;
                        }
                    }

                    // go to the next lexeme
                    i = j + 1;
                    FindTokenClass(currentLexime.ToString(), line);
                }

                else if (currentChar == '#')
                {;
                    // ignore the rest of the line
                    while (i < sourceCode.Length && sourceCode[i] != '\n')
                        i++;
                }
                
                // operation
                else
                {
                    emptyLine = false;
                    i = j + 1;
                    FindTokenClass(currentChar.ToString(), line);
                }
            }
            
            if (!emptyLine) Tokens.Add(new Token(TokenType.ENDL_T, "\n", line));
        }

        private bool IsIdentifierChar(char c)
        {
            return char.IsAsciiLetterOrDigit(c) || Regex.IsMatch(c.ToString(), @"^[_.[\]$]$"); 
        }
        
        public virtual void FindTokenClass(string lex, int line)
        {
            Token tok = new Token();
            tok.Lex = lex;
            tok.Line = line;

            //Is it a reserved word?
            if (reservedWords.TryGetValue(tok.Lex, out var tokenType))
            {
                tok.TokenType = tokenType;
                Tokens.Add(tok);
                return;
            }

            //Is it an identifier?
            if (IsIdentifier(tok.Lex))
            {
                tok.TokenType = TokenType.NET_T;
                Tokens.Add(tok);
                return;
            }

            //Is it an operator?
            if (IsOperator(tok.Lex))
            {
                tok.TokenType = operators[tok.Lex];
                Tokens.Add(tok);
                return;
            }

            //Is it an undefined?
            ErrorList.Add(tok.Lex);
        }

        private bool IsIdentifier(string lex)
        {
            return Regex.IsMatch(lex, @"^[a-zA-Z0-9_.[\]$]*$");
        }

        private bool IsOperator(string lex)
        {
            return operators.ContainsKey(lex);
        }
    }
}