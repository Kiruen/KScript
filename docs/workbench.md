# KsIDE 与字节码 VM

KsIDE 是本机浏览器工作台，依赖 Windows 和 .NET 10 SDK。服务默认监听 `127.0.0.1:5186`，可通过 `KSIDE_PORT` 指定端口。

```powershell
dotnet run --project KsIDE -c Release
```

## 走一遍执行链路

1. 打开 [KsIDE](http://127.0.0.1:5186)。编辑器默认加载 `fibonacci.ks`。也可以通过 Explorer 打开本地 `.ks` 文件。浏览器保存当前草稿，下载按钮导出源文件。
2. 点击 **Check**，在 Inspector 的 **Tokens**、**AST** 和 **Bytecode** 查看同一份源代码的各个阶段。点击诊断或带源码行号的表格行可以跳回编辑器。
3. 点击第 3 行行号设置断点，点击 **Debug**，再点击 **Continue**。VM 会在进入 `fib` 函数后停下。切换 **VM state** 查看调用帧、操作数、局部及捕获绑定。**Step** 执行一条真实指令。
4. 清除断点并继续完成执行，或用 **Run** 直接运行。Fibonacci 示例输出 `8`，`closures.ks` 输出 `41 42`。**Input** 为使用 `readLine()` 的脚本提供标准输入。

## CLI 与验证

```powershell
dotnet run --project KScript.Cli -- --disassemble examples/nested-syntax.ks
dotnet run --project KScript.Cli -- --engine vm examples/sum.ks
dotnet run --project KScript.Tests -c Release
```

字节码编译器按函数生成指令块。VM 为每次调用创建帧和操作数栈，闭包持有定义时的词法环境，跳转指令处理分支、短路和循环。VM 已覆盖算术、局部声明、以变量为目标的赋值、普通及变长函数、递归、闭包、`if`、`while`、`for`、`foreach`、`match` 和基础集合及宿主函数调用。

类和导入、`try/catch`、静态变量、字符串插值、复杂赋值目标以及要求宿主回调接收 VM 闭包的功能使用 **AST interpreter**。VM 编译器遇到不支持的语法时给出 `KS3001`。字节码目前是内存中的指令序列，反汇编可通过 CLI 查看。

工作台在子进程中完成编译和执行。服务会预热两个待用进程，每个进程执行一次检查、运行或调试会话后退出。并发请求用完预热进程时，会为请求按需启动新进程。执行命令等待响应最多五秒，VM 运行还受指令预算限制。工作台面向当前用户信任的本地脚本。
