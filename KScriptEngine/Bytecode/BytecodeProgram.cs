using System;
using System.Collections.Generic;
using System.Linq;
using KScript.AST;
using KScript.KSystem.BuiltIn;

namespace KScript.Bytecode;

internal enum Op
{
    Constant, String, Regex, Load, Declare, CheckLocal, Assign, Binary, Unary, Dot, Index, List, Tuple, Set, Dict, Range,
    Pop, EnterScope, LeaveScope, Jump, IfFalse, IfFalseNumber, IfFalseLogical, IfTrueLogical,
    Truth, Closure, Define, Call, Return, Assert, Throw,
    Duplicate, IfNull, MatchCase, IteratorOpen, IteratorNext, IteratorClose
}

internal readonly record struct Instruction(Op Op, object Operand, int Line);
internal readonly record struct IteratorBranch(int Slot, string Name, int End)
{
    public override string ToString() => $"{Name} / [{Slot}] / {End}";
}
internal sealed record Chunk(int Id, string Name, ParameterList Parameters, Instruction[] Code);
public sealed record BytecodeRow(int Chunk, string Function, int Offset, string Operation, string Operand, int Line);
public sealed record SyntaxRow(int Line, int Column, string Kind, string Text, int Depth = 0);
public sealed record BytecodeInspection(SyntaxRow[] Tokens, SyntaxRow[] Syntax, BytecodeRow[] Bytecode, Exception Error);

public sealed class BytecodeProgram
{
    internal Chunk[] Chunks { get; }
    internal BytecodeProgram(Chunk[] chunks) => Chunks = chunks;

    public static BytecodeProgram Compile(string source) => Compiler.Compile(new Evaluator(source).SyntaxTree());

    public BytecodeRow[] Disassemble() => Chunks.SelectMany(chunk => chunk.Code.Select((ins, i) =>
        new BytecodeRow(chunk.Id, chunk.Name, i, ins.Op.ToString(),
            ins.Op is Op.String or Op.Regex ? System.Text.Json.JsonSerializer.Serialize((string)ins.Operand) :
                DescribeOperand(ins.Operand), ins.Line))).ToArray();

    private static string DescribeOperand(object operand) => operand switch
    {
        ASTLeaf leaf => leaf.Text,
        BinaryExpr binary => binary.Operator == "=" ? $"{binary.Left} =" : $"{binary.Left} {binary.Operator}",
        MonadExpr mono => string.Join(" ", mono.Operators.Reverse()),
        Dot dot => dot.Name,
        KString text => System.Text.Json.JsonSerializer.Serialize(text.ToString()),
        _ => Convert.ToString(operand, System.Globalization.CultureInfo.InvariantCulture) ?? ""
    };

    public static SyntaxRow[] Tokens(string source)
    {
        var lexer = new Lexer(source);
        lexer.ReadAll();
        return ReadTokens(lexer);
    }

    public static BytecodeInspection Inspect(string source)
    {
        SyntaxRow[] tokens = [];
        SyntaxRow[] syntax = [];
        try
        {
            var lexer = new Lexer(source);
            var evaluator = new Evaluator(lexer);
            tokens = ReadTokens(lexer);
            var tree = evaluator.SyntaxTree();
            syntax = ReadSyntax(tree);
            return new(tokens, syntax, Compiler.Compile(tree).Disassemble(), null);
        }
        catch (Exception error) when (error is ParseException or CompileException)
        {
            return new(tokens, syntax, [], error);
        }
    }

    private static SyntaxRow[] ReadTokens(Lexer lexer)
    {
        var result = new List<SyntaxRow>();
        foreach (Token token in lexer)
        {
            string kind = token.IsNumber() ? "Number" : token.IsString() ? "String" :
                token.IsIdentifier() ? "Identifier" : "Symbol";
            result.Add(new(token.LineNo, token.Column, kind, token.Text));
        }
        return result.ToArray();
    }

    public static SyntaxRow[] InspectSyntax(string source) => ReadSyntax(new Evaluator(source).SyntaxTree());

    private static SyntaxRow[] ReadSyntax(IReadOnlyList<ASTree> tree)
    {
        var result = new List<SyntaxRow>();
        var pending = new Stack<(ASTree Node, int Depth)>();
        foreach (var node in tree.Reverse())
            pending.Push((node, 0));
        while (pending.TryPop(out var item))
        {
            string detail = item.Node switch
            {
                ASTLeaf leaf => leaf.Text,
                BinaryExpr binary => binary.Operator,
                DefStmnt named => named.Name,
                ClassStmnt type => type.Name,
                InstExpr inst => inst.InstName,
                _ => ""
            };
            Token token = item.Node is ASTLeaf leafNode ? leafNode.SourceToken : (item.Node as ASTList)?.StartToken;
            result.Add(new(item.Node.LineNo, token?.Column ?? 0, item.Node.GetType().Name, detail, item.Depth));
            foreach (var child in item.Node.Children.Reverse())
                pending.Push((child, item.Depth + 1));
        }
        return result.ToArray();
    }
}

public sealed class CompileException(string message, int line) : Exception(message)
{
    public int Line { get; } = line;
}
