using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using KScript;
using KScript.Bytecode;

internal static class Worker
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static async Task Run()
    {
        using var requests = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var replies = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        var output = new OutputBuffer();
        Console.SetOut(output);
        VirtualMachine vm = null;
        try
        {
            while (true)
            {
                using var idle = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                string line;
                try { line = await requests.ReadLineAsync(idle.Token); }
                catch (OperationCanceledException) { return; }
                if (line == null) return;

                WorkspaceRequest request = JsonSerializer.Deserialize<WorkspaceRequest>(line, Json);
                WorkerReply reply;
                bool oneShot = request.Action is "run" or "inspect";
                try
                {
                    if (request.Action == "inspect")
                        reply = new(Inspection: Inspect(request.Source ?? ""));
                    else if (request.Action is "run" or "start")
                    {
                        Console.SetIn(new StringReader(request.Input ?? ""));
                        if (oneShot && request.Engine == "ast")
                        {
                            object result = new Evaluator(request.Source ?? "").Execute(isMain: true);
                            reply = new(output.Text, VirtualMachine.Describe(result));
                        }
                        else
                        {
                            vm = new VirtualMachine(BytecodeProgram.Compile(request.Source ?? ""));
                            if (oneShot) vm.Run();
                            reply = Report(vm, output.Text);
                        }
                    }
                    else if (vm != null && request.Action is ("step" or "continue"))
                    {
                        if (request.Action == "step")
                            vm.Step();
                        else
                            Continue(vm, request.Breakpoints ?? []);
                        reply = Report(vm, output.Text);
                    }
                    else
                        reply = new(Problem: new Diagnostic("KS0001", "Start a VM session first."));
                }
                catch (Exception ex)
                {
                    reply = new(output.Text, Problem: Diagnostic.From(ex));
                }

                await replies.WriteLineAsync(JsonSerializer.Serialize(reply, Json));
                if (oneShot || reply.Problem != null || reply.Snapshot?.Finished == true) return;
            }
        }
        finally { vm?.Dispose(); }
    }

    private static WorkerReply Report(VirtualMachine vm, string output) =>
        new(output, vm.Finished ? VirtualMachine.Describe(vm.Result) : null, vm.Snapshot());

    private static Inspection Inspect(string source)
    {
        SyntaxRow[] tokens = [];
        SyntaxRow[] syntax = [];
        try
        {
            tokens = BytecodeProgram.Tokens(source);
            syntax = BytecodeProgram.InspectSyntax(source);
            return new(tokens, syntax, BytecodeProgram.Compile(source).Disassemble(), null);
        }
        catch (Exception error) when (error is ParseException or CompileException)
        {
            return new(tokens, syntax, [], Diagnostic.From(error));
        }
    }

    private static void Continue(VirtualMachine vm, int[] breakpoints)
    {
        var lines = breakpoints.ToHashSet();
        int previous = vm.NextLine;
        for (int i = 0; i < 100_000 && !vm.Finished; i++)
        {
            vm.Step();
            int next = vm.NextLine;
            if (next != previous && lines.Contains(next)) return;
            previous = next;
        }
        if (!vm.Finished) throw new KException("Continue exceeded 100,000 instructions.", vm.NextLine);
    }

    private sealed class OutputBuffer : TextWriter
    {
        private const int Limit = 64_000;
        private readonly StringBuilder buffer = new();
        private bool truncated;
        public override Encoding Encoding => Encoding.UTF8;
        internal string Text => buffer.ToString() + (truncated ? "\n[output truncated]\n" : "");

        public override void Write(char value)
        {
            if (buffer.Length < Limit) buffer.Append(value); else truncated = true;
        }

        public override void Write(string value)
        {
            if (value == null) return;
            int count = Math.Min(Limit - buffer.Length, value.Length);
            buffer.Append(value, 0, count);
            truncated |= count != value.Length;
        }
    }
}

internal sealed class WorkerProcess : IDisposable
{
    private readonly Process process;

    internal WorkerProcess()
    {
        string host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet.exe"));
        var info = new ProcessStartInfo(host)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8
        };
        info.ArgumentList.Add(typeof(Worker).Assembly.Location);
        info.ArgumentList.Add("--worker");
        process = Process.Start(info) ?? throw new InvalidOperationException("Could not start the KScript worker.");
        process.BeginErrorReadLine();
    }

    internal async Task<WorkerReply> Send(WorkspaceRequest request)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            string json = JsonSerializer.Serialize(request, Worker.Json);
            await process.StandardInput.WriteLineAsync(json.AsMemory(), timeout.Token);
            await process.StandardInput.FlushAsync(timeout.Token);
            string response = await process.StandardOutput.ReadLineAsync(timeout.Token);
            return response == null ? new(Problem: new Diagnostic("KS0001", "The execution process ended.")) :
                JsonSerializer.Deserialize<WorkerReply>(response, Worker.Json);
        }
        catch (OperationCanceledException)
        {
            return new(Problem: new Diagnostic("KS0001", "Execution exceeded five seconds."));
        }
        catch (IOException)
        {
            return new(Problem: new Diagnostic("KS0001", "The execution process closed."));
        }
    }

    public void Dispose()
    {
        if (!process.HasExited)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        }
        process.Dispose();
    }
}

internal sealed class DebugSession : IDisposable
{
    private readonly SemaphoreSlim gate = new(1);
    private WorkerProcess worker;
    private string id;

    internal async Task<WorkerReply> Send(WorkspaceRequest request)
    {
        await gate.WaitAsync();
        try
        {
            if (request.Action == "start")
            {
                Close();
                worker = new WorkerProcess();
                id = Guid.NewGuid().ToString("N");
            }
            else if (worker == null || request.Session != id)
                return new(Problem: new Diagnostic("KS0001", "This debug session has ended."));
            else if (request.Action == "stop")
            {
                Close();
                return new();
            }

            WorkerReply result = await worker.Send(request);
            if (result.Problem != null || result.Snapshot?.Finished == true) Close();
            return result with { Session = id };
        }
        finally { gate.Release(); }
    }

    private void Close()
    {
        worker?.Dispose();
        worker = null;
        id = null;
    }

    public void Dispose() => Close();
}
