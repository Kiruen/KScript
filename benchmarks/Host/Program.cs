using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using KScript;
using KScript.Bytecode;
using KScript.KSystem;
using KScript.KSystem.BuiltIn;

string mode = args[0];
string source = File.ReadAllText(args[1]);
double expected = double.Parse(args[2], CultureInfo.InvariantCulture);
int sampleCount = int.Parse(args[3], CultureInfo.InvariantCulture);
double target = double.Parse(args[4], CultureInfo.InvariantCulture) / 1000;
var evaluator = mode == "ast" ? new Evaluator(source) : null;
evaluator?.CheckSyntax();
var program = mode == "vm" ? BytecodeProgram.Compile(source) : null;

// Warm both the language and the managed runtime with the same workload.
Batch(target * 4);
var samples = new object[sampleCount];
for (int i = 0; i < sampleCount; i++) samples[i] = Batch(target);
Console.WriteLine(JsonSerializer.Serialize(new { samples }));
Console.ReadLine(); // Parent reads peak working set while the process still exists.

object Batch(double seconds)
{
    long ticks = 0, bytes = 0;
    int runs = 0;
    do
    {
        using var vm = program != null ? new VirtualMachine(program) : null;
        var env = evaluator != null ? new NestedEnv() : null;
        if (env != null)
        {
            EngineInitor.Initial(env);
            env.PutInside("main", new KNameSpace("main", env));
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        object result = mode switch
        {
            "ast" => evaluator.ExecuteWithNone(env),
            "vm" => vm.Run(),
            "parse" => Parse(),
            "compile" => Compile(),
            _ => throw new ArgumentException($"Unknown benchmark mode '{mode}'.")
        };
        ticks += Stopwatch.GetTimestamp() - start;
        bytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
        if (env != null) ClassLoader.Clear();
        if (Convert.ToDouble(result, CultureInfo.InvariantCulture) != expected)
            throw new InvalidOperationException($"Expected {expected}, got {result}.");
        runs++;
    }
    while (ticks < seconds * Stopwatch.Frequency);
    return new
    {
        ns = ticks * (1e9 / Stopwatch.Frequency) / runs,
        allocatedBytes = (double)bytes / runs,
        iterations = runs
    };
}

int Parse()
{
    new Evaluator(source).CheckSyntax();
    return 1;
}

int Compile()
{
    BytecodeProgram.Compile(source);
    return 1;
}
