using System.Collections.Generic;

namespace KScript.AST
{
    internal sealed class ConditionalExpr(List<ASTree> children) : ASTList(children)
    {
        public override object Evaluate(Environment env)
        {
            if (this[0].Evaluate(env) is not double condition)
                throw new KException("Conditional expression requires a numeric condition.", LineNo);
            return (condition != 0 ? this[1] : this[2]).Evaluate(env);
        }
    }
}
