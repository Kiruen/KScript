using System;
using System.Collections.Generic;
using KScript.AST;
using KScript.KSystem.BuiltIn;

namespace KScript.Bytecode;

internal sealed class Compiler
{
    private readonly List<Chunk> chunks = [];

    internal static BytecodeProgram Compile(IReadOnlyList<ASTree> statements)
    {
        var compiler = new Compiler();
        compiler.AddChunk("<script>", null, statements);
        return new(compiler.chunks.ToArray());
    }

    private int AddChunk(string name, ParameterList parameters, IEnumerable<ASTree> statements)
    {
        int id = chunks.Count;
        chunks.Add(null);
        var builder = new Builder(this);
        builder.Sequence(statements);
        builder.Emit(Op.Return, 0);
        chunks[id] = new(id, name, parameters, builder.Code.ToArray());
        return id;
    }

    private sealed class Loop(int scope)
    {
        internal int Scope { get; } = scope;
        internal List<int> Breaks { get; } = [];
        internal List<int> Continues { get; } = [];
    }

    private sealed class Builder(Compiler compiler)
    {
        internal List<Instruction> Code { get; } = [];
        private readonly Stack<Loop> loops = new();
        private int scope;

        internal int Emit(Op op, int line, object operand = null)
        {
            Code.Add(new(op, operand, line));
            return Code.Count - 1;
        }

        private void Patch(int branch, int target) => Code[branch] = Code[branch] with { Operand = target };

        internal void Sequence(IEnumerable<ASTree> nodes)
        {
            bool first = true;
            foreach (ASTree node in nodes)
            {
                if (node is NullStmnt)
                    continue;
                if (!first)
                    Emit(Op.Pop, node.LineNo);
                Visit(node);
                first = false;
            }
            if (first)
                Emit(Op.Constant, 0);
        }

        private void Enter(int line)
        {
            scope++;
            Emit(Op.EnterScope, line);
        }

        private void Leave(int line)
        {
            scope--;
            Emit(Op.LeaveScope, line);
        }

        private void Visit(ASTree node)
        {
            int line = node.LineNo;
            switch (node)
            {
                case NumberLiteral number:
                    Emit(Op.Constant, line, number.Value);
                    break;
                case ExprStringLiteral:
                    throw Unsupported(node);
                case RegexLiteral regex:
                    Emit(Op.Regex, line, regex.Value);
                    break;
                case StringLiteral text:
                    Emit(Op.String, line, text.Value);
                    break;
                case VarName name:
                    Emit(Op.Load, line, name.Name);
                    break;
                case DeclareExpr declaration when !declaration.IsStatic:
                    foreach (ASTree item in declaration)
                    {
                        string binding = ((ASTLeaf)item[0]).Text;
                        Emit(Op.CheckLocal, line, binding);
                        if (item.ChildrenCount == 2) Visit(item[1]);
                        else Emit(Op.Constant, line);
                        Emit(Op.Declare, line, binding);
                    }
                    Emit(Op.Constant, line);
                    break;
                case BlockStmnt block:
                    Enter(line);
                    Sequence(block);
                    Leave(line);
                    break;
                case BinaryExpr binary:
                    Binary(binary);
                    break;
                case ConditionalExpr:
                    Visit(node[0]);
                    int no = Emit(Op.IfFalseNumber, line);
                    Visit(node[1]);
                    int end = Emit(Op.Jump, line);
                    Patch(no, Code.Count);
                    Visit(node[2]);
                    Patch(end, Code.Count);
                    break;
                case MonadExpr unary:
                    Visit(unary.Operand);
                    Emit(Op.Unary, line, unary);
                    break;
                case PrimaryExpr primary:
                    Visit(primary.Operand);
                    for (int i = 1; i < primary.ChildrenCount; i++)
                    {
                        switch (primary[i])
                        {
                            case Arguments args:
                                foreach (var arg in args) Visit(arg);
                                Emit(Op.Call, args.LineNo, args.Length);
                                break;
                            case Dot dot:
                                Emit(Op.Dot, dot.LineNo, dot);
                                break;
                            case ArrayRef index:
                                Visit(index.Index);
                                Emit(Op.Index, index.LineNo);
                                break;
                            default: throw Unsupported(primary[i]);
                        }
                    }
                    break;
                case IfStmnt branch:
                    Branch(branch);
                    break;
                case WhileStmnt loop:
                    Repeat(loop.LineNo, null, loop.Condition, loop.Body, null);
                    break;
                case ForStmnt loop:
                    Repeat(loop.LineNo, loop.Initial, loop.Condition, loop.Body, loop.SideEffect);
                    break;
                case ForeachStmnt loop:
                    Iterate(loop);
                    break;
                case MatchStmnt match:
                    Match(match);
                    break;
                case CommaExpr comma:
                    Sequence(comma);
                    break;
                case DefStmnt function when !function.IsStatic:
                    Emit(Op.Closure, line, compiler.AddChunk(function.Name, function.Parameters, [function.Body]));
                    Emit(Op.Define, line, function.Name);
                    break;
                case LambdaExpr lambda:
                    Emit(Op.Closure, line, compiler.AddChunk("<lambda>", lambda.Parameters, [lambda.Body]));
                    break;
                case InstExpr instruction:
                    Flow(instruction);
                    break;
                case ListLiteral:
                case LValueTuple:
                case SetOrDictLiteral:
                    ASTree values = node[0];
                    foreach (ASTree item in values) Visit(item);
                    Op op = node is ListLiteral ? Op.List : node is LValueTuple ? Op.Tuple :
                        values.ChildrenCount > 0 && values[0] is BinaryExpr { Operator: ":" } ? Op.Dict : Op.Set;
                    Emit(op, line, values.ChildrenCount);
                    break;
                case RangeExpr range:
                    if (range.LeftBound != null) Visit(range.LeftBound); else Emit(Op.Constant, line, double.MinValue);
                    if (range.RightBound != null) Visit(range.RightBound); else Emit(Op.Constant, line, double.MaxValue);
                    Emit(Op.Range, line, range.LeftSym + range.RightSym);
                    break;
                case ASTList empty when empty.IsEmpty && empty.GetType() == typeof(ASTList):
                    Emit(Op.Constant, line);
                    break;
                default: throw Unsupported(node);
            }
        }

        private void Iterate(ForeachStmnt node)
        {
            int line = node.LineNo;
            Enter(line);
            Visit(node.Enumrator);
            int slot = Code.Count;
            Emit(Op.IteratorOpen, line, slot);
            int next = Emit(Op.IteratorNext, line);
            var loop = new Loop(scope);
            loops.Push(loop);
            Visit(node.Body);
            loops.Pop();
            Emit(Op.Pop, line);
            foreach (int jump in loop.Continues) Patch(jump, next);
            Emit(Op.Jump, line, next);
            foreach (int jump in loop.Breaks) Patch(jump, Code.Count);
            Code[next] = Code[next] with { Operand = new IteratorBranch(slot, node.Status, Code.Count) };
            Emit(Op.IteratorClose, line, slot);
            Leave(line);
            Emit(Op.Constant, line);
        }

        private void Match(MatchStmnt node)
        {
            int line = node.LineNo;
            Visit(node.Sample);
            Emit(Op.Duplicate, line);
            int skipNull = Emit(Op.IfNull, line);
            var exits = new List<int>();
            for (int i = 1; i < node.ChildrenCount; i++)
            {
                ASTree arm = node[i];
                if (arm.ChildrenCount == 1)
                {
                    Emit(Op.Pop, line);
                    Visit(arm[0]);
                    exits.Add(Emit(Op.Jump, line));
                    break;
                }
                var hits = new List<int>();
                for (int j = 0; j < arm.ChildrenCount - 1; j++)
                {
                    Emit(Op.Duplicate, line);
                    Visit(arm[j]);
                    Emit(Op.MatchCase, arm[j].LineNo);
                    hits.Add(Emit(Op.IfTrueLogical, arm[j].LineNo));
                }
                int next = Emit(Op.Jump, line);
                foreach (int hit in hits) Patch(hit, Code.Count);
                Emit(Op.Pop, line);
                Visit(arm[arm.ChildrenCount - 1]);
                exits.Add(Emit(Op.Jump, line));
                Patch(next, Code.Count);
            }
            Patch(skipNull, Code.Count);
            Emit(Op.Pop, line);
            Emit(Op.Constant, line);
            foreach (int exit in exits) Patch(exit, Code.Count);
        }

        private void Binary(BinaryExpr node)
        {
            string op = node.Operator;
            int line = node.LineNo;
            if (BasicParser.operators[op].Level == BasicParser.ASSIGN_OP)
            {
                if (node.Left is not VarName)
                    throw new CompileException("VM assignment requires a name.", line);
                Visit(node.Right);
                Emit(Op.Assign, line, node);
            }
            else if (op is "&&" or "and" or "||" or "or")
            {
                bool or = op is "||" or "or";
                Visit(node.Left);
                int shortcut = Emit(or ? Op.IfTrueLogical : Op.IfFalseLogical, line);
                Visit(node.Right);
                Emit(Op.Truth, line);
                int end = Emit(Op.Jump, line);
                Patch(shortcut, Code.Count);
                Emit(Op.Constant, line, or ? 1D : 0D);
                Patch(end, Code.Count);
            }
            else
            {
                Visit(node.Left);
                Visit(node.Right);
                Emit(Op.Binary, line, node);
            }
        }

        private void Branch(IfStmnt node)
        {
            var exits = new List<int>();
            TestArm(node.Condition, node.ThenBlock);
            for (int i = 2; i < node.ChildrenCount; i++)
            {
                if (node[i] is BlockStmnt otherwise)
                {
                    Visit(otherwise);
                    foreach (int exit in exits) Patch(exit, Code.Count);
                    return;
                }
                TestArm(node[i][0], node[i][1]);
            }
            Emit(Op.Constant, node.LineNo);
            foreach (int exit in exits) Patch(exit, Code.Count);

            void TestArm(ASTree condition, ASTree body)
            {
                Visit(condition);
                int skip = Emit(Op.IfFalse, condition.LineNo);
                Visit(body);
                exits.Add(Emit(Op.Jump, node.LineNo));
                Patch(skip, Code.Count);
            }
        }

        private void Repeat(int line, ASTree initial, ASTree condition, ASTree body, ASTree update)
        {
            Enter(line);
            if (initial != null)
            {
                Visit(initial);
                Emit(Op.Pop, line);
            }
            int start = Code.Count;
            int end = -1;
            if (!condition.IsEmpty)
            {
                Visit(condition);
                end = Emit(Op.IfFalseNumber, condition.LineNo);
            }
            var loop = new Loop(scope);
            loops.Push(loop);
            Visit(body);
            loops.Pop();
            Emit(Op.Pop, line);
            foreach (int jump in loop.Continues) Patch(jump, Code.Count);
            if (update != null)
            {
                Visit(update);
                Emit(Op.Pop, line);
            }
            Emit(Op.Jump, line, start);
            if (end >= 0) Patch(end, Code.Count);
            foreach (int jump in loop.Breaks) Patch(jump, Code.Count);
            Leave(line);
            Emit(Op.Constant, line);
        }

        private void Flow(InstExpr node)
        {
            int line = node.LineNo;
            switch (node.InstName)
            {
                case "return":
                    Visit(node.MainArg);
                    Emit(Op.Return, line);
                    break;
                case "break":
                case "continue":
                    Loop loop = loops.Peek();
                    for (int i = scope; i > loop.Scope; i--)
                        Emit(Op.LeaveScope, line);
                    (node.InstName == "break" ? loop.Breaks : loop.Continues).Add(Emit(Op.Jump, line));
                    break;
                case "assert":
                case "throw":
                    Visit(node.MainArg);
                    Emit(node.InstName == "assert" ? Op.Assert : Op.Throw, line);
                    break;
                default: throw Unsupported(node);
            }
        }

        private static CompileException Unsupported(ASTree node) =>
            new($"VM does not support {(node is InstExpr inst ? inst.InstName : node.GetType().Name)} yet. Use the AST engine.", Math.Max(1, node.LineNo));
    }
}
