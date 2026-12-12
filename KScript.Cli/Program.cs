using System.Text;
using KScript;
using KScript.KSystem;
using KScript.Utils;

if (args is ["-h" or "--help"])
{
    Console.WriteLine("kscript [file.ks | -e CODE | --check file.ks | --repl]");
    return 0;
}

if (args.Length == 0 || args is ["--repl"])
    return Repl();
if (args is ["-e", var code])
    return Run("<command>", () => new Evaluator(code).Execute(isMain: true));
if (args is ["--check", var checkPath])
    return Run(checkPath, () => new Evaluator(File.ReadAllText(checkPath)).CheckSyntax());
if (args is [var path] && !path.StartsWith('-'))
    return Run(path, () => new Evaluator(File.ReadAllText(path)).Execute(isMain: true));

Console.Error.WriteLine("Invalid arguments. Use --help.");
return 2;

static int Repl()
{
    var env = new NestedEnv();
    EngineInitor.Initial(env);
    var input = new StringBuilder();
    ParseException incomplete = null;
    while (true)
    {
        if (!Console.IsInputRedirected)
            Console.Write(input.Length == 0 ? "ks> " : "..> ");
        string line = Console.ReadLine();
        if (line == null)
            return incomplete == null ? 0 : Report("<repl>", incomplete);
        if (line.Trim() == ":quit")
            return 0;
        if (line.Trim() == ":cancel")
        {
            input.Clear();
            incomplete = null;
            continue;
        }

        input.AppendLine(line);
        try
        {
            var evaluator = new Evaluator(input.ToString());
            evaluator.CheckSyntax();
            input.Clear();
            incomplete = null;
            object result = evaluator.ExecuteWithNone(env);
            if (result != null)
                Console.WriteLine(KUtil.ToString(result));
        }
        catch (ParseException error) when (error.AtEndOfInput && input.Length > 0)
        {
            incomplete = error;
        }
        catch (Exception error) when (error is ParseException or KException)
        {
            Report("<repl>", error);
            input.Clear();
            incomplete = null;
        }
    }
}

static int Run(string source, Action action)
{
    try
    {
        action();
        return 0;
    }
    catch (Exception error) when (error is ParseException or KException or IOException or UnauthorizedAccessException)
    {
        return Report(source, error);
    }
}

static int Report(string source, Exception error)
{
    string diagnostic = error switch
    {
        ParseException { Column: > 0 } parse => $"({parse.Line},{parse.Column}): error KS1001: {parse.Message}",
        ParseException parse => $"({parse.Line}): error KS1001: {parse.Message}",
        KException runtime => $"({runtime.Location}): error KS2001: {runtime.Detail}",
        _ => $": error KS0001: {error.Message}"
    };
    Console.Error.WriteLine(source + diagnostic);
    return 1;
}
