internal sealed partial class LanguageSuite
{
    private void AddLanguageCases()
    {
        Values("lexer",
            ("empty", "", null),
            ("whitespace", " \t\r\n", null),
            ("line-comment", "// comment\n7", 7),
            ("inline-comment", "2 // +100\r\n", 2),
            ("block-comment", "/*\nvar hidden=9\n*/\n2", 2),
            ("chinese-identifier", "var \u8ba1\u6570=7; \u8ba1\u6570+1", 8),
            ("case-sensitive", "var X=2,x=4; X*10+x", 24),
            ("keyword-prefix", "var foreaching=3; foreaching", 3),
            ("boolean-prefix", "var falseAlarm=4; falseAlarm", 4),
            ("word-op-prefix", "var android=4,origin=5; android+origin", 9),
            ("decimal", "0.125+0.5", 0.625),
            ("leading-dot", ".25", 0.25),
            ("hex", "0x2A", 42),
            ("octal", "0o52", 42),
            ("binary", "0b101010", 42),
            ("uppercase-radix", "0X2a+0B10", 44),
            ("escapes", "'a\\tb\\nc\\rd'", "a\tb\nc\rd"),
            ("escaped-quote", "'can\\'t'", "can't"),
            ("escaped-backslash", "'a\\\\b'", "a\\b"),
            ("literal-comment-marker", "'// not a comment'", "// not a comment"));

        Values("expressions",
            ("multiply-before-add", "2+3*4-5", 9),
            ("grouping", "(2+3)*(4-1)", 15),
            ("left-subtraction", "11-4-3", 4),
            ("left-division", "48/4/3", 4),
            ("left-power", "2**3**2", 64),
            ("prefix-chain", "- - @(-3)", 3),
            ("remainder", "17%5", 2),
            ("real-division", "7/2", 3.5),
            ("bitwise", "(6&3)+(4|1)+(7^3)", 11),
            ("shifts", "(3<<2)+(16>>2)", 16),
            ("comparison", "(3<=3)+(3>=5)+(3!=5)", 2),
            ("boolean-numbers", "true+false+not 0", 2),
            ("or-precedence", "1 || 0 && missing", 1),
            ("word-short-circuit", "(0 and missing)+(1 or missing)", 1),
            ("right-assignment", "var a=0,b=0,c=0; a=b=c=3; a+b+c", 9),
            ("compound-assignment", "var n=5; n*=2; n-=3; n%=4; n", 3),
            ("compound-power", "var n=2; n**=3; n", 8),
            ("conditional-lazy-side-effect", "var x=0; var y=1 ? 7 : (x=2); x+y", 7),
            ("conditional-nested", "0 ? missing : 1 ? 9 : missing", 9),
            ("conditional-with-or", "1 || 0 ? 12 : 9", 12));

        Syntax("bad-radix-digit", "0o8", 1, 1);
        Syntax("unterminated-string", "'hello", 1, 1);
        Syntax("unfinished-block-comment", "/*\ncomment", 2, null, eof: true);
        Syntax("missing-initializer", "var n =", 1, null, eof: true);
        Syntax("empty-index", "[1][]", 1, 5);
        Syntax("list-double-comma", "[1,,2]", 1, 4);
        Syntax("missing-array-close", "[1, 2", 1, null, eof: true);
        Syntax("missing-call-comma", "tup(1 2)", 1, 7);
        Syntax("wrong-close-delimiter", "tup([1,2))", 1, 9);
        Syntax("mixed-dict-set", "{1, 'k':2}", 1, 5);
        Syntax("missing-dict-value", "{'k':}", 1, 6);
        Syntax("missing-conditional-arm", "1 ? 2 :", 1, null, eof: true);
        Syntax("duplicate-parameter", "def f(k,k){}", 1, 9);
        Syntax("empty-parameter-slot", "def f(,x){}", 1, 7);
        Syntax("reserved-parameter", "def f(while){}", 1, 7);
        Syntax("top-level-return", "\nreturn 2", 2, 1);
        Syntax("top-level-continue", "continue", 1, 1);
        Syntax("missing-catch", "try {}", 1, null, eof: true);
        Syntax("missing-for-delimiter", "for (var i=0; i<3) {}", 1, 18);
        Syntax("unfinished-if-block", "\nif 1 {\nvar n=5", 3, null, eof: true);

        Values("control",
            ("then", "if 1 {9} else {4}", 9),
            ("else", "if 0 {9} else {4}", 4),
            ("legacy-other", "if 0 {9} other {6}", 6),
            ("else-if-order", "if 0 {9} else if 1 {4} else if 1 {8}", 4),
            ("if-empty-branch", "if 1 {} else {9}", null),
            ("while-zero", "var n=0; while 0 { n=100 } n", 0),
            ("while-sum", "var i=3,s=0; while i>0 {s+=i;i-=1} s", 6),
            ("while-break-condition-side-effect", "var n=0; def tick(){n+=1;1} while tick() {break} n", 1),
            ("for-comma-update", "var n=0; for(var i=0; i<3; i+=1,n+=2) {} n", 6),
            ("for-optional-clauses", "var n=0; for(;;){n=3;break} n", 3),
            ("foreach-return-after-continue", "def f(){foreach(x in [1,2]){if x==1 {continue} return x}} f()", 2),
            ("foreach-shadow", "var n=9; foreach(n in [1,2]){} n", 9),
            ("match-exact", "match 5 when 5 {9} default {0}", 9),
            ("match-range-upper-open", "match 3 when #[1,3) {9} default {0}", 0),
            ("match-regex", "match 'abc' when /'a.c' {9} default {0}", 9),
            ("match-no-fallthrough", "var n=0; match 2 when 2 {n=1} when 2 {n=4} n", 1),
            ("catch-binding-shadowing", "var e=9; try {throw 'x'} catch(e) {} e", 9),
            ("catch-continue", "var s=0; for(var i=0;i<3;i+=1){try {throw 'x'} catch {s+=1;continue} s+=100} s", 3));
        RuntimeError("control", "invalid-while-condition", "while 'no' {}", "condition");
        RuntimeError("control", "non-iterable", "foreach(x in 3) {}", "iterable");
    }
}
