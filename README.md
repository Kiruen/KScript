# KScript

**English** | [简体中文](README.zh-CN.md)

**A dynamic scripting language implemented in C#, featuring an AST interpreter, a bytecode VM, and the KsIDE visual workbench.** Edit scripts in KsIDE, inspect tokens, ASTs, and disassembled bytecode, then set breakpoints directly on source lines and step through VM execution.

![KsIDE Fibonacci program, output, and bytecode listing](docs/screenshots/kside-workbench.png)

## Quick Start

Requires Windows and the .NET 10 SDK. Run from the repository root:

```powershell
dotnet build -c Release
dotnet run --project KScript.Cli -c Release --no-build -- examples/sum.ks
dotnet run --project KsIDE -c Release --no-build
```

The CLI example outputs `6 12`. Open [KsIDE](http://127.0.0.1:5186) in your browser and click **Run** to execute the default Fibonacci sample (`8`). Click line 3 to set a breakpoint, then use **Debug → Continue** and **Step** to inspect the call stack, operands, and variable bindings instruction by instruction.

![KsIDE paused inside Fibonacci showing call stack, operands, and bindings](docs/screenshots/kside-debug.png)

## Highlights

- **Dual Execution Backends**: Tree-walking AST interpreter and stack-based bytecode virtual machine.
- **Visual Debugger (KsIDE)**: Source-level breakpoints, single-step execution, live call stack, operand stack, and lexical scope inspection.
- **Compiler Pipeline**: Hand-written lexer, recursive-descent parser, AST visualizer, and bytecode compiler/disassembler.

For full Chinese documentation, see [README.zh-CN.md](README.zh-CN.md).
