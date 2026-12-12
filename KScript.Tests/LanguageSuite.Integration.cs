using System.Diagnostics;
using System.Runtime.InteropServices;
using KScript;

internal sealed partial class LanguageSuite
{
    private void AddIntegrationCases(string cli)
    {
        Values("integration",
            ("gcd", "def gcd(a,b){while b!=0 {var r=a%b;a=b;b=r} a} gcd(1071,462)", 21),
            ("fibonacci", "def fib(n){if n<2 {return n} return fib(n-1)+fib(n-2)} fib(10)", 55),
            ("histogram", "var counts=dict();foreach(x in ['a','b','a','c','a']){if counts.has(x){counts[x]+=1}else{counts[x]=1}} counts['a']*100+counts['b']*10+counts['c']", 311),
            ("nested-matrix-fold", "var n=0;foreach(row in [[1,2],[3,4]]){foreach(x in row){n=n*10+x}} n", 1234),
            ("divisor-count", "def count(n){var c=0;for(var i=1;i<=n;i+=1){if n%i==0 {c+=1}} c} count(36)", 9),
            ("class-closure", "class Box {var v=3;def make(){return func(x){v+x}}} var f=Box.new.make();f(9)", 12),
            ("recover-and-reuse", "def f(x){if x==0 {throw 'zero'} x} var n=0;try {f(0)} catch {n=7} n+f(5)", 12),
            ("iterate-range", "var s=0;foreach(x in #[1,5]){s+=x} s", 15),
            ("dispatch-dictionary", "var ops={'double':func(x){2*x}, 'square':func(x){x*x}};ops['double'](3)+ops['square'](4)", 22),
            ("call-chain", "def outer(a){return func(b){return func(c){a*100+b*10+c}}} outer(1)(2)(3)", 123),
            ("independent-static-functions", "def a(){var @n=0;n+=1;n} def b(){var @n=10;n+=1;n} a();b();a()*100+b()", 212),
            ("higher-order-fold", "def fold(xs,f){var total=0;foreach(x in xs){total=f(total,x)} total} fold([1,2,3],func(a,b){a*10+b})", 123));

        const string module = "var x=7, y=8; def twice(n){2*n}";
        FileCase("integration", "module-import-all", module, path =>
            Equal(15, Evaluate($"using {Quote(path)}: All; x+y")));
        FileCase("integration", "module-import-function", module, path =>
            Equal(10, Evaluate($"using {Quote(path)}: twice; twice(5)")));
        FileCase("integration", "module-import-two-names", module, path =>
            Equal(56, Evaluate($"using {Quote(path)}: x,y; x*y")));
        FileCase("integration", "file-read-utf8", "\u4f60\u597d", path =>
            Equal("\u4f60\u597d", Evaluate($"File.read({Quote(path)})")));
        FileCase("integration", "file-write-overwrite", "old", path =>
        {
            Evaluate($"File.write({Quote(path)},'new','ov')");
            Equal("new", File.ReadAllText(path));
        });
        FileCase("integration", "file-write-append", "start", path =>
        {
            Evaluate($"File.write({Quote(path)},'end','ap')");
            Equal("startend", File.ReadAllText(path));
        });
        FileCase("integration", "invalid-module-diagnostic", "var n=)", path =>
        {
            try { Evaluate($"using {Quote(path)}: n"); }
            catch (KException error) when (error.Detail.Contains("Module loading error"))
            {
                return;
            }
            throw new InvalidOperationException("Expected a module loading error.");
        });
        cases.Add(("integration", "syntax-check-does-not-initialize", "var x=2; x", () =>
        {
            var env = new NestedEnv();
            var evaluator = new Evaluator("var x=2; x");
            evaluator.CheckSyntax();
            Equal(false, env.Contains("x"));
            Equal(2, evaluator.ExecuteWithNone(env));
        }));

        Cli("help", ["--help"], output: "kscript [file.ks | -e CODE | --check file.ks | --repl]\n        --engine vm [file.ks | -e CODE] | --disassemble file.ks\n");
        Cli("bad-option", ["--bad"], exit: 2, error: "Invalid arguments");
        Cli("missing-e-argument", ["-e"], exit: 2, error: "Invalid arguments");
        Cli("inline-print", ["-e", "print(6*7)"], output: "42\n");
        Cli("inline-expression-is-silent", ["-e", "6*7"], output: "");
        Cli("syntax-diagnostic", ["-e", "var x=)"], exit: 1, error: "<command>(1,7): error KS1001");
        Cli("runtime-diagnostic", ["-e", "1;\nmissing"], exit: 1, error: "<command>(2): error KS2001");
        Cli("parse-before-print", ["-e", "print(42); var x=)"], output: "", exit: 1, error: "KS1001");
        Cli("repl-empty-eof", ["--repl"], input: "", output: "");
        Cli("repl-persists-binding", ["--repl"], input: "var n=7\nn+=4\nn\n", output: "11\n11\n");
        Cli("repl-multiline", ["--repl"], input: "def f(x){\nx*2\n}\nf(9)\n", output: "f\n18\n");
        Cli("repl-cancel", ["--repl"], input: "if 1 {\n:cancel\n9\n", output: "9\n");
        Cli("repl-quit", ["--repl"], input: "9\n:quit\n11\n", output: "9\n");
        Cli("repl-continues-after-runtime-error", ["--repl"], input: "unknown\n42\n", output: "42\n", error: "KS2001");
        Cli("repl-continues-after-parse-error", ["--repl"], input: "var x=)\n42\n", output: "42\n", error: "KS1001");
        Cli("repl-unclosed-eof", ["--repl"], input: "if 1 {\n", exit: 1, error: "KS1001");
        FileCase("cli", "run-file-with-spaces", "print(42)", path => Check([path], null, "42\n", 0, null));
        FileCase("cli", "check-does-not-evaluate", "unknown()", path => Check(["--check", path], null, "", 0, null));
        FileCase("cli", "check-invalid-file", "\nvar x=)", path => Check(["--check", path], null, "", 1, "(2,7): error KS1001"));
        FileCase("cli", "missing-file", "", path => Check([path + ".missing"], null, "", 1, "KS0001"));

        void Cli(string name, string[] args, string input = null, string output = "",
            int exit = 0, string error = null)
        {
            cases.Add(("cli", name, string.Join(" ", args) + (input == null ? "" : $"\nstdin:\n{input}"),
                () => Check(args, input, output, exit, error)));
        }

        void Check(string[] args, string input, string output, int exit, string error) =>
            CheckCli(cli, args, input, output, exit, error).GetAwaiter().GetResult();
    }

    private void FileCase(string group, string name, string contents, Action<string> check)
    {
        cases.Add((group, name, contents, () =>
        {
            var directory = Directory.CreateTempSubdirectory("kscript-tests-");
            string path = Path.Combine(directory.FullName, "file with spaces.ks");
            try
            {
                File.WriteAllText(path, contents);
                check(path);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }));
    }

    private static string Quote(string path) => "'" + path.Replace('\\', '/').Replace("'", "\\'") + "'";

    private static async Task CheckCli(string cli, string[] args, string input, string output, int exit, string error)
    {
        // Run CLI cases with the same installation as the test process.
        string host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(),
            "..", "..", "..", "dotnet.exe"));
        var start = new ProcessStartInfo(host)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add(cli);
        foreach (string arg in args)
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start CLI.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        Task<string> stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.StandardInput.WriteAsync((input ?? "").AsMemory(), timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            string actualError = await stderr;
            if (process.ExitCode != exit)
                throw new InvalidOperationException($"Expected exit {exit}, got {process.ExitCode}. stderr: {actualError}");
            Equal(output, (await stdout).Replace("\r\n", "\n"));
            if (error == null)
                Equal("", actualError);
            else if (!actualError.Contains(error, StringComparison.Ordinal))
                throw new InvalidOperationException($"Expected stderr to contain '{error}', got '{actualError}'.");
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw new TimeoutException("CLI case exceeded 10 seconds.");
        }
    }
}
