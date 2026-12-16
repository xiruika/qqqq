# PLC 通讯插件

在仓库根目录执行下面的构建命令。宿主通过已有的插件项目通配引用构建此项目，将生成的清单和依赖部署到宿主输出目录的 `Plugins/PLC`。

```text
dotnet build DataCollectionSystem/DataCollectionSystem.csproj -c Debug
```

插件使用 Windows x64 和 .NET 10。部署目录包含 `DataCollectionSystem.PlcPlugin.dll`、同名插件清单、供应商的 `PLC.dll` 1.0.26.708、`TwinCAT.Ads.dll`、`TcAdsDll.dll` 和串口运行依赖。ADS 连接使用本机 ADS Router 及对应路由。

## 端口配置

Debug 构建首次部署时，将默认配置复制到宿主输出目录的 `DataCollectionSystem/bin/Debug/net10.0-windows/Plugins/PLC/data/plc.json`。配置包含两条端口的连接参数、有序 ComUnit 列表、各单元的业务参数和点位，以及运行参数和通讯测试设置。重复构建保留部署目录中已有的 `plc.json`。

- 在宿主启用“PLC 通讯”后，在“端口配置”页通过“通讯端口选择”切换“信号读取端口”和“MES 流程端口”，三栏分别编辑连接与轮询、执行列表/可用模块、所选模块参数与地址。首次加载时两条生产轮询都关闭，附录中的 38 个单元保持原使能值。
- 勾选“启动生产轮询”后点击底部“配置参数保存”，即可按配置建立连接并应用全局参数与通讯测试设置。
- 两个端口各用一个连接和一个反馈队列。断线期间保留未出队的结果。发生写入失败时记录结果并继续处理后续反馈。热应用只重建发生变化的端口。连接及目标单元配置一致时，尚未写入的反馈可转移到新循环。
- 协议切换会重建所选端口的点位，业务参数保留。同一端口内的扫码单元必须使用不同的 `ScanType`。界面保存会更新 `data/plc.json`，`data/plc.json.bak` 保留上次版本。手动编辑 JSON 后，重新启用插件即可读取该文件。
- “通讯测试”提供独立的连接和点位。编辑连接参数后，按“连接”应用新参数。循环写入按相同点位和值执行，点击“停止循环写入”退出。

导入数据来自 CY121 原 EIP 配置，共 Signal 30 个、MES 8 个实例，287 个地址字段含 12 个空标签。生产端口保留 EIP 快照和原有顺序。Modbus ASCII 使用与 RTU 一致的点位字段，按串行规范编码和校验帧。 [Modbus 串行规范](https://www.modbus.org/file/secure/modbusoverserial.pdf)

## 与外设和 MES 对接

PLC 插件通过宿主消息总线发布通讯事件，业务适配器订阅 `Contracts.Messages` 中的消息，并发布对应的结果消息；总线投递后，PLC 插件内部再调用原有处理方法。`PlcPlugin.EventReceived` 和原有 public 方法保留用于兼容和单插件测试，跨插件集成应优先使用总线。

| PLC 事件或业务输入 | 跨插件消息 |
| --- | --- |
| `DeviceOrder` | 订阅 `DeviceOrderMessage`。外设返回后发布 `DeviceFeedbackMessage`；进站验证时发布 `InboundBarcodeMessage`，验证后发布 `AcquisitionResultMessage` |
| `ScanRequested`、`ScanMatched`、`ComponentInstallRequested` | 订阅对应事件消息；用 `DeviceFeedbackMessage` 提供外设条码，匹配后通过 `ScanResultMessage` 或 `ComponentInstallResultMessage` 写业务结果 |
| `PlcMaterialReport` | 订阅 `MaterialReportMessage`，用 `MaterialResultMessage` 按类型定位首个上料或上下机单元。寿命上报由业务适配器消费 |
| `PermissionRequested` | 订阅 `PermissionRequestedMessage`，用 `PermissionResultMessage` 发送结果、权限及用户名 |
| `EquipmentState`、`ProductionData` | 订阅 `EquipmentStateMessage`、`ProductionRecordMessage` |
| `CellExit` | 订阅 `CellExitMessage`，用 `CellExitResultMessage` 按在线状态、防错模式、MES 响应和 NG 原因选择 1 或 2。待回写请求仍可按 `RequestId` 从 `GetPendingCellExits` 查询 |
| MES 工艺参数 | 打开全局下发后发布 `ProcessParametersMessage`。当前附录要求匹配 10 个 EIP 标签，旧入口按顺序组装 7 个值，需使用现场确认的映射 |

启用 CSV 保存时，插件在数据目录的 `production` 下记录极卷、踢废与电芯数据。内部码对应的电芯暂存数据在出站时替换为正式条码后归档。`cell-exit` 记录待回写和已选择保留的离线请求。CSV 使用 UTF-8 BOM 和标准字段转义。

Socket 传输、MES 请求、账号数据库查询和共享目录同步由业务适配器对接。现场验收需使用实际 PLC 点表、设备、ADS 路由、串口和 MES 响应。
