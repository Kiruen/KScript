# KScript

[English](README.md) | **简体中文**

**用 C# 实现的动态脚本语言，带 AST 解释器、字节码 VM 和可视化工作台。** 在 KsIDE 中编辑脚本，查看词元、语法树和反汇编，然后在同一份源码上给 VM 设断点并逐条执行。

[快速开始](#快速开始) · [语言与运行时](#语言与运行时) · [性能实测](#性能实测) · [项目结构](#项目结构)

![KsIDE 中的 Fibonacci 程序、运行输出与字节码列表](docs/screenshots/kside-workbench.png)

## 快速开始

需要 Windows 和 .NET 10 SDK。以下命令在仓库根目录运行。

```powershell
dotnet build -c Release
dotnet run --project KScript.Cli -c Release --no-build -- examples/sum.ks
dotnet run --project KsIDE -c Release --no-build
```

命令行示例输出 `6 12`。在浏览器打开 [KsIDE](http://127.0.0.1:5186)，点击 **Run**，默认 Fibonacci 示例输出 `8`。点击第 3 行行号设置断点，再用 **Debug → Continue** 进入 `fib`，通过 **Step** 查看一条指令如何改变栈、变量和执行位置。

![KsIDE 在 Fibonacci 函数内暂停，右侧显示调用栈、操作数和绑定](docs/screenshots/kside-debugger.png)

### 命令行

| 工作流 | 命令 |
| --- | --- |
| 运行文件 | `dotnet run --project KScript.Cli -- examples/sum.ks` |
| 检查语法与控制流 | `dotnet run --project KScript.Cli -- --check examples/sum.ks` |
| 切换到 VM | `dotnet run --project KScript.Cli -- --engine vm examples/sum.ks` |
| 查看字节码 | `dotnet run --project KScript.Cli -- --disassemble examples/nested-syntax.ks` |
| 执行内联脚本 | `dotnet run --project KScript.Cli -- -e "print(6 * 7)"` |
| 进入交互式 REPL | `dotnet run --project KScript.Cli -- --repl` |

REPL 保留变量与函数。未闭合的代码块可继续多行输入，用 `:cancel` 取消当前输入，用 `:quit` 退出。

## 语言与运行时

```kscript
def counter(start) {
    var value = start
    return func() {
        value += 1
        return value
    }
}
var next = counter(40)
print(next(), next()) // 41 42
```

- **语言**。动态类型、词法作用域、闭包、递归、按参数数量重载、变长参数、集合字面量、切片、元组解包和 `match`。历史 AST 后端还支持类、继承、静态成员、异常处理、模块导入及 C# 宿主互操作。[语言规范](docs/language.md) · [标准库](docs/stdlib.md)
- **前端**。分词后用递归下降解析声明和语句，按优先级与结合性构造表达式 AST。语法检查验证 `return`、`break` 和 `continue` 的词法上下文。
- **执行**。AST 后端直接执行语法树。VM 后端将函数编译为指令块，维护操作数栈、调用帧和闭包捕获。VM 当前覆盖核心语法子集。类、`try/catch`、导入、静态变量、字符串插值和复杂赋值目标可通过 AST 后端运行。[VM 支持范围](docs/workbench.md)
- **KsIDE**。编辑器提供语法高亮、本地草稿、打开及下载 `.ks` 文件、诊断跳转和标准输入面板。Inspector 显示词元、AST、字节码及 VM 状态，编译与执行在本机子进程中完成。[工作台指南](docs/workbench.md)

```mermaid
flowchart LR
    Source[".ks 源码"] --> Lexer["Lexer"]
    Lexer --> Parser["Parser / AST"]
    Parser --> AST["AST 解释器"]
    Parser --> Compiler["字节码编译器"]
    Compiler --> VM["栈式 VM"]
    AST --> Result["输出 / 诊断"]
    VM --> Result
    VM --> Debug["断点 / 栈帧 / 变量"]
```

## 性能实测

最近的同机 A/B 中，KsIDE 检查示例的中位数由 **589 ms 降到 135 ms**，VM 字典读取用例的托管分配由 **15.76 MiB 降到 12.28 MiB**。[优化后同机对照](docs/performance.md#优化后同机对照)

在同一台 Ryzen 5 5600G、Windows 11、.NET 10.0.16 机器上，将 KScript 的两套引擎与 CPython 3.11.4、Lua 5.5.1、Node.js 24.14.0 对照。每项工作负载在 5 个独立进程中预热并采样。各语言执行等价算法，并校验结果。

| 预热后执行，ms / 次 | KScript AST | KScript VM | CPython | Lua | Node.js |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2 万次累加 | 20.384 | 15.392 | 0.765 | 0.099 | 0.007 |
| 1,200 组 GCD | 21.307 | 12.602 | 0.470 | 0.189 | 0.013 |
| 递归 Fibonacci | 19.413 | 15.395 | 0.410 | 0.202 | 0.040 |
| 2,500 次闭包调用 | 9.418 | 11.724 | 0.205 | 0.067 | 0.002 |
| 列表遍历 | 19.934 | 17.947 | 0.774 | 1.143 | 0.020 |
| 字典读取 | 27.550 | 30.374 | 0.666 | 0.215 | 0.139 |
| Mandelbrot 迭代 | 26.463 | 19.127 | 1.611 | 0.380 | 0.015 |

- **执行**。按七项中位数计算，VM 在五项领先，耗时比的几何平均为 **1.18× 加速**。闭包和字典读取分别比 AST 多耗时约 24% 和 10%。以本组任务的几何平均计，VM 耗时约为 CPython 的 28×、Lua 的 76×、Node.js 的 1,027×。
- **启动与内存**。CLI 输出 `42` 并退出的中位数为 AST **320 ms**、VM **363 ms**。热执行进程的峰值工作集，中位数均为 **52.7 MiB**。
- **工作台**。本机 API 的检查示例、运行 VM、启动调试和单步中位数分别为 **733 ms、801 ms、787 ms、10.6 ms**。预览、运行和调试启动均创建子进程。

这组结果描述当前实现和指定工作负载。部分样本波动较大，详见[性能测评](docs/performance.md)、[原始样本](benchmarks/baseline-0255afb.json)和[复现步骤](benchmarks/README.md)。

## 测试

```powershell
dotnet run --project KScript.Tests -c Release
$cli = 'KScript.Cli/bin/Release/net10.0-windows/kscript.dll'
dotnet run --project KScript.Tests -c Release -- --language $cli
```

当前主回归套件为 **89/89**。独立语言套件为 **196/200**，剩余 4 项失败的最小复现见[测试报告](KScript.Tests/README.md)。

## 项目结构

| 路径 | 内容 |
| --- | --- |
| [KScriptEngine](KScriptEngine/) | Lexer、Parser、AST、标准库和宿主互操作 |
| [Bytecode](KScriptEngine/Bytecode/) | 编译器、反汇编和可单步的虚拟机 |
| [KScript.Cli](KScript.Cli/) | 文件执行、语法检查、反汇编与 REPL |
| [KsIDE](KsIDE/) | 本地浏览器工作台和执行进程 |
| [KScript.Tests](KScript.Tests/) | 回归测试、AST/VM 对照和 CLI 测试 |
| [benchmarks](benchmarks/) | 五种引擎的基准脚本、运行器和结果 |
| [examples](examples/) | 集合处理、嵌套函数和复合语法示例 |

KScript 起源于作者大二时的 C# 解释器练习。早期桌面 KsIDE 和 KForm 设计可在[历史版本](https://github.com/Kiruen/KScript/tree/f2aae86)中查看。
