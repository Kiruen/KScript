# KScript 语言测试基线

测试设计参考 [CPython 开发者指南](https://devguide.python.org/runtests/) 对隔离、可重复性以及正常和错误路径的要求。用例按 KScript 的语义检查结果和诊断。

在仓库根目录使用 Windows 上的 .NET 10 SDK 运行以下命令。

```powershell
dotnet build -c Release
dotnet run --project KScript.Tests -c Release --no-build
$cli = 'KScript.Cli/bin/Release/net10.0-windows/kscript.dll'
dotnet run --project KScript.Tests -c Release --no-build -- --language $cli
dotnet run --project KScript.Tests -c Release --no-build -- --language $cli collections/tuple-position
```

`--language` 支持用组名或 `组名/用例名` 重跑。失败退出码为 1，输出包含输入和实际结果。CLI 用例启动独立进程，检查退出码、标准输出和标准错误。涉及文件的用例使用临时目录。

## 首轮结果

Windows、.NET 10、Release，引擎版本 `cb1f837`。共 **194/200** 项通过。函数组 18/20，集合组 16/20。词法、表达式、诊断、控制流、对象、标准库、集成程序和 CLI / REPL 八组均为 20/20。

内建集合改用直接索引后，`collections/tuple-position` 和 `collections/tuple-is-immutable` 已通过。最新复测为 **196/200**。

| 用例 | 预期 | 实际 |
| --- | --- | --- |
| `functions/main-native-name-collision` | `def read(){42} main.read()` 返回 42 | 将标准库的 `OLNativeFunc` 强制转换为 `OLFunction` 时失败 |
| `functions/lambda-too-many-arguments` | 单参数 Lambda 收到两个实参时报参数数量错误 | 调用成功且后一个实参覆盖形参 |
| `collections/tuple-position` | `tup('a','b')[1]` 返回 `'b'` | 反射查找索引 getter 时遇到重载歧义 |
| `collections/tuple-is-immutable` | 向元组索引赋值时报 KScript 运行时错误 | 反射查找索引 setter 时抛出 CLR 的 `AmbiguousMatchException` |
| `collections/set-union` | `len({1,2}.union({2,3}))` 返回 3 | 省略第二个参数时发生空引用错误 |
| `collections/set-intersection` | `len({1,2}.intersect({2,3}))` 返回 1 | 省略第二个参数时发生空引用错误 |
