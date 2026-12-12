using KScript.Callable;
using KScript.KSystem;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace KScript.AST
{
    public class ForeachStmnt : ASTList
    {
        //用于每次迭代的变量名称
        public string Status { get; private set; }
        //集合(迭代器)对象
        public ASTree Enumrator { get { return this[1] as ASTree; } }
        public ASTree Body { get { return this[2]; } }

        public ForeachStmnt(List<ASTree> list) : base(list)
        {
            Status = (this[0] as ASTLeaf).Text;
        }

        public override object Evaluate(Environment env)
        {
            var inner = new NestedEnv(env);
            var value = Enumrator.Evaluate(env);
            while (!(value is IEnumerable<object>) && value is KObject wrapper)
                value = Arguments.Call(wrapper.Read<IFunction>("iterator"), env);

            if (!(value is IEnumerable<object> collection))
                throw new KException("Value is not iterable.", Enumrator.LineNo);

            foreach (object item in collection)
            {
                Runtime.Debugger.CheckStop();
                inner.PutInside(Status, item);
                if (Body.Evaluate(inner) is InstToken token)
                {
                    if (token.Inst == InstToken.BREAK)
                        return null;
                    if (token.Inst == InstToken.RETURN)
                        return token;
                }
            }
            return null;
        }

        public override string ToString()
        {
            return "<foreach " + Status + " in " + Enumrator
                   + " " + Body + ">";
        }
    }
}
