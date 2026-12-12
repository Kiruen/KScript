# 性能基准复现

基准在 Windows 上使用 Release 构建。需要 .NET 10 SDK、CPython 和 Node.js。通过 `--lua` 指定 Lua 可执行文件可加入 Lua 对照，通过 `--ide` 指定专用的本机 KsIDE 实例可测接口响应。

```powershell
dotnet build KScript.Cli -c Release
dotnet build benchmarks/Host -c Release
python benchmarks/run.py --out benchmark-result.json
python benchmarks/run.py --lua C:/tools/lua.exe --ide http://127.0.0.1:5187 --out benchmark-result.json
```

测 KsIDE 前，在另一个终端运行 `$env:KSIDE_PORT = '5187'` 和 `dotnet run --project KsIDE -c Release`。脚本会启动和停止该实例上的调试会话，适合使用独立端口。

| 项目 | 计时边界 |
| --- | --- |
| 预热后执行 | KScript 复用已解析 AST 或已生成指令，脚本环境及 VM 构造在计时区外。其他语言预先载入函数。脚本内的集合构造、循环和调用计入时间。 |
| CLI 启动 | 从父进程发起启动到子进程输出 `42` 并退出，包含进程创建、载入和标准输出。本机文件缓存处于日常状态。 |
| 编译前端 | 从内存中的源码开始，分别记录词法、语法及检查，以及这三步加字节码生成。输入为 12、250、1,000 行赋值脚本。 |
| 进程内存 | Windows `GetProcessMemoryInfo` 的峰值工作集，包括运行时、基准适配器、代码和堆。 |
| KScript 分配量 | 同一线程的 `GC.GetAllocatedBytesForCurrentThread` 差值，仅计执行区内的分配。 |
| KsIDE | 从发出本地 HTTP 请求到读完 JSON 响应体。检查、运行和调试启动使用独立子进程。新版优先分配预热进程，单步继续使用当前调试进程。 |

每个执行组合使用 5 个独立进程。每进程至少预热 280 ms，再记录 5 批样本，每批至少 70 ms。每轮打乱组合顺序并串行运行。每次执行检查固定校验值。内核任务大小、语言源码和预期结果都随仓库保存。Lua 使用官方源码的优化构建，在本次 Windows 环境中用 `os.clock()` 进行批量计时。

CLI 启动和 KsIDE 各收集 20 次样本。执行表使用各进程内样本的中位数再取跨进程中位数。启动与 KsIDE 表使用中位数和 nearest-rank P95。结果 JSON 保留批量样本、迭代数、分配量及峰值工作集。

方法参考 [pyperf 的进程隔离及预热说明](https://pyperf.readthedocs.io/en/latest/run_benchmark.html) 和 [BenchmarkDotNet 的测量阶段](https://benchmarkdotnet.org/articles/guides/how-it-works.html)。
