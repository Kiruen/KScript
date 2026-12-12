using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace KScript.AST
{
    public class WhileStmnt : ASTList
    {
        public ASTree Condition { get { return this[0]; } }
        public ASTree Body { get { return this[1]; } }

        public WhileStmnt(List<ASTree> list) : base(list) { }

        public override object Evaluate(Environment env)
        {
            var inner = new NestedEnv(env);
            while (true)
            {
                Runtime.Debugger.CheckStop();
                if (!(Condition.Evaluate(env) is double condition))
                    throw new KException("While condition must be a number.", Condition.LineNo);
                if (condition == 0)
                    return null;
                if (Body.Evaluate(inner) is InstToken token)
                {
                    if (token.Inst == InstToken.BREAK)
                        return null;
                    if (token.Inst == InstToken.RETURN)
                        return token;
                }
            }
        }

        //子类new 父类引用子类实例时只能访问到父类的方法
        //子类override(与 virtual搭配) 父类引用子类实例时访问子类的方法
        public override string ToString()
        {
            return "<while " + Condition + " " + Body + ">";
        }
    }
}
