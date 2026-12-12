using KScript.AST;
using KScript.Callable;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KScript.Runtime
{
    public enum DebugActions
    {
        StepAllBeforeHit = 1,
        StepOver = 2,
        StepIn = 3,
        StepReturn = 4,
    }

    /// <summary>
    /// 脚本系统内置调试器
    /// </summary>
    public static class Debugger
    {
        private static readonly object pauseLock = new object();
        private static bool paused;
        private static volatile bool stopRequested;

        public static Thread TCProgram { get; set; }
        public static Environment VarTable { get; set; }

        public static bool WillStepIn { get; set; }
        public static bool WillStepOver { get; set; }
        public static bool Debugging { get; set; }
        public static bool Hitted
        {
            get { return BreakPoints.Contains(CurrLineNo); }
        }

        public static HashSet<int> BreakPoints { get; set; }
                                        = new HashSet<int>();
        public static Stack<IFunction> CallStack { get; set; }
                                        = new Stack<IFunction>(32);

        public static int DebuggingStackLevel { get; set; }
        public static int StackLevel
        {
            get { return CallStack.Count; }
        }

        public static int CurrLineNo { get; set; }

        public static IFunction CurrentFunc
        {
            get { return CallStack.Count == 0 ? 
                        null : CallStack.Peek(); }
        }

        public static Action<int, Environment> OnUpdate { get;set; }

        public static void Run(HashSet<int> breakPoints, ThreadStart actions)
        {
            if (TCProgram?.IsAlive == true)
                throw new InvalidOperationException("A debug session is already running.");
            stopRequested = false;
            CallStack.Clear();
            
            WillStepOver = false;
            Debugging = false;
            DebuggingStackLevel = 1;
            CurrLineNo = 0;
            //注意,此变量引用的是text的变量
            BreakPoints = breakPoints;
            TCProgram = new Thread(() =>
            {
                try { actions(); }
                catch (OperationCanceledException) when (stopRequested) { }
            });
            TCProgram.Start();
        }

        public static void UpdateData(int lineNo, Environment env)
        {
            CurrLineNo = lineNo;
            VarTable = env;
            //更新回调
            //2017-10-23 18:04:34 新增了&& DebuggingStackLevel == StackLevel
            if (Debugging && DebuggingStackLevel == StackLevel)
                OnUpdate?.Invoke(lineNo, env);
        }

        public static void PushFunc(IFunction funcInfo)
        {
            if (StackLevel < 256)
            {
                CallStack.Push(funcInfo);
                if (WillStepIn)
                    DebuggingStackLevel = StackLevel;
            }
            else
                throw new KException("Stack overflow!", CurrLineNo);
        }

        public static void PopFunc()
        {
            //如果正在调试当前层,则退出到当前层上一层
            if (DebuggingStackLevel == StackLevel)
                DebuggingStackLevel--;
            CallStack.Pop();
        }

        internal static void CheckStop()
        {
            if (stopRequested && Thread.CurrentThread == TCProgram)
                throw new OperationCanceledException();
        }

        public static void TrySuspend()
        {
            if (Thread.CurrentThread != TCProgram)
                return;

            lock (pauseLock)
            {
                CheckStop();
                if (Hitted)
                {
                    WillStepOver = true;
                    WillStepIn = false;
                    DebuggingStackLevel = StackLevel;
                    Debugging = true;
                }
                else if (WillStepIn)
                    DebuggingStackLevel = StackLevel;

                paused = WillStepIn || WillStepOver && DebuggingStackLevel == StackLevel;
            }
            if (!paused)
                return;
            OnUpdate?.Invoke(CurrLineNo, VarTable);
            lock (pauseLock)
            {
                while (paused && !stopRequested)
                    Monitor.Wait(pauseLock);
                paused = false;
                CheckStop();
            }
        }

        public static void Continue(DebugActions next = DebugActions.StepAllBeforeHit)
        {
            lock (pauseLock)
            {
                if (!paused)
                    return;
                WillStepIn = next == DebugActions.StepIn;
                WillStepOver = next == DebugActions.StepOver || next == DebugActions.StepReturn;
                Debugging = next != DebugActions.StepAllBeforeHit;
                if (next == DebugActions.StepReturn)
                    DebuggingStackLevel--;
                paused = false;
                Monitor.PulseAll(pauseLock);
            }
        }

        public static void Stop()
        {
            lock (pauseLock)
            {
                stopRequested = true;
                Monitor.PulseAll(pauseLock);
            }
        }
    }
}
