using System.Globalization;
using KScript;
using KScript.KSystem.BuiltIn;

internal sealed partial class LanguageSuite
{
    private readonly List<(string Group, string Name, string Source, Action Check)> cases = [];

    internal static int Run(string[] args)
    {
        if (args.Length is < 1 or > 2 || !File.Exists(args[0]) ||
            !File.Exists(Path.ChangeExtension(args[0], ".runtimeconfig.json")))
        {
            Console.Error.WriteLine("Usage: --language <built kscript.dll> [case ID or group]");
            return 2;
        }

        var suite = new LanguageSuite();
        suite.AddLanguageCases();
        suite.AddRuntimeCases();
        suite.AddIntegrationCases(Path.GetFullPath(args[0]));
        var catalog = suite.cases.GroupBy(test => test.Group).ToArray();
        if (catalog.Length != 10 || catalog.Any(group => group.Count() != 20) ||
            suite.cases.Select(test => (test.Group, test.Name)).Distinct().Count() != 200)
            throw new InvalidOperationException("Expected 10 groups of 20 uniquely identified cases.");

        var selected = args.Length == 1 ? suite.cases.ToArray()
            : suite.cases.Where(test => test.Group == args[1] || $"{test.Group}/{test.Name}" == args[1]).ToArray();
        if (selected.Length == 0)
        {
            Console.Error.WriteLine($"No language cases matched '{args[1]}'.");
            return 2;
        }

        int totalPassed = 0;
        foreach (var group in selected.GroupBy(test => test.Group))
        {
            int passed = 0;
            foreach (var test in group)
            {
                string id = $"{test.Group}/{test.Name}";
                try
                {
                    test.Check();
                    passed++;
                    Console.WriteLine($"PASS {id}");
                }
                catch (Exception error)
                {
                    Console.WriteLine($"FAIL {id} [{error.GetType().Name}] {Flatten(error.Message)}");
                    Console.WriteLine($"  Source: {Flatten(test.Source)}");
                }
            }
            totalPassed += passed;
            Console.WriteLine($"{group.Key}: {passed}/{group.Count()} passed");
        }
        Console.WriteLine($"Language baseline: {totalPassed}/{selected.Length} passed");
        return totalPassed == selected.Length ? 0 : 1;
    }

    private static string Flatten(string text) => text.Replace("\r", "").Replace("\n", "\\n");

    private void Values(string group, params (string Name, string Code, object Expected)[] tests)
    {
        foreach (var (name, code, expected) in tests)
            cases.Add((group, name, code, () => Equal(expected, Evaluate(code))));
    }

    private void Syntax(string name, string code, int line, int? column, bool eof = false)
    {
        cases.Add(("diagnostics", name, code, () =>
        {
            try { new Evaluator(code).CheckSyntax(); }
            catch (ParseException error)
            {
                Equal(line, error.Line);
                if (column.HasValue)
                    Equal(column.Value, error.Column);
                Equal(eof, error.AtEndOfInput);
                return;
            }
            throw new InvalidOperationException("Expected ParseException, but syntax check succeeded.");
        }));
    }

    private void RuntimeError(string group, string name, string code, string detail = null)
    {
        cases.Add((group, name, code, () =>
        {
            try { Evaluate(code); }
            catch (KException error)
            {
                if (detail != null && !error.Detail.Contains(detail, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Expected a runtime error containing '{detail}', got '{error.Detail}'.");
                return;
            }
            throw new InvalidOperationException("Expected KException, but execution succeeded.");
        }));
    }

    private static object Evaluate(string code) => new Evaluator(code).Execute(isMain: true);

    private static void Equal(object expected, object actual)
    {
        if (actual is KString scriptString && expected is string)
            actual = scriptString.ToString();
        if (expected is int or double && actual is int or double)
        {
            double left = Convert.ToDouble(expected, CultureInfo.InvariantCulture);
            double right = Convert.ToDouble(actual, CultureInfo.InvariantCulture);
            if (left.Equals(right))
                return;
        }
        else if (Equals(expected, actual))
            return;
        throw new InvalidOperationException($"Expected {Describe(expected)}, got {Describe(actual)}.");
    }

    private static string Describe(object value) =>
        value == null ? "null" : $"{value.GetType().Name}({Convert.ToString(value, CultureInfo.InvariantCulture)})";
}
