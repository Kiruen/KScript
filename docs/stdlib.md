# KScript 标准库

引擎初始化后可以直接使用下列函数。更多集合成员由各内建类型本身提供。

| 名称 | 行为 |
| --- | --- |
| `print(...values)` / `write(...values)` | 输出到终端。`print` 添加换行。 |
| `readLine()` | 读取一行，文件结束时返回 `null`。 |
| `read()` / `readAsyn()` / `clear()` | 面向交互终端的按键输入及清屏。 |
| `len(value)` | 返回字符串、列表、元组、字典、集合或宿主数组的长度。字符串长度以 UTF-16 代码单元计数。 |
| `toNum(value)` / `toNumber(value)` | 按不变区域性转换为数值。 |
| `toStr(value)` / `typeof(value)` | 返回文本或引擎类型对象。 |
| `dict()` / `tup(...values)` | 创建空字典或包含给定参数的元组。 |
| `random()` / `random(min, max)` | 返回 `[0, 1)` 内的数值，或在整数端点范围内取值，排除上界。 |
| `sleep(ms)` / `currentTime()` | 按毫秒等待，或返回本机时间的文本。 |
| `eval(code)` | 在独立的、带标准库的环境里执行 KScript 并返回结果。 |
| `assert expr` | 断言表达式为真，失败时抛出运行错误。 |

## 宿主对象

- `Math` 暴露宿主数学操作及常量 `pi` 和 `e`。
- `Regex.test(text, pattern)` 执行全字符串匹配。`Regex.matches(text, pattern)` 返回匹配文本的元组。
- `File.read(path)` 读取文本。`File.write(path, text, 'ov')` 覆盖写入，`'ap'` 追加。相对路径以进程工作目录为准。
- `Class` 提供历史类加载接口。`alert(value)` 显示 Windows 对话框。
