# IndustrialTcpPacketParser Test Report

Date: 2026-06-30

## Summary

Result: Passed

| Check | Result |
| --- | --- |
| Solution build | Passed |
| Parser tests | Passed |
| TCP demo auto run | Passed |

## Environment

- Target framework: .NET 8
- Solution: `IndustrialTcpPacketParser.sln`
- Test project: `IndustrialTcpPacketParser.Tests`
- Demo project: `IndustrialTcpPacketParser.Demo`

## Commands

```powershell
dotnet build IndustrialTcpPacketParser.sln
dotnet run --no-build --project IndustrialTcpPacketParser.Tests
dotnet run --no-build --project IndustrialTcpPacketParser.Demo -- --auto
```

## Build Result

```text
Build succeeded.
Warnings: 0
Errors: 0
```

## Parser Test Cases

| Case | Purpose | Result |
| --- | --- | --- |
| Decode complete packet | Decodes one complete frame in one receive call | Passed |
| Decode fragmented packet | Preserves partial data until the remaining bytes arrive | Passed |
| Decode sticky packets | Extracts multiple frames from one receive buffer | Passed |
| Recover after noise bytes | Discards invalid bytes and resynchronizes at `AA 55` | Passed |
| Reject corrupted checksum | Rejects bad checksum and recovers at the next valid frame | Passed |
| Reject invalid body length and resync | Rejects over-limit length and recovers at the next valid frame | Passed |

Parser result:

```text
Total: 6
Passed: 6
Failed: 0
```

## Demo Verification

The demo starts a local TCP server and client. The server intentionally sends:

- Noise bytes before a valid frame
- A frame split into two receives
- Two frames merged into one sticky block
- A request/response frame after client send

Observed result:

```text
CLIENT warning: No packet header found, invalid data discarded.
CLIENT packet Version=1, Command=0x10, Body="Frame A sent in two parts"
CLIENT packet Version=1, Command=0x11, Body="Frame B and C are sticky"
CLIENT packet Version=1, Command=0x12, Body="Frame C follows immediately"
CLIENT packet Version=1, Command=0x21, Body="ACK: Auto client request"
```

## Fix Applied During Testing

Testing found one constructor edge case:

- When `maxBodyLength` is intentionally small, the default `initialCapacity` could be larger than the computed maximum packet size.
- The decoder constructor now clamps `initialCapacity` to the maximum packet size instead of throwing immediately.

This keeps small-buffer test and embedded-device scenarios usable while preserving the maximum packet limit.
