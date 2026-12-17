# MES 插件

## 1. 消息接入原则

- MES 插件只引用 `Contracts`，通过 `IPluginContext.Runtime.Bus` 订阅消息，不引用 PLC 插件程序集。
- 订阅回调只做 `MessageId` 去重和非阻塞入队，不执行 HTTP 请求。
- 单个后台任务从有界队列（容量 256）串行消费，同一时刻最多一个 MES HTTP 请求，消息按到达顺序处理。
- 插件停止时先拒绝新消息、释放订阅，再取消进行中的请求并等待后台任务结束。
- 单条消息处理异常只记录日志，不影响后续消息和 Host。
- 相同 `MessageId` 在最近 1024 条缓存内只处理一次；如果同一条业务数据以新的 `MessageId` 重新发布，仍会再次上传。

## 2. 已接入的消息与 MES 接口

| PLC 消息 | 消息字段 | MES 接口 | 已有数据 | 缺失数据 | 处理 |
| --- | --- | --- | --- | --- | --- |
| `EquipmentStateMessage` | `UnitId`、`State`、`StartTime`、`OccurredAt`、`MessageId` | `StateAndStopReasonUpload` | `Status`=`State`；`Start_Time`=`StartTime`，无则用 `OccurredAt`；`EquipPC_ID`/`EquipPC_Password`/`Equip_Code` 取 MES 配置；`Upload_Time` 取请求时间 | 停机原因 `Reason_Code`：PLC `EquipState` 单元当前只配置一个状态点位，没有原因数据 | 已订阅；`Reason_Code` 保持 `null`，不伪造；配置不完整或 `Enabled=false` 时跳过并记录日志 |

### Contracts 变更

- 修改 `EquipmentStateMessage`：增加可选字段 `DateTimeOffset? StartTime = null`，用于区分状态开始时间和周期重报时间。
- PLC 插件 `PlcUnit.ReadState` 记录状态切换时刻 `PlcCycle.StateStart`，状态变更或周期上报时都携带该时刻。

## 3. 未接入的现有 PLC 消息

以下消息暂不订阅，`MesApiService` 中对应 API 能力保留，等待上层业务流程提供参数或明确业务映射。

| PLC 消息 | 消息字段 | 可能相关的 MES 接口 | 是否具备数据 | 缺少的数据 / 原因 |
| --- | --- | --- | --- | --- |
| `MaterialReportMessage` | `UnitId`、`ScanType`、`Action`（`Unload`/`Remove`/`ToolUsage`）、`Barcode`、`Quantity` | `ToolingUsageUpload`（`ToolUsage`）；`Unload`/`Remove` 与校验类接口的业务对应未定义 | 否 | `ToolUsage` 缺少使用周期 `Start_Time`（PLC 内部 `UsageSince` 未传入消息）和 `Tooling_Location` 定义；`Unload`/`Remove` 缺少 `Feeding_Code`、`Manufacture_Code`、`Lot_No`、`Operator` 等 |
| `ProductionRecordMessage` | `MachineNo`、`Kind`（`Coil`/`Battery`/`Exclude`）、`Values`（原始字符串列表）、`SaveData` | `ResultDataUploadElectrode`、`ResultDataUploadAssembly`、`StepResultDataUploadAssembly`、`SortResultDataUploadAssembly`、`ProcessDataUpload`、`File_PathUpload` | 否 | 缺少 `Values` 下标到各 DTO 的业务映射；缺少/需明确 `Start_Time`、`End_Time`、`Manufacture_Code`、`Operator`、`Out_Lot_No`、托盘/WIP 列表、`NG_Detail`、参数编码、文件路径/文件名、`Passed` 等 |
| `CellExitMessage` | `UnitId`、`RequestId`、`Barcode`、`InternalCode`、`ScanTime`、`NgType`、`Materials` | 未确定：`TraycodeOutStation` / `NGCellOut` / `CellUnbinding` 等接口字段都不完全匹配 | 否 | 缺少明确的接口对应关系；缺少 `Tray_Code`、`Manufacture_Code`、`Location`、`NG_Source_Equip`、`Operator`、起止时间、参数/步骤等；PLC 回写结果由业务流程决定 |
| `PermissionRequestedMessage` | `UnitId`、`Account` | `LoginCheck` | 否 | 缺少操作员密码 `Password`，必须由登录界面或扫码/操作员输入提供，不能从 PLC 或消息伪造 |
| `ScanRequestedMessage` | `UnitId`、`DeviceId`、`ScanType` | 无（仅触发扫码，尚无条码） | 否 | 无条码，无法调用校验接口 |
| `ScanMatchedMessage` | `UnitId`、`DeviceId`、`ScanType`、`Barcode` | `RawMaterialFeedingCheck`、`WIPFeedingCheck`、`WIPInStationCheck`、`WIPRepeatabilitycheck`、`TraycodeCheck`、`TrayCodeFeedingCheck`、`BindingCellCheck`、`MaterialUniqueCheck` 等 | 否 | 缺少 `ScanType` 到具体接口的业务映射；缺少 `Manufacture_Code`、`Lot_No`、`Material_Code`、`Operator`、`Qty`、托盘/WIP 上下文等 |
| `ComponentInstallRequestedMessage` | `UnitId`、`ScanType`、`Barcode` | `MaterialUniqueCheck` 或工装校验类接口（未定义） | 否 | 缺少 `Material_Code`、`Manufacture_Code`、`Lot_No` 及接口选择 |
| `DeviceOrderMessage` | `UnitId`、`DeviceId`、`OrderId`、`TriggerId` | `DataRequestOperation`、`WorkOrdersInfoRequest`、`RequestWipNo` 等（未定义） | 否 | 缺少 `Wip_No`、`OP_Code`/`Param_Codes`、`Manufacture_Code`、`Operator`、`Generate_Qty`、`Feeding_WIP` 等，且需业务决定调用哪个接口 |
| `InboundBarcodeMessage` | `UnitId`、`Feedback`（含条码 `Data`） | `WIPInStationCheck`、`TraycodeInStation` 等（未定义） | 否 | 缺少接口选择、`Operator`、托盘/WIP 上下文 |
| 业务插件 → PLC 的结果消息 | `DeviceFeedbackMessage`、`AcquisitionResultMessage`、`ScanResultMessage`、`ComponentInstallResultMessage`、`MaterialResultMessage`、`PermissionResultMessage`、`ProcessParametersMessage`、`CellExitResultMessage` | 无直接 MES 接口 | - | MES 插件不订阅/不发布，由业务流程插件负责调用 MES 后回写 |

## 4. 需要上层业务提供的接口参数

所有上传类接口的公共头字段 `EquipPC_ID`、`EquipPC_Password`、`Equip_Code`、`Upload_Time` 取自 MES 配置和请求时间；下表只列业务字段。当前仅 `StateAndStopReasonUpload` 已由 PLC 消息触发，其余接口保留 `MesApiService` 调用能力。

| MES 接口 | 需要上层业务提供的字段 / 触发条件 |
| --- | --- |
| `Heartbeat` | `Is_Online`；由业务流程或定时器决定发送时机 |
| `StateAndStopReasonUpload` | `Status`、`Start_Time` 来自状态消息；停机时 `Reason_Code` 需上层提供 |
| `AlarmUpload` | `Alarm_List`：`Alarm_Value`（0/1）、`Alarm_Code`、`Start_Time`；当前无 PLC 报警消息 |
| `ProcessDataUpload` | `Param_List`：`Param_Code`、`Param_Value` |
| `ToolingUsageUpload` | `Start_Time`；`Tooling_List`：`Tooling_Location`、`Usage` |
| `File_PathUpload` | `Product_List`：`Wip_Code`、`Passed`、`File_Path`、`File_Name`、`Collect_Time` |
| `LoginCheck` | `Check_Time`、`User_Name`、`Password`（操作员输入） |
| `RawMaterialFeedingCheck` | `Feeding_Code`、`Check_Time`、`Manufacture_Code`、`Lot_No`、`Qty`、`Operator` |
| `WIPFeedingCheck` | `Feeding_Code`、`Check_Time`、`Manufacture_Code`、`Wip_No`、`Qty`、`Operator` |
| `WIPInStationCheck` | `Check_Time`、`Wip_List`（`WIP_NO`）、`Operator` |
| `TrayCodeFeedingCheck` | `Feeding_Code`、`Check_Time`、`Tray_Code` |
| `WIPRepeatabilitycheck` | `Check_Time`、`Wip_No` |
| `MaterialUniqueCheck` | `Check_Time`、`Manufacture_Code`、`Lot_No`、`Barcodes`（`Material_Code`、`Barcode`） |
| `DataRequestOperation` | `Request_Time`、`Wip_No`、`Param_List`（`OP_Code`、`Param_Codes`） |
| `RequestWipNo` | `Request_Time` |
| `GenerateWipNo` | `Request_Time`、`Manufacture_Code`、`Feeding_WIP`、`Generate_Qty`、`Operator` |
| `ResultDataUploadElectrode` | `Start_Time`、`End_Time`、`Manufacture_Code`、`Remark`、`Operator`、`Out_List`（`Out_Lot_No`、`Finish_Qty`、`Out_Tray_No`、`Batch_Code`、`In_Lot_No`、`In_Tray_No`、`NG_Detail`、`Param_List`） |
| `ResultDataUploadAssembly` | `Start_Time`、`End_Time`、`Manufacture_Code`、`Remark`、`Operator`、`Out_List`（`Out_Lot_No`、`Out_Tray_No`、`Batch_Code`、`In_Lot_No`、`In_Tray_No`、`Is_NG`、`NG_Code`、`Param_List`） |
| `StepResultDataUploadAssembly` | 同 `ResultDataUploadAssembly`，另需 `Step_List`（`Step_No`、`Step_Param_List`） |
| `SortResultDataUploadAssembly` | `Start_Time`、`End_Time`、`Manufacture_Code`、`Remark`、`Operator`、`Out_List`（`Out_Lot_No`、`Out_Tray_No`、`Gear`、`Is_NG`、`NG_Code`、`Remark`、`Param_List`） |
| `TraycodeCheck` | `Tray_Code` |
| `BindingCellCheck` | `Cell_Code` |
| `CellBinding` | `Tray_Code`、`Operation`、`Binding_Type`、`Rewok_Process`、`Binding_Detail`（`Cell_Code`、`Location`） |
| `TraycodeInStation` | `Tray_Code`、`Tray_In_Type`、`Station`、`Tray_In_Time`、`Operator` |
| `TraycodeOutStation` | `Start_Time`、`End_Time`、`Manufacture_Code`、`Remark`、`Operator`、`Tray_Code`、`Is_NG`、`NG_Code`、`Param_List`、`Step_List` |
| `NGCellOut` | `Tray_Code`、`Cell_Codes`（`Cell_Code`、`NG_Code`、`Location`、`NG_Source_Equip`） |
| `CellUnbinding` | `Tray_Code` |
| `WorkOrdersInfoRequest` | `Request_Time` |

## 5. 自检

在仓库根目录运行：

```powershell
dotnet run --project Tools/MesHttpSelfCheck/MesHttpSelfCheck.csproj
```

自检全部使用本地模拟 HTTP，不连接真实 MES。覆盖：

- 28 个接口的 URL、POST、请求 JSON、响应解析；
- 28 个接口的网络异常、HTTP 非 2xx、非法响应 JSON、MES 业务失败；
- 模拟消息验证：接收并调用 `StateAndStopReasonUpload`、慢 HTTP 不阻塞消息发布线程、顺序处理和单请求并发、停止时取消并拒绝新消息、异常隔离、相同 `MessageId` 去重；
- 配置文件保存/读取、密码不写日志、BaseUrl 带或不带 `/api`、旧配置缺少接口地址时回退默认值、自定义接口路径（如 `/api/Heartbeat` 改为 `/api/yyy/xxx`）；
- 插件部署清单加载、配置缺失/损坏提示、禁用配置不发请求、停止取消周期任务与释放订阅、MES 不可用时不影响其他插件。

### 接口地址配置

28 个 MES 接口的路径默认是 `/api/{接口名}`，可在配置界面的“接口地址配置”中逐个修改，也可在 `mes.json` 的 `Endpoints` 对象中修改；旧配置没有 `Endpoints` 字段时自动使用默认地址。接口地址为相对路径，只填写以 `/` 开头的路径部分（主机和端口仍由 `BaseUrl` 决定），保存时不允许为空或 `//` 开头。

## 6. 周期任务

周期任务由 MES 插件自身创建独立异步任务，使用 `CancellationToken`，不占用 WPF UI 线程和 PLC 通讯线程。每次请求完成后才等待下一个周期，同一接口不会重叠请求；单次失败只记录日志，下一个周期继续执行，不做无间隔快速重试。

| 接口 | 默认周期 | 配置项 | 数据来源 | 说明 |
| --- | --- | --- | --- | --- |
| `Heartbeat` | 10000 ms（10 秒） | `HeartbeatEnabled`、`HeartbeatIntervalMs` | MES 配置账号、设备编码；`Is_Online` 取 `MesService.IsConnected` | 任意 MES HTTP 响应到达视为连接正常；超时或网络异常视为离线 |
| `ProcessDataUpload` | 5000 ms（5 秒） | `ProcessDataUploadEnabled`、`ProcessDataUploadIntervalMs` | `ProcessDataSnapshotMessage` 缓存的最新 `Param_List` | 没有过程参数快照时跳过，不发送空数组或伪造参数 |

插件停止时取消周期任务并等待任务退出；配置中的启用开关和周期在下次调度时读取，保存配置后无需重启插件即可生效。

## 7. 事件触发消息

| 消息 / 触发 | 对应接口 | 调用规则 |
| --- | --- | --- |
| `EquipmentStateMessage` | `StateAndStopReasonUpload` | 仅状态变化时调用；同一 `UnitId` 相同 `State` 重复到达时跳过。状态上传失败时记录失败，不自动重复提交 |
| `AlarmStateMessage` | `AlarmUpload` | `AlarmValue` 为 1 表示发生、0 表示解除；同一 `UnitId` + `AlarmCode` 相同状态重复到达时跳过 |
| `FileUploadSucceededMessage` | `File_PathUpload` | 仅由文件 FTP 上传成功后的业务/文件服务发布；消息到达前不调用 |
| `ProcessDataSnapshotMessage` | 周期任务 `ProcessDataUpload` | 更新最新过程参数快照，不直接调用 HTTP |

新增 Contracts 消息：

- `AlarmStateMessage(Guid UnitId, string AlarmCode, int AlarmValue)`，主题 `plc/alarm-state/v1`。
- `ProcessDataSnapshotMessage(Guid UnitId, IReadOnlyList<ProcessDataParameterMessage> Parameters)` 及 `ProcessDataParameterMessage(string ParamCode, string ParamValue)`，主题 `plc/process-data-snapshot/v1`。
- `FileUploadSucceededMessage(string WipCode, int Passed, string FilePath, string FileName, DateTimeOffset CollectTime)`，主题 `files/upload-succeeded/v1`。

## 8. 28 个接口触发覆盖情况

| 序号 | 接口 | Excel 触发条件 | 数据来源 | 当前状态 | 缺失数据 / 未接通原因 |
| --- | --- | --- | --- | --- | --- |
| 1 | `Heartbeat` | 每台设备每 10 秒 | 设备配置、MES 连通状态 | 已接入周期任务 | - |
| 2 | `StateAndStopReasonUpload` | 设备状态变化时 | `EquipmentStateMessage`、MES 配置 | 已接入事件消息并过滤未变化状态 | 停机原因 `Reason_Code` |
| 3 | `AlarmUpload` | 报警发生或解除时 | `AlarmStateMessage`、MES 配置 | 已接入事件消息并过滤未变化报警 | PLC 尚无报警读取单元/发布方 |
| 4 | `ProcessDataUpload` | 每台设备每 5 秒 | `ProcessDataSnapshotMessage` | 已接入周期任务 | 实际过程参数采集发布方 |
| 5 | `ToolingUsageUpload` | 上位机软件每次开机时 | 工装位置、累计使用量 | 保留 API 调用能力，未自动调用 | `Start_Time`、`Tooling_Location`、`Usage` 数据来源和工装编码映射 |
| 6 | `File_PathUpload` | 文件 FTP 上传成功后 | `FileUploadSucceededMessage` | 已接入事件消息 | 实际 FTP 上传服务发布方 |
| 7 | `LoginCheck` | 操作员在上位机登录时 | 操作员输入 | 保留 API | `User_Name`、`Password`、登录界面触发 |
| 8 | `RawMaterialFeedingCheck` | 上位机界面原材料投料时 | 操作员、扫描枪、工单 | 保留 API | `Feeding_Code`、`Manufacture_Code`、`Lot_No`、`Qty`、`Operator`、投料界面 |
| 9 | `WIPFeedingCheck` | 上位机界面在制品投料时 | 操作员、扫描枪、工单 | 保留 API | `Feeding_Code`、`Wip_No`、`Qty`、`Operator`、投料界面 |
| 10 | `WIPInStationCheck` | 产品进站时 | 扫描枪、操作员、生产流程 | 保留 API | `Wip_List`、`Operator`、进站触发流程 |
| 11 | `TrayCodeFeedingCheck` | 上位机界面托盘投料时 | 扫描枪、操作员 | 保留 API | `Feeding_Code`、`Tray_Code`、投料界面 |
| 12 | `WIPRepeatabilitycheck` | 裸电芯胶带码/封装电芯码扫码重码时 | 扫描枪 | 保留 API | `Wip_No`、扫码类型与触发流程 |
| 13 | `MaterialUniqueCheck` | 上位机界面单体原材料投料时 | 扫描枪、操作员、工单 | 保留 API | `Manufacture_Code`、`Lot_No`、`Material_Code`、`Barcode`、投料界面 |
| 14 | `DataRequestOperation` | 产品进站时获取前道工序数据 | 扫描枪、工单、工序配置 | 保留 API | `Wip_No`、`Param_List`（`OP_Code`、`Param_Codes`）、进站流程 |
| 15 | `RequestWipNo` | 需要获取设备正在生产的在制品条码时 | 设备配置、业务流程 | 保留 API | 调用触发流程（当前无界面/业务触发） |
| 16 | `GenerateWipNo` | 电极段工序开始生产时 | 工单、操作员、生产流程 | 保留 API | `Manufacture_Code`、`Feeding_WIP`、`Generate_Qty`、`Operator`、开始生产触发 |
| 17 | `ResultDataUploadElectrode` | 产品出站时 | 生产流程、采集数据 | 保留 API | 原始数据到 `Out_List`/`NG_Detail`/`Param_List` 的字段映射及出站触发 |
| 18 | `ResultDataUploadAssembly` | 产品出站时 | 生产流程、采集数据 | 保留 API | 同上及 `Is_NG`、`NG_Code` 映射和出站触发 |
| 19 | `StepResultDataUploadAssembly` | 产品出站时 | 生产流程、工步数据 | 保留 API | 工步 `Step_List` 数据及出站触发 |
| 20 | `SortResultDataUploadAssembly` | 分选出站时 | 生产流程、分选数据 | 保留 API | `Gear`、`NG_Code`、`Param_List` 及分选出站触发 |
| 21 | `TraycodeCheck` | 物流线组盘前验证空托盘 | 扫描枪、托盘流程 | 保留 API | `Tray_Code`、组盘前扫描流程 |
| 22 | `BindingCellCheck` | 空托盘校验成功后扫描单个电芯时 | 扫描枪、托盘校验结果 | 保留 API | `Cell_Code`、组盘流程上下文 |
| 23 | `CellBinding` | 完成电芯组盘后 | 扫描枪、组盘流程、操作员 | 保留 API | `Tray_Code`、`Operation`、`Binding_Type`、`Rewok_Process`、`Binding_Detail`、组盘流程 |
| 24 | `TraycodeInStation` | 托盘进入静置/老化库前 | 扫描枪、库位、操作员 | 保留 API | `Tray_Code`、`Tray_In_Type`、`Station`、`Tray_In_Time`、`Operator`、入库流程 |
| 25 | `TraycodeOutStation` | 托盘出静置/老化库前 | 扫描枪、生产流程、操作员 | 保留 API | 起止时间、`Tray_Code`、`Is_NG`、`NG_Code`、参数/工步、出库流程 |
| 26 | `NGCellOut` | 单个托盘 NG 电芯全部剔除完成后 | 扫描枪、NG 记录 | 保留 API | `Tray_Code`、`Cell_Codes`（`NG_Code`、`Location`、`NG_Source_Equip`）、剔除流程 |
| 27 | `CellUnbinding` | 完成电芯拆盘后 | 扫描枪、组盘流程 | 保留 API | `Tray_Code`、拆盘流程 |
| 28 | `WorkOrdersInfoRequest` | 员工在上位机主动请求生产工单时 | 操作员、设备配置 | 保留 API | 工人界面/请求触发入口 |

## 9. 结果处理和一致性

- `MesApiResult` 区分：`HttpSucceeded`（收到 2xx HTTP 响应）、`IsSuccess`（MES `Return_Code=S`）、`IsBusinessFailure`/`IsPartialSuccess`（MES 业务校验失败或部分失败）、`IsTransportFailure`（HTTP 网络/非成功状态码/解析失败）、`IsTimeout`（请求超时）、`IsCanceled`（请求取消）。
- 校验类接口只有 `IsSuccess` 时才允许继续依赖校验结果的动作；业务失败、部分失败、超时、通讯失败和取消均不得继续。当前阶段未接入投料、进站、组盘等界面/流程，接入时必须按此判断，且不改变 PLC 原有握手和动作顺序。
- 状态、报警仅在值变化时提交；相同 `MessageId` 重复消息仍由已有去重缓存拦截。
- 事件请求失败记录日志，不盲目自动重试，避免在缺少 MES 幂等规则时因超时重复提交；周期任务仅在下一个周期重新执行，不做无间隔快速重试。

