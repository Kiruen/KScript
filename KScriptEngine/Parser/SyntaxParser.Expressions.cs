using System.Collections.Generic;
using System.Linq;
using KScript.AST;

namespace KScript
{
    internal sealed partial class SyntaxParser
    {
        private static readonly Dictionary<string, (int Level, bool LeftAssociative)> Infix =
            BasicParser.operators.ToDictionary(item => item.Key,
                item => (item.Value.Level, item.Value.LeftAssoc));
        private const int ConditionalPrecedence = 0;

        private ASTree ParseExpression() => ParseExpression(int.MinValue);

        // Precedence climbing: the right operand can include tighter operators.
        private ASTree ParseExpression(int minimumPrecedence, bool stopAtColon = false)
        {
            Token start = Current;
            EnterNesting(start);
            try
            {
                ASTree left = ParsePrefix();
                while (Current is SymToken op)
                {
                    if (op.Text == "?")
                    {
                        if (ConditionalPrecedence < minimumPrecedence)
                            break;
                        left = AtStart(ParseConditional(left, stopAtColon), start);
                        continue;
                    }
                    if ((stopAtColon && op.Text == ":") ||
                        !Infix.TryGetValue(op.Text, out var binding) || binding.Level < minimumPrecedence)
                        break;

                    lexer.Read();
                    int rightPrecedence = binding.Level + (binding.LeftAssociative ? 1 : 0);
                    ASTree right = ParseExpression(rightPrecedence, stopAtColon);
                    left = AtStart(new BinaryExpr([left, new ASTLeaf(op), right]), start);
                }
                return left;
            }
            finally
            {
                nesting--;
            }
        }

        private ASTree ParseConditional(ASTree condition, bool stopAtColon)
        {
            var question = new ASTLeaf(Expect("?"));
            ASTree whenTrue = ParseExpression(int.MinValue, stopAtColon: true);
            if (!Take(":"))
                return new BinaryExpr([condition, question, whenTrue]);
            ASTree whenFalse = ParseExpression(ConditionalPrecedence, stopAtColon);
            return new ConditionalExpr([condition, whenTrue, whenFalse]);
        }

        private ASTree ParsePrefix()
        {
            Token start = Current;
            if (!IsPrefix(start))
                return ParsePostfix();

            var children = new List<ASTree>();
            do { children.Add(new ASTLeaf(lexer.Read())); }
            while (IsPrefix(Current));
            children.Add(ParsePostfix());
            return AtStart(new MonadExpr(children), start);
        }

        private ASTree ParsePostfix()
        {
            Token start = Current;
            ASTree atom = ParseAtom();
            List<ASTree> chain = null;
            while (true)
            {
                Token open = Current;
                Postfix suffix;
                if (Take("("))
                    suffix = new Arguments(ParseSeparated(ParseExpression, ")"));
                else if (Take("["))
                {
                    suffix = new ArrayRef([ParseExpression()]);
                    Expect("]");
                }
                else if (Take("."))
                    suffix = new Dot([new ASTLeaf(ExpectIdentifier(member: true))]);
                else
                    break;

                chain ??= [atom];
                chain.Add(AtStart(suffix, open));
            }
            return chain == null ? atom : AtStart(new PrimaryExpr(chain), start);
        }

        private ASTree ParseAtom()
        {
            Token start = Current;
            if (start.IsNumber())
                return new NumberLiteral(lexer.Read());
            if (start.IsString())
                return new StringLiteral(lexer.Read());

            switch (Keyword(start))
            {
                case "(":
                    lexer.Read();
                    ASTree expression = ParseExpression();
                    Expect(")");
                    return expression;
                case "[":
                    lexer.Read();
                    return AtStart(new ListLiteral([ParseInitialList("]")]), start);
                case "{":
                    lexer.Read();
                    return AtStart(new SetOrDictLiteral([ParseSetOrDictionaryItems()]), start);
                case "`":
                    lexer.Read();
                    return AtStart(new LValueTuple([ParseInitialList("`")]), start);
                case "#":
                    return AtStart(ParseRange(), start);
                case "%":
                    lexer.Read();
                    return new ExprStringLiteral(ExpectString());
                case "/":
                    lexer.Read();
                    return new RegexLiteral(ExpectString());
                case "func":
                    lexer.Read();
                    return AtStart(new LambdaExpr([ParseParameterList(), ParseBlock()]), start);
                case "$":
                    lexer.Read();
                    return AtStart(ParseArrowLambda(), start);
                case "new":
                case "assert":
                case "throw":
                case "del":
                    return new InstExpr([new ASTLeaf(lexer.Read()), ParseExpression()]);
                default:
                    if (start is IdToken && !ReservedWords.Contains(start.Text))
                        return new VarName(lexer.Read());
                    throw Error("Expected an expression.");
            }
        }

        private InitalList ParseInitialList(string end) => new(ParseSeparated(ParseExpression, end));

        private LambdaExpr ParseArrowLambda()
        {
            ParameterList parameters;
            if (At("("))
            {
                parameters = ParseParameterList();
                Expect("=>");
            }
            else
                parameters = ParseParameters("=>");
            ASTree body = At("{") ? ParseBlock() : ParseExpression();
            return new LambdaExpr([parameters, body]);
        }

        private InitalList ParseSetOrDictionaryItems()
        {
            bool? dictionary = null;
            return new InitalList(ParseSeparated(() =>
            {
                Token itemStart = Current;
                // A colon at this level separates a key from its value. Nested expressions
                // and the value itself use the normal operator table.
                ASTree item = ParseExpression(int.MinValue, stopAtColon: true);
                if (At(":"))
                {
                    var separator = new ASTLeaf(lexer.Read());
                    item = AtStart(new BinaryExpr([item, separator, ParseExpression()]), itemStart);
                }
                bool pair = item is BinaryExpr binary && binary.Operator == ":";
                if (dictionary.HasValue && dictionary.Value != pair)
                    throw new ParseException("Expected all entries to be values or all to be key-value pairs.", itemStart);
                dictionary = pair;
                return item;
            }, "}"));
        }

        private RangeExpr ParseRange()
        {
            Expect("#");
            if (!At("[") && !At("("))
                throw Error("Expected '[' or '(' after '#'.");
            var open = new ASTLeaf(lexer.Read());
            ASTree lower = At(",") ? Empty() : ParseExpression();
            Expect(",");
            ASTree upper = At("]") || At(")") ? Empty() : ParseExpression();
            if (!At("]") && !At(")"))
                throw Error("Expected ']' or ')' to close the range.");
            return new RangeExpr([open, lower, upper, new ASTLeaf(lexer.Read())]);
        }

        private static bool IsPrefix(Token token) =>
            Keyword(token) is "@" or "-" or "!" or "~" or "&" or "not";

        private static bool StartsExpression(Token token) =>
            token.IsNumber() || token.IsString() || IsPrefix(token)
            || (token is IdToken && !ReservedWords.Contains(token.Text))
            || Keyword(token) is "(" or "[" or "{" or "`" or "#" or "%" or "/"
                or "func" or "$" or "new" or "assert" or "throw" or "del";
    }
}
