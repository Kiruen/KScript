using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KScript.AST;

namespace KScript
{
    public class KException : Exception
    {
        public int Location { get; set; }

        public string Detail { get; }

        public KException(string msg, int loc) : this(msg, loc, (Exception)null) { }

        public KException(string msg, int loc, Exception inner)
            : base("Runtime error: " + msg + "\r\nAt line: " + loc, inner)
        {
            Location = loc;
            Detail = msg;
        }

        public KException(string msg, object arg, int loc) 
            : this(msg + arg, loc)
        { }
    }

    public class ParseException : Exception
    {
        public int Line { get; internal set; }
        public int Column { get; }
        public bool AtEndOfInput { get; }

        public ParseException(Token t) : this("", t)
        { }
        public ParseException(string msg, Token t)
            : base("Unexpected " + location(t) + "." + (msg.Length == 0 ? "" : " " + msg))
        {
            Line = t.LineNo;
            Column = t.Column;
            AtEndOfInput = t == Token.EOF;
        }
        private static string location(Token t)
        {
            if (t == Token.EOF)
                return "end of input";
            else
                return "'" + t.Text + "'";
        }
        public ParseException(IOException e) : base(e.Message)
        { }

        public ParseException(string msg) : base(msg)
        { }
    }
}
