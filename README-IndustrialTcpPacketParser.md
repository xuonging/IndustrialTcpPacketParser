# IndustrialTcpPacketParser

根据 TCP 粘包、分包文章实现的现代 C# 工业级报文解析器与 demo。

## 协议格式

```text
[Magic 2B] [Version 1B] [Command 1B] [BodyLength 4B] [Body NB] [Checksum 2B]
```

约定：

- `Magic`: `AA 55`
- 字节序：大端序
- `BodyLength`: 只表示 Body 字节数
- `Checksum`: 对 checksum 前面的所有字节做 16 位累加和
- 默认最大 Body：1 MB

## 工程结构

- `IndustrialTcpPacketParser`: 封装库
  - `PacketDecoder`: 流式解析器，处理粘包、分包、脏数据和错位帧头
  - `PacketEncoder`: 报文编码器
  - `IndustrialTcpClient`: TCP 客户端封装
  - `TcpPacket`: 业务报文模型
- `IndustrialTcpPacketParser.Demo`: 控制台 demo

## 运行 demo

```powershell
cd D:\wwwroot\MES
dotnet run --project IndustrialTcpPacketParser.Demo
```

自动验证模式：

```powershell
dotnet run --project IndustrialTcpPacketParser.Demo -- --auto
```

demo 会启动本地 TCP 服务端并连接它，然后服务端会故意发送：

- 脏数据
- 半包
- 粘包

客户端会通过 `PacketDecoder` 重新同步并输出完整报文。

## 使用示例

```csharp
await using IIndustrialTcpClient client = new IndustrialTcpClient(
    new IndustrialTcpClientOptions
    {
        Host = "192.168.1.10",
        Port = 5020
    });

client.PacketReceived += (_, e) =>
{
    Console.WriteLine($"Command=0x{e.Packet.Command:X2}, Length={e.Packet.BodyLength}");
};

await client.ConnectAsync();

await client.SendAsync(new TcpPacket(
    Version: 1,
    Command: 0x10,
    Body: Encoding.UTF8.GetBytes("READ")));
```
