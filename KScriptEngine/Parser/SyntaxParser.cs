using System;
using System.Collections.Generic;
using KScript.AST;

namespace KScript
{
    internal sealed partial class SyntaxParser
    {
        private const int MaxNesting = 128;
        private readonly Lexer lexer;
        private int nesting;

        internal SyntaxParser(Lexer lexer) => this.lexer = lexer;

        internal ASTree ParseStatement() => ParseStatement(allowClass: true);

        private ASTree ParseStatement(bool allowClass)
        {
            Token start = Current;
            ASTree statement = Keyword(start) switch
            {
                ";" => ParseEmptyStatement(),
                "var" => ParseDeclaration(),
                "def" => ParseFunction(),
                "class" => allowClass ? ParseClass() : throw Error("A class declaration must be at top level."),
                "if" => ParseIf(),
                "while" => ParseWhile(),
                "for" => ParseFor(),
                "foreach" => ParseForeach(),
                "match" => ParseMatch(),
                "try" => ParseTry(),
                "break" or "continue" => new InstExpr([new ASTLeaf(lexer.Read())]),
                "return" => ParseReturn(),
                "using" => ParseImport(),
                _ => ParseExpressionStatement()
            };
            while (Take(";")) { }
            return AtStart(statement, start);
        }

        private NullStmnt ParseEmptyStatement()
        {
            Expect(";");
            return new NullStmnt([]);
        }

        private ASTree ParseExpressionStatement()
        {
            ASTree expression = ParseExpression();
            if (Current.LineNo != lexer.LastTokenLine || !StartsExpression(Current))
                return expression;
            return new PrimaryExpr([expression, new Arguments(ParseSeparated(ParseExpression))]);
        }

        private BlockStmnt ParseBlock()
        {
            Token open = Expect("{");
            EnterNesting(open);
            try
            {
                var statements = new List<ASTree>();
                while (!Take("}"))
                {
                    RequireInput("Expected '}' to close the block.");
                    ASTree statement = ParseStatement(allowClass: false);
                    if (statement is not NullStmnt)
                        statements.Add(statement);
                }
                return AtStart(new BlockStmnt(statements), open);
            }
            finally
            {
                nesting--;
            }
        }

        private DeclareExpr ParseDeclaration()
        {
            Token start = Expect("var");
            var children = new List<ASTree>();
            ReadModifier(children);
            children.AddRange(ParseSeparated<ASTree>(() =>
            {
                var name = new ASTLeaf(ExpectIdentifier());
                return Take("=") ? new ASTList([name, ParseExpression()]) : name;
            }));
            return AtStart(new DeclareExpr(children), start);
        }

        private DefStmnt ParseFunction()
        {
            Token start = Expect("def");
            var children = new List<ASTree>();
            ReadModifier(children);
            children.Add(new ASTLeaf(ExpectIdentifier()));
            children.Add(ParseParameterList());
            children.Add(ParseBlock());
            return AtStart(new DefStmnt(children), start);
        }

        private ClassStmnt ParseClass()
        {
            Token start = Expect("class");
            var children = new List<ASTree> { new ASTLeaf(ExpectIdentifier()) };
            if (Take(":"))
                children.Add(new ASTLeaf(ExpectIdentifier()));
            Token open = Expect("{");
            EnterNesting(open);
            try
            {
                var members = new List<ASTree>();
                while (!Take("}"))
                {
                    if (Take(";"))
                        continue;
                    members.Add(Keyword(Current) switch
                    {
                        "var" => ParseDeclaration(),
                        "def" => ParseFunction(),
                        "using" => ParseImport(),
                        _ => throw Error("Expected a field, method, import, or '}' in the class body.")
                    });
                }
                children.Add(AtStart(new ClassBody(members), open));
                return AtStart(new ClassStmnt(children), start);
            }
            finally
            {
                nesting--;
            }
        }

        private IfStmnt ParseIf()
        {
            Expect("if");
            var branches = new List<ASTree> { ParseExpression(), ParseBlock() };
            while (Take("else"))
            {
                if (!Take("if"))
                {
                    branches.Add(ParseBlock());
                    return new IfStmnt(branches);
                }
                branches.Add(new ASTList([ParseExpression(), ParseBlock()]));
            }
            if (Take("other"))
                branches.Add(ParseBlock());
            return new IfStmnt(branches);
        }

        private WhileStmnt ParseWhile()
        {
            Expect("while");
            return new WhileStmnt([ParseExpression(), ParseBlock()]);
        }

        private ForStmnt ParseFor()
        {
            Expect("for");
            Expect("(");
            ASTree initial = At(";") ? Empty() : At("var") ? ParseDeclaration() : ParseCommaExpression();
            Expect(";");
            ASTree condition = At(";") ? Empty() : ParseExpression();
            Expect(";");
            ASTree update = At(")") ? Empty() : ParseCommaExpression();
            Expect(")");
            return new ForStmnt([initial, condition, update, ParseBlock()]);
        }

        private ForeachStmnt ParseForeach()
        {
            Expect("foreach");
            Expect("(");
            var name = new ASTLeaf(ExpectIdentifier());
            Expect("in");
            ASTree source = ParseExpression();
            Expect(")");
            return new ForeachStmnt([name, source, ParseBlock()]);
        }

        private MatchStmnt ParseMatch()
        {
            Expect("match");
            var children = new List<ASTree> { ParseExpression() };
            while (At("when") || At("{"))
            {
                var arm = new List<ASTree>();
                while (Take("when"))
                    arm.Add(ParseExpression());
                arm.Add(ParseBlock());
                children.Add(new ASTList(arm));
            }
            if (Take("default"))
                children.Add(new ASTList([ParseBlock()]));
            return new MatchStmnt(children);
        }

        private ExceptionStmnt ParseTry()
        {
            Expect("try");
            BlockStmnt body = ParseBlock();
            Expect("catch");
            ASTree name = Empty();
            if (Take("("))
            {
                name = new ASTLeaf(ExpectIdentifier());
                Expect(")");
            }
            return new ExceptionStmnt([body, name, ParseBlock()]);
        }

        private InstExpr ParseReturn()
        {
            var keyword = new ASTLeaf(Expect("return"));
            return new InstExpr([keyword, StartsExpression(Current) ? ParseExpression() : Empty()]);
        }

        private InstExpr ParseImport()
        {
            var keyword = new ASTLeaf(Expect("using"));
            var module = new StringLiteral(ExpectString());
            var names = Take(":") ? ParseSeparated<ASTree>(() => new ASTLeaf(ExpectIdentifier())) : [];
            return new InstExpr([keyword, module, new ASTList(names)]);
        }

        private ASTree ParseCommaExpression()
        {
            return new CommaExpr(ParseSeparated(ParseExpression));
        }

        private ParameterList ParseParameterList()
        {
            Token open = Expect("(");
            return AtStart(ParseParameters(")"), open);
        }

        private ParameterList ParseParameters(string end)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var parameters = ParseSeparated<ASTree>(() =>
            {
                var parts = new List<ASTree>();
                ReadModifier(parts);
                Token name = ExpectIdentifier();
                if (!names.Add(name.Text))
                    throw new ParseException($"Duplicate parameter '{name.Text}'.", name);
                if (parts.Count != 0 && At(",") && lexer.Peek(1) is Token next
                    && next != Token.EOF && Keyword(next) != end)
                    throw Error("A variadic parameter must be last.");
                var leaf = new ASTLeaf(name);
                if (parts.Count == 0)
                    return leaf;
                parts.Add(leaf);
                return new ASTList(parts);
            }, end);
            return new ParameterList(parameters);
        }

        private void ReadModifier(List<ASTree> children)
        {
            if (At("@") || At("*"))
                children.Add(new Modifier([new ASTLeaf(lexer.Read())]));
        }

        // Delimited lists own their separator and terminator. Empty elements are never synthesized.
        private List<T> ParseSeparated<T>(Func<T> parseItem, string end = null)
        {
            var items = new List<T>();
            if (end == null)
            {
                do { items.Add(parseItem()); }
                while (Take(","));
                return items;
            }

            if (Take(end))
                return items;
            do
            {
                items.Add(parseItem());
                if (Take(end))
                    return items;
                if (!Take(","))
                    throw Error($"Expected ',' or '{end}'.");
            } while (!Take(end));
            return items;
        }

        private static readonly HashSet<string> ReservedWords = new(StringComparer.Ordinal)
        {
            "if", "else", "other", "for", "foreach", "while", "match", "when", "default",
            "try", "catch", "var", "def", "class", "extends", "func", "return", "break",
            "continue", "using", "new", "throw", "assert", "del"
        };

        private Token Current => lexer.Peek(0);
        private static string Keyword(Token token) => token is IdToken or SymToken ? token.Text : null;
        private bool At(string text) => Keyword(Current) == text;

        private bool Take(string text)
        {
            if (!At(text))
                return false;
            lexer.Read();
            return true;
        }

        private Token Expect(string text)
        {
            if (!At(text))
                throw Error($"Expected '{text}'.");
            return lexer.Read();
        }

        private Token ExpectIdentifier(bool member = false)
        {
            if (Current is not IdToken || !member && ReservedWords.Contains(Current.Text))
                throw Error(member ? "Expected a member name." : "Expected an identifier.");
            return lexer.Read();
        }

        private Token ExpectString()
        {
            if (!Current.IsString())
                throw Error("Expected a string literal.");
            return lexer.Read();
        }

        private ParseException Error(string message) => new(message, Current);

        private void RequireInput(string message)
        {
            if (Current == Token.EOF)
                throw Error(message);
        }

        private void EnterNesting(Token token)
        {
            if (nesting == MaxNesting && token != Token.EOF)
                throw new ParseException($"Syntax nesting exceeds {MaxNesting}.", token);
            nesting++;
        }

        private static T AtStart<T>(T node, Token start) where T : ASTree
        {
            if (node is ASTList list && list.StartToken == null)
                list.StartToken = start;
            return node;
        }

        private static ASTList Empty() => new([]);
    }
}
