using KScript;
using KScript.Runtime;

var cases = new (string Name, string Code, double Expected)[]
{
    ("precedence", "1+2*3", 7),
    ("recursion after separator", "def f(n){if n<2 {return 1};return n*f(n-1)};f(6)", 720),
    ("while return after condition becomes false", "def f(){var i=0;while i<1 {i=1;return 42} return 99} f()", 42),
    ("for return skips increment", "var i=0;def f(){for(i=0;i<1;i=i+1){return 42} return 99} f()+i", 42),
    ("foreach return on last element", "def f(){foreach(x in [1]){return 42} return 99} f()", 42),
    ("empty foreach", "var n=0;foreach(x in []){n=n+1};n", 0),
    ("return through try", "def f(){try {return 42} catch {} return 99} f()", 42),
    ("return through catch", "def f(){try {throw 'error'} catch {return 42} return 99} f()", 42),
    ("for break skips increment", "var i=0;for(i=0;i<5;i=i+1){break};i", 0),
    ("for continue increments once", "var n=0;for(var i=0;i<4;i=i+1){if i==1 {continue} n=n+i} n", 5),
    ("while continue checks condition once", "var n=0;def next(){n=n+1;n} while next()<3 {continue} n", 3),
    ("foreach continue advances once", "var n=0;foreach(x in [1,2,3]){if x==2 {continue} n=n+x} n", 4),
    ("nested break belongs to inner loop", "var n=0;foreach(x in [1,2]){while 1 {break} n=n+x} n", 3),
    ("block shadowing and outer assignment", "var x=10;var y=0;if 1 {var x=2;y=x;x=3} x+y", 12),
    ("closure updates defining environment", "def counter(){var x=0;return func(){x=x+1;x}} var c=counter();c();c()", 2),
    ("function static binding survives a call", "def counter(){var @n=0;n=n+1;n} counter();counter()", 2),
    ("class member separator", "class Box {def read(){return 7};} var box=Box.new;box.read()", 7),
    ("null binding shadows outer value", "var x=10;var y=0;if 1 {var x;if x==null {y=1}} x+y", 11),
    ("tuple swap", "var a=1;var b=2;`a,b`=`b,a`;10*a+b", 21),
    ("standard library lengths", "len('abc')+len([1,2])+len(tup(1,2))+len(dict())", 7),
    ("boolean prefix in identifier", "var trueValue=7;trueValue", 7),
    ("implicit call does not consume the next line", "var numbers=[1,2]\nlen(numbers)", 2),
    ("parenthesized calls accept multiline arguments", "len(\n[1,2]\n)", 2),
    ("eval uses the full KScript parser and library", "eval('len([1,2])')", 2),
    ("regex mismatch on empty input", "Regex.test('', 'a')", 0),
};

var failures = 0;
var count = 0;
foreach (var (name, code, expected) in cases)
    Test(name, () => Equal(expected, Run(code)));

Test("loop binding does not escape", () =>
    Throws<KException>(() => Run("for(var i=0;i<1;i=i+1){} i"), e => e.Location == 1));
Test("duplicate local rejected", () =>
    Throws<KException>(() => Run("var x=1;var x=2"), e => e.Location == 1));
Test("indexer stores the assigned value", () =>
{
    var env = new NestedEnv();
    env["value"] = 42D;
    Equal(42D, env["value"]);
});
Test("exception unwinds call frames", () =>
{
    Throws<KException>(() => Run("def f(){throw 'stop'} f()"), _ => true);
    Equal(0, Debugger.StackLevel);
});
Test("invalid top-level control flow", () =>
    Throws<ParseException>(() => new Evaluator("break").CheckSyntax(), e => e.Line == 1 && e.Column == 1));
Test("loop control cannot escape a nested function", () =>
    Throws<ParseException>(() => Run("while 0 {var f=func(){continue}}"), e => e.Message.Contains("requires a loop body")));
Test("syntax diagnostic has token position", () =>
    Throws<ParseException>(() => Run("var x=1\nvar y=)"), e => e.Line == 2 && e.Column == 7));
Test("unterminated comment is incomplete input", () =>
    Throws<ParseException>(() => Run("1\n/* comment"), e => e.AtEndOfInput && e.Line == 2));
Test("bad radix has a diagnostic", () =>
    Throws<ParseException>(() => Run("0b2"), e => e.Line == 1 && e.Column == 1));
Test("syntax errors do not partially execute", () =>
{
    var env = new NestedEnv();
    Throws<ParseException>(() => new Evaluator("var x=1; if 1 {").ExecuteWithNone(env), e => e.AtEndOfInput);
    Equal(false, env.Contains("x"));
});
Test("decimal literals and conversion are culture independent", () =>
{
    var original = System.Globalization.CultureInfo.CurrentCulture;
    try
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        Equal(3.75, Run("1.25+toNumber('2.5')"));
    }
    finally
    {
        System.Globalization.CultureInfo.CurrentCulture = original;
    }
});
Test("debugger resumes at a breakpoint on .NET", () =>
{
    int breaks = 0;
    Debugger.OnUpdate = (_, _) =>
    {
        breaks++;
        Debugger.Continue();
    };
    try
    {
        Debugger.Run([1], () => Run("1"));
        if (!Debugger.TCProgram.Join(TimeSpan.FromSeconds(3)))
            throw new Exception("Debugger did not resume.");
        Equal(1, breaks);
    }
    finally
    {
        Debugger.Stop();
        Debugger.TCProgram.Join(TimeSpan.FromSeconds(3));
        Debugger.OnUpdate = null;
    }
});

Console.WriteLine($"{count - failures}/{count} passed");
return failures == 0 ? 0 : 1;

static object Run(string code) => new Evaluator(code).Execute();

void Test(string name, Action action)
{
    count++;
    try
    {
        action();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
    }
}

static void Equal(object expected, object actual)
{
    if (!Equals(expected, actual))
        throw new Exception($"Expected {expected}, got {actual ?? "<null>"}");
}

static void Throws<T>(Action action, Func<T, bool> matches) where T : Exception
{
    try { action(); }
    catch (T ex) when (matches(ex)) { return; }
    throw new Exception($"Expected {typeof(T).Name}");
}
