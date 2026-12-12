using KScript;
using KScript.Bytecode;
using KScript.Runtime;

if (args.Length > 0 && args[0] == "--language")
    return LanguageSuite.Run(args[1..]);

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
    ("legacy implicit call", "len 'hi'", 2),
    ("legacy arrow form", "var f=$x,y=>x+y;f(2,3)", 5),
    ("delimited trailing commas", "def sum(a,b,){a+b} sum([1,][0],2,)", 3),
    ("nested named recursive closure", "def make(k){def f(n){if n==0 {return k} else {return 1+f(n-1)}} return f} make(5)(3)", 8),
    ("variadic parameter and trailing comma", "def size(head,*rest,){head+len(rest)} size(3,10,20)", 5),
    ("match with range, multiple labels and default", "def f(x){match x when #[1,3) when 5 {return 1} default {return 0}} f(2)+f(5)+f(3)", 2),
    ("nested delimiters and dictionary values with logical operators", "var d={'x': 0||1, 'y': [[], [4,],],}; d['x']+d['y'][1][0]", 5),
    ("colon remains an operator in grouped dictionary keys", "len({('x':1): 'value'})", 1),
    ("conditional short circuit", "(1 ? 7 : undefined)+(0 ? undefined : 2)", 9),
    ("conditional associates right", "1 ? 0 : 1 ? 42 : 99", 0),
    ("conditional nested in true branch", "1 ? 0 ? 7 : 42 : 99", 42),
    ("conditional in dictionary value", "{'x': 0 ? undefined : 8}['x']", 8),
    ("legacy conditional with a tuple operand", "var arms=tup(3,8); 0 ? arms", 8),
    ("conditional inside a set", "len({1 ? 5 : 6, 5})", 1),
    ("operator binding and associativity", "var a=0,b=0; a=b=2**3**2; a+b", 128),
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
Test("lookahead preserves token order", () =>
{
    var lexer = new Lexer("alpha+beta");
    Equal("+", lexer.Peek(1).Text);
    Equal("alpha", lexer.Read().Text);
    Equal("beta", lexer.Peek(1).Text);
});
Test("missing argument separator points to the next argument", () =>
    Throws<ParseException>(() => Run("print(1 2)"), e => e.Column == 9 && e.Message.Contains("Expected ','")));
Test("mismatched list delimiter points to the offending token", () =>
    Throws<ParseException>(() => Run("print([1,2))"), e => e.Column == 11 && !e.AtEndOfInput));
Test("missing conditional false branch is incomplete input", () =>
    Throws<ParseException>(() => Run("1 ? 42 :"), e => e.AtEndOfInput));
Test("trailing comma before a missing close remains incomplete input", () =>
    Throws<ParseException>(() => Run("def f(*args,"), e => e.AtEndOfInput));
Test("duplicate parameter points to the repeated name", () =>
    Throws<ParseException>(() => Run("def f(a,a) {}"), e => e.Column == 9 && e.Message.Contains("Duplicate parameter")));
Test("variadic parameter must be last", () =>
    Throws<ParseException>(() => Run("def f(*a,b) {}"), e => e.Message.Contains("variadic parameter must be last")));
Test("mixed set and dictionary entries are a syntax error", () =>
    Throws<ParseException>(() => Run("{'x':1, 2}"), e => e.Column == 9 && e.Message.Contains("key-value pairs")));
Test("deeply nested syntax reports a syntax error", () =>
    Throws<ParseException>(() => Run(new string('(', 256) + "1" + new string(')', 256)),
        e => e.Message.Contains("Syntax nesting exceeds")));
Test("statement-only control flow is rejected inside an argument", () =>
    Throws<ParseException>(() => Run("def f(){print(return 1)}"), e => e.Message.Contains("Expected an expression")));
Test("nested named function does not leak to the containing top level", () =>
    Throws<KException>(() => Run("def outer(){def inner(){1} inner()} outer(); inner()"),
        e => e.Detail.Contains("inner")));
Test("selective import handles more than one name", () =>
{
    string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.ks");
    try
    {
        File.WriteAllText(file, "var first=10, second=32");
        string scriptPath = file.Replace('\\', '/').Replace("'", "\\'");
        Equal(42D, Run($"using '{scriptPath}': first, second; first+second"));
    }
    finally
    {
        File.Delete(file);
    }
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

foreach (var (name, source) in new (string, string)[]
{
    ("arithmetic", "7 + 2 * (9 - 3)"),
    ("short circuit", "0 && absent || 1 ? 5 : absent"),
    ("scope shadow", "var x=4; if 1 {var x=90;x+=2} x"),
    ("nested loop branches", "var n=0;for(var i=0;i<5;i+=1){if i==1 {continue} if i==4 {break} n+=i} n"),
    ("continue unwinds nested blocks", "var n=0;for(var i=0;i<3;i+=1){if i<2 {if 1 {continue}} n+=i} n"),
    ("empty for clauses", "var n=4;for(;;){n+=2;break} n"),
    ("empty foreach", "var n=0;foreach(x in []){n+=1} n"),
    ("nested iterators", "var n=0;foreach(a in [1,2]){foreach(b in [2,3]){n+=a*b}} n"),
    ("return closes iterators", "def first(){foreach(x in [1,2,3]){return x} 0} first()"),
    ("lexical closures", "def make(n){return func(){n+=1;n}} var first=make(1),second=make(10);first()+first()*second()"),
    ("recursive calls", "def fib(n){return n<2 ? n : fib(n-1)+fib(n-2)} fib(9)"),
    ("variadic calls", "def f(a,*rest){a+len(rest)} f(10,12,13)"),
    ("source-ordered host arguments", "var xs=[2,3];len(xs)+toNumber('40')"),
    ("collection values", "var d={'a':[1,2],'b':[]};d['a'][1]+len(d['b'])"),
    ("multi-label match", "match 5 when 1 when 5 {7} default {9}"),
    ("range match", "match 4 when #[2,5) {7} default {9}"),
    ("regex match", "match 'abc' when /'a.c' {7} default {9}"),
    ("match null", "match null default {9}")
})
{
    Test($"VM matches AST: {name}", () =>
    {
        using var vm = new VirtualMachine(BytecodeProgram.Compile(source));
        Equal(Run(source), vm.Run());
    });
}
Test("VM disassembly compiles strings without initializing the runtime", () =>
{
    var rows = BytecodeProgram.Compile("'hello'").Disassemble();
    Equal("String", rows[0].Operation);
    Equal("\"hello\"", rows[0].Operand);
});
Test("VM exposes live instruction and call frames", () =>
{
    using var vm = new VirtualMachine(BytecodeProgram.Compile("def f(n){n+1} f(9)"));
    for (int i = 0; i < 20 && vm.Snapshot().Frames.Length < 2; i++)
        vm.Step();
    var paused = vm.Snapshot();
    Equal(2, paused.Frames.Length);
    Equal("f", paused.Frames[0].Name);
    Equal("9", paused.Bindings.Single(binding => binding.Name == "n").Value);
    Equal(10D, vm.Run());
    Equal(true, vm.Snapshot().Finished);
});
Test("VM and AST read built-in tuple indexes", () =>
{
    const string source = "tup(10,20,30)[-1]";
    using var vm = new VirtualMachine(BytecodeProgram.Compile(source));
    Equal(30D, Run(source));
    Equal(30D, vm.Run());
});
Test("inspection preserves tokens and syntax for AST-only code", () =>
{
    var info = BytecodeProgram.Inspect("class Example {}");
    Equal("class", info.Tokens[0].Text);
    Equal(true, info.Syntax.Length > 0);
    Equal(0, info.Bytecode.Length);
    Equal(true, info.Error is CompileException);
});
Test("inspection keeps tokens when parsing fails", () =>
{
    var info = BytecodeProgram.Inspect("var x=)");
    Equal(")", info.Tokens[^1].Text);
    Equal(0, info.Syntax.Length);
    Equal(true, info.Error is ParseException { Line: 1, Column: 7 });
});
Test("VM rejects unsupported syntax before executing", () =>
    Throws<CompileException>(() => BytecodeProgram.Compile("class Example {}"), e => e.Line == 1));
Test("VM instruction budget stops a nonterminating script", () =>
{
    using var vm = new VirtualMachine(BytecodeProgram.Compile("while 1 {}"));
    Throws<KException>(() => vm.Run(20), e => e.Detail.Contains("Instruction limit"));
    Equal(20L, vm.Steps);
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
