using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KScript.AST;
using KScript.Callable;
using KScript.KSystem;
using KScript.KSystem.BuiltIn;

namespace KScript.Bytecode;

public sealed record VmBinding(string Name, string Value, int Scope);
public sealed record VmFrame(int Chunk, string Name, int Offset, int Line);
public sealed record VmSnapshot(bool Finished, long Steps, int Line, VmFrame[] Frames,
    string[] Stack, VmBinding[] Bindings, string Result);

public sealed class VirtualMachine : IDisposable
{
    private sealed class Frame(Chunk chunk, NestedEnv environment)
    {
        internal Chunk Chunk { get; } = chunk;
        internal int Ip { get; set; }
        internal Stack<object> Stack { get; } = new();
        internal Dictionary<int, IEnumerator<object>> Iterators { get; } = [];
        internal NestedEnv Env { get; set; } = environment;

        internal void CloseIterators()
        {
            foreach (var iterator in Iterators.Values) iterator.Dispose();
            Iterators.Clear();
        }
    }

    private sealed record Closure(Chunk Chunk, NestedEnv Captured)
    {
        public override string ToString() => $"<function {Chunk.Name}>";
    }

    private sealed class Overloads : List<Closure>
    {
        public override string ToString() => Count == 0 ? "<function>" : this[0].ToString();
    }

    private readonly BytecodeProgram program;
    private readonly Stack<Frame> frames = new();
    private readonly NestedEnv globals = new();
    private readonly Dictionary<string, object> builtins;
    private bool disposed;

    public VirtualMachine(BytecodeProgram program)
    {
        this.program = program ?? throw new ArgumentNullException(nameof(program));
        EngineInitor.Initial(globals);
        globals.PutInside("main", new KNameSpace("main", globals));
        builtins = globals.Names.ToDictionary(name => name, globals.Get);
        frames.Push(new(program.Chunks[0], globals));
    }

    public object Result { get; private set; }
    public bool Finished => frames.Count == 0;
    public long Steps { get; private set; }
    public int NextLine => CurrentLine();

    public object Run(int instructionLimit = 1_000_000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(instructionLimit);
        for (int i = 0; i < instructionLimit && !Finished; i++)
            Step();
        if (!Finished)
            throw new KException($"Instruction limit ({instructionLimit:N0}) exceeded.", CurrentLine());
        return Result;
    }

    public void Step()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!frames.TryPeek(out Frame frame))
            return;
        Instruction instruction = frame.Chunk.Code[frame.Ip++];
        int line = Math.Max(1, instruction.Line);
        Runtime.Debugger.CurrLineNo = line;
        Steps++;
        var stack = frame.Stack;
        object operand = instruction.Operand;
        try
        {
            switch (instruction.Op)
            {
                case Op.Constant: stack.Push(operand); break;
                case Op.String: stack.Push(KString.Instance((string)operand)); break;
                case Op.Regex: stack.Push(new KRegex((string)operand)); break;
                case Op.Load: stack.Push(frame.Env.Get((string)operand)); break;
                case Op.CheckLocal:
                    if (frame.Env.Contains((string)operand))
                        throw new KException("Reduplicated variable declaration!", line);
                    break;
                case Op.Declare: frame.Env.PutInside((string)operand, stack.Pop()); break;
                case Op.Assign:
                    var assign = (BinaryExpr)operand;
                    object value = stack.Pop();
                    stack.Push(assign.Operator == "=" ? BinaryExpr.Assign(assign.Left, value, frame.Env) :
                        assign.ComputeThenAssign(assign.Operator, value, frame.Env));
                    break;
                case Op.Binary:
                    var binary = (BinaryExpr)operand;
                    object right = stack.Pop();
                    stack.Push(binary.Compute(stack.Pop(), binary.Operator, right));
                    break;
                case Op.Unary:
                    var unary = (MonadExpr)operand;
                    object item = stack.Pop();
                    foreach (string op in unary.Operators)
                    {
                        if (item is double) unary.ComputeNum(op, ref item);
                        else unary.ComputeObj(op, ref item);
                    }
                    stack.Push(item);
                    break;
                case Op.Dot: stack.Push(((Dot)operand).Evaluate(frame.Env, stack.Pop())); break;
                case Op.Index:
                    object index = stack.Pop();
                    stack.Push(ArrayRef.Read(stack.Pop(), index, frame.Env, line));
                    break;
                case Op.List: stack.Push(new KList(PopItems(stack, (int)operand))); break;
                case Op.Tuple: stack.Push(new KTuple(PopItems(stack, (int)operand))); break;
                case Op.Set: stack.Push(new KSet(PopItems(stack, (int)operand))); break;
                case Op.Dict:
                    var pairs = PopItems(stack, (int)operand).Cast<KTuple>();
                    stack.Push(new KDict(pairs.ToDictionary(pair => pair[0], pair => pair[1])));
                    break;
                case Op.Range:
                    var ends = (string)operand;
                    double upper = (double)stack.Pop();
                    stack.Push(new KRange(ends[..1], (double)stack.Pop(), upper, ends[1..]));
                    break;
                case Op.Pop: stack.Pop(); break;
                case Op.EnterScope: frame.Env = new NestedEnv(frame.Env); break;
                case Op.LeaveScope: frame.Env = (NestedEnv)frame.Env.Outer; break;
                case Op.Jump: frame.Ip = (int)operand; break;
                case Op.IfFalse:
                    if (stack.Pop() is not double d || d == 0) frame.Ip = (int)operand;
                    break;
                case Op.IfFalseNumber:
                    if (stack.Pop() is not double condition)
                        throw new KException("Condition must be a number.", line);
                    if (condition == 0) frame.Ip = (int)operand;
                    break;
                case Op.IfFalseLogical:
                    if (!Truth(stack.Pop())) frame.Ip = (int)operand;
                    break;
                case Op.IfTrueLogical:
                    if (Truth(stack.Pop())) frame.Ip = (int)operand;
                    break;
                case Op.Truth: stack.Push(Truth(stack.Pop()) ? 1D : 0D); break;
                case Op.Closure: stack.Push(new Closure(program.Chunks[(int)operand], frame.Env)); break;
                case Op.Define:
                    string name = (string)operand;
                    var closure = (Closure)stack.Pop();
                    if (frame.Env.Contains(name))
                    {
                        if (frame.Env.Get(name) is not Overloads existing)
                            throw new KException($"'{name}' is already defined.", line);
                        existing.RemoveAll(other => other.Chunk.Parameters.Length == closure.Chunk.Parameters.Length &&
                            other.Chunk.Parameters.IsVarParams == closure.Chunk.Parameters.IsVarParams);
                        existing.Add(closure);
                    }
                    else frame.Env.PutInside(name, new Overloads { closure });
                    stack.Push(name);
                    break;
                case Op.Call:
                    object[] args = PopItems(stack, (int)operand);
                    Call(frame, stack.Pop(), args, line);
                    break;
                case Op.Return:
                    object result = stack.Pop();
                    frame.CloseIterators();
                    frames.Pop();
                    if (frames.TryPeek(out Frame caller)) caller.Stack.Push(result);
                    else Result = result;
                    break;
                case Op.Assert:
                    if (!Convert.ToBoolean(stack.Pop(), CultureInfo.InvariantCulture))
                        throw new KException("Assertion failed!", line);
                    stack.Push(1D);
                    break;
                case Op.Throw: throw new KException(Describe(stack.Pop()), line);
                case Op.Duplicate: stack.Push(stack.Peek()); break;
                case Op.IfNull:
                    if (stack.Pop() == null) frame.Ip = (int)operand;
                    break;
                case Op.MatchCase:
                    object pattern = stack.Pop();
                    stack.Push(MatchStmnt.Matches(stack.Pop(), pattern) ? 1D : 0D);
                    break;
                case Op.IteratorOpen:
                    object source = stack.Pop();
                    int attempts = 0;
                    while (source is not IEnumerable<object> && source is KObject wrapper && attempts++ < 256)
                        source = Arguments.Call(wrapper.Read<IFunction>("iterator"), frame.Env);
                    if (source is not IEnumerable<object> items)
                        throw new KException("Value is not iterable.", line);
                    frame.Iterators[(int)operand] = items.GetEnumerator();
                    break;
                case Op.IteratorNext:
                    var branch = (IteratorBranch)operand;
                    var iterator = frame.Iterators[branch.Slot];
                    if (iterator.MoveNext()) frame.Env.PutInside(branch.Name, iterator.Current);
                    else frame.Ip = branch.End;
                    break;
                case Op.IteratorClose:
                    if (frame.Iterators.Remove((int)operand, out var ended)) ended.Dispose();
                    break;
                default: throw new InvalidOperationException($"Unknown opcode {instruction.Op}.");
            }
        }
        catch (KException error) when (error.Location <= 0)
        {
            throw new KException(error.Detail, line, error);
        }
        catch (Exception error) when (error is not KException and not OperationCanceledException)
        {
            throw new KException(error.Message, line, error);
        }
    }

    private void Call(Frame caller, object target, object[] args, int line)
    {
        if (target is IFunction host)
        {
            IFunction function = host[args.Length] ??
                throw new KException($"No overload of '{host.Name}' accepts {args.Length} argument(s).", line);
            caller.Stack.Push(function.Invoke(caller.Env,
                new Arguments(args.Select(arg => (ASTree)new ASTValue(arg)).ToList())
                { StartToken = new SymToken(line, "(") }));
            return;
        }
        Closure closure = target switch
        {
            Closure single => single,
            Overloads overloads => overloads.LastOrDefault(item => !item.Chunk.Parameters.IsVarParams &&
                    item.Chunk.Parameters.Length == args.Length) ??
                overloads.LastOrDefault(item => item.Chunk.Parameters.IsVarParams &&
                    args.Length >= item.Chunk.Parameters.Length - 1),
            _ => throw new KException("Not a function object.", line)
        };
        if (closure == null || !Matches(closure.Chunk.Parameters, args.Length))
            throw new KException($"No overload accepts {args.Length} argument(s).", line);
        if (frames.Count >= 256)
            throw new KException("Stack overflow!", line);

        var environment = new NestedEnv(closure.Captured);
        ParameterList parameters = closure.Chunk.Parameters;
        parameters.IniVarParams(environment);
        for (int i = 0; i < args.Length; i++)
            parameters.Evaluate(environment, i, args[i]);
        frames.Push(new(closure.Chunk, environment));
    }

    private static bool Matches(ParameterList parameters, int count) =>
        parameters.IsVarParams ? count >= parameters.Length - 1 : count == parameters.Length;

    private static bool Truth(object value) => Convert.ToDouble(value) != 0;

    private static object[] PopItems(Stack<object> stack, int count)
    {
        if (count == 0)
            return Array.Empty<object>();
        var values = new object[count];
        for (int i = count - 1; i >= 0; i--) values[i] = stack.Pop();
        return values;
    }

    private int CurrentLine() => frames.TryPeek(out Frame frame)
        ? Math.Max(1, frame.Chunk.Code[frame.Ip].Line) : 0;

    public VmSnapshot Snapshot()
    {
        var bindings = new List<VmBinding>();
        string[] operands = [];
        if (frames.TryPeek(out Frame frame))
        {
            int scope = 0;
            for (NestedEnv env = frame.Env; env != null; env = env.Outer as NestedEnv, scope++)
                foreach (string key in env.Names)
                {
                    object value = env[key];
                    if (env == globals && builtins.TryGetValue(key, out object builtin) && ReferenceEquals(value, builtin))
                        continue;
                    if (bindings.Count < 128)
                        bindings.Add(new(key, Describe(value), scope));
                }
            operands = frame.Stack.Take(128).Select(Describe).ToArray();
        }
        return new(Finished, Steps, CurrentLine(),
            frames.Select(frame => new VmFrame(frame.Chunk.Id, frame.Chunk.Name, frame.Ip,
                frame.Chunk.Code[Math.Min(frame.Ip, frame.Chunk.Code.Length - 1)].Line)).ToArray(),
            operands, bindings.ToArray(), Finished ? Describe(Result) : null);
    }

    public static string Describe(object value) => value switch
    {
        null => "null",
        string text => text.Length > 512 ? text[..512] + "..." : text,
        KString text => Describe(text.ToString()),
        int or double or bool => Convert.ToString(value, CultureInfo.InvariantCulture),
        Closure or Overloads => value.ToString(),
        KList list => $"List ({list.Count})",
        KDict dict => $"Dict ({dict.Count})",
        KTuple tuple => $"Tuple ({tuple.Count})",
        KSet set => $"Set ({set.Count})",
        _ => $"<{value.GetType().Name}>"
    };

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var frame in frames) frame.CloseIterators();
        frames.Clear();
        ClassLoader.Clear();
    }
}
