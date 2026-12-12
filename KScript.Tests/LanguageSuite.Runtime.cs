internal sealed partial class LanguageSuite
{
    private void AddRuntimeCases()
    {
        Values("functions",
            ("main-native-name-collision", "def read(){42} main.read()", 42),
            ("bare-return", "def f(){return} f()", null),
            ("empty-function", "def f(){} f()", null),
            ("last-assignment-value", "def f(){n=7} f()", 7),
            ("local-shadows-parameter", "def f(x){var x=4;x} f(9)", 4),
            ("assign-parameter", "def f(x){x+=2;x} f(9)", 11),
            ("caller-argument-order", "var n=0;def next(){n+=1;n} def f(a,b){a*10+b} f(next(),next())", 12),
            ("no-dynamic-scope", "var x=4;def readLocal(){x} def run(){var x=9;readLocal()} run()", 4),
            ("closure-reference", "var x=2;var f=func(){x};x=8;f()", 8),
            ("independent-closures", "def make(){var x=0;return func(){x+=1;x}} var a=make(),b=make(); a();a();b()", 1),
            ("recursive-local", "def outer(){def fact(n){return n<=1 ? 1 : n*fact(n-1)} fact(5)} outer()", 120),
            ("mutual-recursion", "def even(n){return n==0 ? 1 : odd(n-1)} def odd(n){return n==0 ? 0 : even(n-1)} even(8)", 1),
            ("arrow-block", "var f=$(x)=>{return x*3};f(4)", 12),
            ("overload-two-arities", "def f(a){a} def f(a,b){a+b} f(2)*10+f(2,5)", 27),
            ("zero-fixed-varargs", "def f(*rest){len(rest)} f(1,2,3)", 3),
            ("empty-varargs", "def f(x,*rest){x+len(rest)} f(5)", 5),
            ("fixed-arity-preferred", "def f(x){1} def f(*rest){2} f(9)", 1),
            ("static-per-overload", "def f(){var @n=0;n+=1;n} def f(x){var @n=10;n+=1;n} f()*100+f(0)*10+f()", 212));
        RuntimeError("functions", "too-few-arguments", "def f(x,y){x+y} f(1)");
        RuntimeError("functions", "lambda-too-many-arguments", "var f=func(x){x};f(4,5)");

        Values("collections",
            ("list-order", "var xs=[4,9,2]; xs[0]*100+xs[1]*10+xs[2]", 492),
            ("list-nested-empty", "len([[],[]][1])", 0),
            ("list-mutation", "var a=[1,2];a[0]=4;a[0]", 4),
            ("list-alias", "var a=[1,2],b=a;b[1]=8;a[1]", 8),
            ("list-negative-index", "[3,6,9][-1]", 9),
            ("list-slice", "var a=[1,2,3,4];var b=a[1:3];b[0]*10+b[1]", 23),
            ("list-add", "var x=[1];x.add(2,3);x[2]", 3),
            ("list-sort", "var x=[3,1,2];x.sort();x[0]*100+x[1]*10+x[2]", 123),
            ("tuple-position", "tup('a','b')[1]", "b"),
            ("tuple-destructure", "var a=0,b=0;`a,b`=tup(3,4);a*10+b", 34),
            ("tuple-index-assignment-target", "var xs=[1,2];`xs[0],xs[1]`=tup(9,8);xs[0]*10+xs[1]", 98),
            ("dict-overwrite", "var d={'k':1};d['k']=5;len(d)*10+d['k']", 15),
            ("dict-key-insert", "var d=dict();d['one']=1;d['two']=2;len(d)", 2),
            ("dict-key-membership", "var d={'k':2};d.has('k')", 1),
            ("dict-value-null", "var d={'k':null};d['k']", null),
            ("set-unique", "len({1,2,1,3})", 3),
            ("set-union", "len({1,2}.union({2,3}))", 3),
            ("set-intersection", "len({1,2}.intersect({2,3}))", 1));
        RuntimeError("collections", "list-out-of-bounds", "[1][3]");
        RuntimeError("collections", "tuple-is-immutable", "var t=tup(1,2);t[0]=4");

        Values("objects",
            ("instance-field", "class Box {var x=7} var b=Box.new;b.x", 7),
            ("instance-fields-independent", "class Box {var x=1} var a=Box.new,b=Box.new;a.x=9;b.x", 1),
            ("instance-member-assignment", "class Box {var x=1} var b=Box.new;b.x=4;b.x", 4),
            ("method-reads-field", "class Box {var x=4;def read(){x}} Box.new.read()", 4),
            ("method-updates-field", "class Box {var x=1;def bump(n){x+=n;x}} var b=Box.new;b.bump(5);b.x", 6),
            ("class-static-field", "class Box {var @n=7} Box.n", 7),
            ("class-static-method", "class Box {def @twice(x){2*x}} Box.twice(9)", 18),
            ("constructor-parameter", "class Box {var x=0;def Box(n){x=n}} var b=Box.new(8);b.x", 8),
            ("constructor-overloads", "class Box {var x=0;def Box(n){x=n} def Box(a,b){x=a+b}} Box.new(2,3).x", 5),
            ("inherit-field", "class Base {var v=5} class Sub:Base {} Sub.new.v", 5),
            ("inherit-method", "class Base {def get(){5}} class Sub:Base {} Sub.new.get()", 5),
            ("override-method", "class Base {def get(){5}} class Sub:Base {def get(){7}} Sub.new.get()", 7),
            ("super-dispatch", "class Base {def get(){5}} class Sub:Base {def get(){super.get()+2}} Sub.new.get()", 7),
            ("class-instance-type", "class Box {} Box.new is Box", 1),
            ("inherited-type", "class Base {} class Sub:Base {} Sub.new is Base", 1),
            ("method-overload", "class Box {def f(x){x} def f(x,y){x+y}} Box.new.f(3,4)", 7),
            ("private-environment", "var x=2;class Box {var x=8;def get(){x}} Box.new.get()+x", 10),
            ("builtin-type", "typeof(1)==Num", 1));
        RuntimeError("objects", "unknown-parent", "class Derived:Missing {}");
        RuntimeError("objects", "unknown-member", "class Box {} Box.new.missing");

        Values("stdlib",
            ("length-utf16", "len('\U0001f600')", 2),
            ("length-empty", "len('')+len([])+len(dict())", 0),
            ("to-num-number", "toNum(2)+toNumber('3.5')", 5.5),
            ("to-str", "toStr(42)", "42"),
            ("string-concat", "'abc'+'def'", "abcdef"),
            ("string-repetition", "'ab'*3", "ababab"),
            ("string-trim", "'  hi  '.trim()", "hi"),
            ("string-split", "len('a,b,c'.split(','))", 3),
            ("string-reverse", "'abc'.reverse()", "cba"),
            ("string-replace", "'aba'.replace('a','x')", "xbx"),
            ("string-substring-membership", "'bc' in 'abcd'", 1),
            ("string-interpolation", "%'result={2+3}'", "result=5"),
            ("regex-full-match", "Regex.test('abbbc','ab+c')", 1),
            ("regex-partial-is-false", "Regex.test('xabc','abc')", 0),
            ("regex-matches-count", "len(Regex.matches('x1 y22','[0-9]+'))", 2),
            ("math-floor", "Math.Floor(3.9)", 3),
            ("math-constant", "Math.pi>3 && Math.pi<4", 1),
            ("eval-isolated", "var n=5;eval('var n=17; n');n", 5));
        RuntimeError("stdlib", "length-invalid-type", "len(1)", "len expects");
        RuntimeError("stdlib", "number-invalid-text", "toNum('no')");
    }
}
