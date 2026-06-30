# IndustrialTcpPacketParser 测试报告

测试日期：2026-06-30

## 测试结论

结论：通过

| 检查项 | 结果 |
| --- | --- |
| 解决方案编译 | 通过 |
| 报文解析器测试 | 通过 |
| TCP Demo 自动运行 | 通过 |

## 测试环境

- 目标框架：.NET 8
- 解决方案：`IndustrialTcpPacketParser.sln`
- 测试项目：`IndustrialTcpPacketParser.Tests`
- Demo 项目：`IndustrialTcpPacketParser.Demo`

## 执行命令

```powershell
dotnet build IndustrialTcpPacketParser.sln
dotnet run --no-build --project IndustrialTcpPacketParser.Tests
dotnet run --no-build --project IndustrialTcpPacketParser.Demo -- --auto
```

## 编译结果

```text
Build succeeded.
Warnings: 0
Errors: 0
```

说明：

- 解决方案可以完整编译。
- 类库、Demo、测试项目均编译成功。
- 编译过程中没有警告和错误。

## 报文解析器测试用例

| 用例 | 验证目标 | 结果 |
| --- | --- | --- |
| Decode complete packet | 一次接收完整报文时能够正确解析 | 通过 |
| Decode fragmented packet | 报文被拆成多段接收时能够保留半包并最终组帧 | 通过 |
| Decode sticky packets | 一次接收多个连续报文时能够逐帧提取 | 通过 |
| Recover after noise bytes | 报文前存在脏数据时能够丢弃无效字节并重新同步到 `AA 55` 帧头 | 通过 |
| Reject corrupted checksum | 校验码错误时能够拒绝坏包，并继续恢复到后续合法报文 | 通过 |
| Reject invalid body length and resync | 长度字段超过限制时能够拒绝异常报文，并恢复到后续合法报文 | 通过 |

解析器测试结果：

```text
Total: 6
Passed: 6
Failed: 0
```

## Demo 验证

Demo 会启动本地 TCP 服务端和客户端。服务端会故意制造以下典型 TCP 字节流场景：

- 合法报文前插入脏数据。
- 将一个完整报文拆成两段发送，用于模拟分包。
- 将两个完整报文合并成一个连续数据块发送，用于模拟粘包。
- 客户端发送请求后，服务端返回响应报文。

关键输出记录：

```text
CLIENT warning: No packet header found, invalid data discarded.
CLIENT packet Version=1, Command=0x10, Body="Frame A sent in two parts"
CLIENT packet Version=1, Command=0x11, Body="Frame B and C are sticky"
CLIENT packet Version=1, Command=0x12, Body="Frame C follows immediately"
CLIENT packet Version=1, Command=0x21, Body="ACK: Auto client request"
```

验证结论：

- 解析器可以识别并丢弃帧头前的无效数据。
- 分包场景下，解析器不会丢失半包数据。
- 粘包场景下，解析器可以连续提取多帧。
- 客户端请求和服务端响应可以完成端到端解析。

## 测试中发现并修复的问题

测试发现一个构造函数边界问题：

- 当 `maxBodyLength` 被设置得较小时，默认 `initialCapacity` 可能大于计算得到的最大报文长度。
- 原实现会直接抛出异常，导致小缓冲区或嵌入式设备场景下不够友好。
- 当前实现已改为将 `initialCapacity` 自动收敛到最大报文长度。

修复效果：

- 保留最大报文长度限制。
- 支持较小 `maxBodyLength` 的测试和运行场景。
- 不影响正常大报文解析逻辑。
