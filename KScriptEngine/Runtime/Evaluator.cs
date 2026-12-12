using KScript.AST;
using KScript.Runtime;
using KScript.KSystem;
using KScript.KSystem.BuiltIn;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KScript
{
    public partial class Evaluator
    {
        private Environment execEnv { get; set; }

        private Lexer lexer;
        public double TimeSpan { get; private set; }

        public Evaluator(string script) : this(new Lexer(script)) { }

        internal Evaluator(Lexer lexer)
        {
            this.lexer = lexer;
            lexer.ReadAll();
        }

        public double GetNumber(string varName)
        {
            return Convert.ToDouble(execEnv.Get(varName));
        }

        public object GetVariable(string varName)
        {
            return execEnv.Get(varName);
        }

        public TRes GetVariable<TRes>(string varName)
        {
            return execEnv.Get<TRes>(varName);
        }

        public void SetVariable(string varName, object obj)
        {
            execEnv.Put(varName, obj);
        }

        /// <summary>
        /// 执行脚本程序,且进行附加的操作,并返回最后结果
        /// </summary>
        /// <param name="env">执行脚本的环境</param>
        /// <param name="cleanClass">指明是否清理类自定义信息的缓存</param>
        /// <returns></returns>
        public object Execute(Environment env = null, bool cleanClass = true, bool isMain = false)
        {
            execEnv = env ?? new NestedEnv();
            //NativeObject.CreateNativeObjs(env);
            EngineInitor.Initial(execEnv);
            if(isMain)
                execEnv.PutInside("main", new KNameSpace("main", execEnv));
            try
            {
                return ExecuteWithNone(execEnv);
            }
            finally
            {
                if (cleanClass)
                    ClassLoader.Clear();
            }
        }

        /// <summary>
        /// 执行脚本程序,不进行任何附加操作(如标准API加载等),并返回结果
        /// </summary>
        /// <param name="env"></param>
        /// <returns></returns>
        public object ExecuteWithNone(Environment env)
        {
            CheckSyntax();
            object result = null;
            DateTime startTime = DateTime.Now;
            foreach (ASTree ast in program)
            {
                if (!(ast is NullStmnt))
                {
                    Debugger.UpdateData(ast.LineNo, env);
                    Debugger.TrySuspend();
                    try
                    {
                        result = ast.Evaluate(env);
                        if (result is InstToken token)
                            throw new KException($"Unexpected '{token.Inst}' outside a valid control-flow context.", Debugger.CurrLineNo);
                    }
                    catch (KException ex) when (ex.Location <= 0)
                    {
                        int line = Debugger.CurrLineNo > 0 ? Debugger.CurrLineNo : ast.LineNo;
                        throw new KException(ex.Detail, Math.Max(line, 1), ex);
                    }
                    catch (Exception ex) when (ex is ArgumentException || ex is ArithmeticException ||
                                               ex is InvalidOperationException || ex is InvalidCastException ||
                                               ex is IndexOutOfRangeException || ex is KeyNotFoundException ||
                                               ex is NullReferenceException || ex is FormatException ||
                                               ex is IOException)
                    {
                        throw new KException(ex.Message, Debugger.CurrLineNo, ex);
                    }
                }
            }
            TimeSpan span = DateTime.Now - startTime;
            TimeSpan = span.TotalMilliseconds;
            return result;
        }

        private List<ASTree> program;
        private ParseException syntaxError;

        internal IReadOnlyList<ASTree> SyntaxTree()
        {
            CheckSyntax();
            return program;
        }

        public void CheckSyntax()
        {
            if (program != null)
                return;
            if (syntaxError != null)
                throw syntaxError;
            var parsed = new List<ASTree>();
            try
            {
                var parser = new SyntaxParser(lexer);
                while (lexer.Peek(0) != Token.EOF)
                {
                    var ast = parser.ParseStatement();
                    ValidateControlFlow(ast, inFunction: false, inLoop: false);
                    parsed.Add(ast);
                }
                program = parsed;
            }
            catch (ParseException ex)
            {
                if (ex.Line <= 0)
                    ex.Line = lexer.LastLine;
                syntaxError = ex;
                throw;
            }
        }

        private static void ValidateControlFlow(ASTree ast, bool inFunction, bool inLoop)
        {
            if (ast is InstExpr instruction)
            {
                var token = ((ASTLeaf)instruction[0]).SourceToken;
                if (instruction.InstName == "return" && !inFunction)
                    throw new ParseException("'return' requires a function body.", token);
                if ((instruction.InstName == "break" || instruction.InstName == "continue") && !inLoop)
                    throw new ParseException($"'{instruction.InstName}' requires a loop body.", token);
            }

            if (ast is DefStmnt || ast is LambdaExpr)
            {
                inFunction = true;
                inLoop = false;
            }

            ASTree loopBody = ast switch
            {
                WhileStmnt loop => loop.Body,
                ForStmnt loop => loop.Body,
                ForeachStmnt loop => loop.Body,
                _ => null
            };
            if (ast is ASTList)
                foreach (var child in ast.Children)
                    ValidateControlFlow(child, inFunction, inLoop || child == loopBody);
        }

        /// <summary>
        /// 进行语法分析,返回一棵AST
        /// </summary>
        /// <param name="lexer">需要进行语法分析的单词流</param>
        /// <returns></returns>
        public static ASTree GenAST(Lexer lexer)
        {
            return new SyntaxParser(lexer).ParseStatement();
        }
    }
}
