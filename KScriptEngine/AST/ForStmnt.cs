using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace KScript.AST
{
    public class ForStmnt : ASTList
    {
        public ASTree Initial { get { return this[0]; } }
        public ASTree Condition { get { return this[1]; } }
        public ASTree SideEffect { get { return this[2]; } }
        public ASTree Body { get { return this[3]; } }

        public ForStmnt(List<ASTree> list) : base(list) { }

        public override object Evaluate(Environment ev)
        {
            var inner = new NestedEnv(ev);
            Initial.Evaluate(inner);
            while (true)
            {
                Runtime.Debugger.CheckStop();
                if (!Condition.IsEmpty)
                {
                    if (!(Condition.Evaluate(inner) is double condition))
                        throw new KException("For condition must be a number.", Condition.LineNo);
                    if (condition == 0)
                        return null;
                }

                if (Body.Evaluate(inner) is InstToken token)
                {
                    if (token.Inst == InstToken.BREAK)
                        return null;
                    if (token.Inst == InstToken.RETURN)
                        return token;
                }
                SideEffect.Evaluate(inner);
            }
        }

        //子类new 父类引用子类实例时只能访问到父类的方法
        //子类override(与 virtual搭配) 父类引用子类实例时访问子类的方法
        public override string ToString()
        {
            return "<for " + Initial + " " + Condition 
                + " " + SideEffect + " " + Body + ">";
        }
    }
}
