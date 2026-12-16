# 外设服务器插件（SocketGateway）

从 `MESAPP_CY121 20260922` 的 `MainForm` 外设服务器功能移植而来。使用 .NET 10 重建 TCP 服务端，兼容旧 `MYSocket.dll` 客户端协议，并通过宿主消息总线与 PLC / MES 插件对接。

## 功能

- 按 `data\socket.json` 的监听地址和端口启动 TCP 服务端（插件启动时自动开启，失败只记录日志不阻塞宿主）。
- 兼容旧 `MYSocket.dll` 的线上报文：`BinaryFormatter`（NRBF）序列化的 `MYSocket.OrderInfoDataKit`、`MYSocket.EquipAlarmDataKit`、`MYSocket.AlarmDetailDataKit`，无长度前缀，按 NRBF 结束标记（`MessageEnd`）切分 TCP 流。
- 解码只允许上述白名单类型和 `List<AlarmDetailDataKit>` 容器，不加载任何类型；超长、畸形、未知消息类型会被拒绝并断开该连接，不影响其他客户端。
- 向所有已连接客户端广播 PLC 指令（`OrderInfoDataKit`），`TriggerID` 由本插件自增（`int`，从 1 开始，与旧服务器一致）。
- 收到外设回执 `OrderInfoDataKit` 后发布 `DeviceFeedbackMessage`：
  - 过滤 `DeviceID == -1`、`DeviceID == -99999`、`OrderID == -99999`；
  - 通过 `TriggerID` 找回 PLC `DeviceOrderMessage.TriggerId`（`long`）填入 `DeviceFeedbackMessage.TriggerId`，供 PLC 插件校验触发号；手工模拟指令的回执没有 PLC 待处理触发号，`TriggerId` 为 `null`；
  - `NeedsInboundCheck` 按配置 `NeedsInboundCheck` 与 `NeedsInboundCheckDevices`（空表示全部设备）计算，交给 PLC 插件决定走 `InboundBarcodeMessage` 还是直接回写 PLC。
- 收到报警帧 `EquipAlarmDataKit(DeviceID=-99999)` 后，按每条 `AlarmDetailDataKit` 发布 `AlarmStateMessage`：`AlarmCode=Address`、`AlarmValue=IsRiseEdge?1:0`、`OccurredAt=StartTime`、`UnitId` 由 `Station|Address` 哈希稳定生成；由 MES 插件完成 `AlarmUpload`。
- 界面提供服务器配置、启停/保存、客户端连接表、系统消息（与旧服务器一致的 `MES->客户端`、`客户端->MES`、`报警采集->MES` 传输日志文本）以及命令模拟（广播发送）。

## 配置

运行时配置保存在宿主输出目录的 `Plugins\SocketGateway\data\socket.json`。首次初始化时：

1. 若存在 `socket.json` 则读取；
2. 否则尝试读取宿主目录下旧配置 `SysConfig\ServerNet.xml` 的 `NetIP` / `NetPort` 并生成 `socket.json`；
3. 否则使用默认值 `127.0.0.1:8001`、最大客户端 10，并生成 `socket.json`。

字段：

| 字段 | 说明 |
| --- | --- |
| `ListenIp` | 监听 IPv4 地址 |
| `ListenPort` | 监听端口（1–65535） |
| `MaxClients` | 最大客户端数（1–256，默认 10） |
| `NeedsInboundCheck` | 外设成功回执是否要求业务插件先做进站校验 |
| `NeedsInboundCheckDevices` | 启用进站校验的设备编号列表，空数组表示全部设备 |

修改监听地址、端口或最大客户端数后需要重启服务器生效；进站校验配置保存后立即生效。保存采用临时文件替换并保留 `socket.json.bak`。

## 与旧功能的差异

- `button2_Click` 参数下发模拟未移植：旧工程中不存在名为 `button2` 的控件（死代码），且旧协议 `DeviceID=-99999` 广播需要外部客户端匹配 `ObtainProcessParDataKit` 字段版本。
- 旧页面的“执行列表”（PLC 通讯单元树/属性面板）属于 PLC 插件配置界面，不重复提供。
- “局域网信息/共享盘检测”和“电芯出站数据分析”未移植：前者属于运维工具，后者旧版本为示例数据。
- 旧版 `EquipAlarmDataKit` 上报前判断 MES `OnlineState`；新版本直接发布到总线，由 MES 插件根据自身启用与配置状态决定是否上传。
- 旧版“外设成功回执是否进站”依赖 MES 在线状态或离线补传开关；新版本由 `NeedsInboundCheck` 配置决定，后续业务插件需订阅 `InboundBarcodeMessage` 并发布 `AcquisitionResultMessage` 才能闭环。
- 旧版传输日志额外写入 GB2312 CSV 文件；本插件写入宿主日志和界面事件列表，不生成旧 CSV 文件。
- 旧客户端接收缓冲区为 2048 字节且每次 `Receive` 只解析一条报文：服务端发出的单条报文超过 2048 字节时会记录警告；连续广播多条报文时旧客户端仍存在粘包丢失风险（与原服务器一致的协议限制）。

## 构建

插件位于 `Plugins\SocketGateway`，宿主通过通配项目引用自动构建并部署到宿主输出目录的 `Plugins\SocketGateway`：

```powershell
dotnet build Plugins\SocketGateway\SocketGateway.csproj -c Debug
```

依赖项只有 `Contracts`（共享契约，不复制到插件目录），无额外第三方包。
