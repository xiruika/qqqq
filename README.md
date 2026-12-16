# 数据采集系统（WPF + MVVM + 插件）

一个基于 **.NET 10 + WPF** 的插件化桌面应用示例，重点演示如何把功能拆成独立插件，并由宿主统一发现、加载、启停和显示。

> 当前仓库提供“插件宿主框架 + 计算器示例插件 + PLC 通讯插件”。
> 插件之间通过宿主中转的进程内消息总线交换数据，可以在此基础上继续开发存储、MES 适配等业务插件。

## 功能总览

| 功能 | 说明 |
|---|---|
| 插件发现 | 扫描宿主输出目录下的 `Plugins`，支持“每个插件一个子目录”和“扁平文件”两种布局 |
| 按需加载 | 启动时先只读取清单，再按保存的配置只加载已启用的插件 |
| 启用/禁用 | 左侧复选框控制，启用状态保存到 `%LocalAppData%\DataCollectionSystem\plugins.json` |
| 生命周期管理 | 统一执行 `InitializeAsync → StartAsync → StopAsync → DisposeAsync` |
| 程序集隔离 | 每个插件使用独立、可回收的 `AssemblyLoadContext`，禁用时尽力卸载 |
| 插件界面 | 实现 `IPluginViewProvider` 即可在窗口右侧显示自定义 WPF 界面 |
| 运行日志 | 宿主和插件日志统一显示在窗口底部，包含时间、插件 ID 和日志级别 |
| 插件间通信 | 宿主中转的进程内消息总线，通过 `IPluginContext.Runtime.Bus` 跨插件发布/订阅 `Contracts.Messages` |
| 数据目录 | 每个插件通过 `IPluginContext.DataDirectory` 获得独立可写目录 |
| 自动构建部署 | 新增插件项目后由构建自动发现，生成清单并复制到宿主输出目录 |
| 示例插件 | 计算器；PLC 通讯（ADS、Modbus、CY121 单元） |

---

## 1. 环境要求

- Windows 10/11；
- .NET 10 SDK；
- Visual Studio 2022（需支持 `.slnx`）或更新版本；也可以完全使用命令行；
- 推荐安装 Git，仓库已包含 `.gitignore`。

检查 SDK 是否安装：

```powershell
dotnet --version
```

---

## 2. 快速开始

在解决方案根目录执行：

```powershell
dotnet restore
dotnet build DataCollectionSystem.slnx
dotnet run --project DataCollectionSystem/DataCollectionSystem.csproj
```

如果使用 Visual Studio：

1. 打开 `DataCollectionSystem.slnx`；
2. 将 `DataCollectionSystem` 设为启动项目；
3. 按 `F5` 运行。

程序启动后：

| 区域 | 内容 |
|---|---|
| 顶部 | 程序标题、当前插件目录、状态文字（已发现/已启用/运行中数量） |
| 左侧 | 插件列表，显示名称、说明、作者版本、启用复选框、运行状态和错误信息 |
| 右侧 | 选中插件的界面；插件未启用、没有界面或出错时显示提示面板 |
| 底部 | “运行日志”区域，显示宿主和插件输出的日志 |

首次运行（配置文件不存在）会默认启用全部插件。

常用操作：

1. 勾选“启用”：加载并启动插件；
2. 取消勾选：停止并卸载插件，同时从配置中移除该插件 ID；
3. 选中插件：右侧显示它的界面（前提是插件提供了界面并且已启用）；
4. 关闭程序：停止并释放所有插件，但**不会改变**启用/禁用选择，下次启动继续恢复。

启用配置保存在：

```text
%LocalAppData%\DataCollectionSystem\plugins.json
```

如果想回到“第一次运行”的状态，删除这个文件即可：

```powershell
Remove-Item "$env:LOCALAPPDATA\DataCollectionSystem\plugins.json"
```

---

## 3. 目录结构

```text
DataCollectionSystem/
├─ DataCollectionSystem.slnx       解决方案文件（.slnx 格式）
├─ README.md                       本文件
├─ .gitignore                      Git 忽略规则
├─ Contracts/                      插件契约（宿主和插件共享）
│  ├─ Contracts.csproj
│  ├─ IPlugin.cs                   插件生命周期接口
│  ├─ IPluginContext.cs            插件运行上下文
│  ├─ IPluginLogger.cs             插件日志接口
│  ├─ IPluginManifest.cs           插件清单元数据接口
│  ├─ IPluginViewProvider.cs       可选：有界面的插件实现它
│  ├─ PluginManifestBase.cs        清单父类，自动绑定插件入口类型
│  ├─ Messaging/                   跨插件消息总线契约
│  │  ├─ IPluginBus.cs             发布/订阅、消息上下文和订阅选项
│  │  ├─ IPluginRuntime.cs         插件运行时能力入口
│  │  └─ BusTopicAttribute.cs      消息主题标记
│  └─ Messages/
│     └─ PlcMessages.cs             PLC 跨插件事件和命令消息
├─ Tools/
│  └─ PluginManifestGenerator/     构建时通过反射生成插件清单 json
│     ├─ PluginManifestGenerator.csproj
│     └─ Program.cs
├─ DataCollectionSystem/           宿主程序
│  ├─ DataCollectionSystem.csproj
│  ├─ App.xaml / App.xaml.cs       程序入口，组装插件管理器和主窗口
│  ├─ AssemblyInfo.cs              WPF 主题资源位置配置
│  ├─ Assets/qqq.ico               程序图标
│  ├─ Views/
│  │  ├─ MainWindow.xaml           主窗口布局
│  │  └─ MainWindow.xaml.cs        窗口生命周期、关闭清理、日志滚动
│  ├─ ViewModels/
│  │  ├─ MainWindowViewModel.cs    插件列表、选中项、状态栏、运行日志
│  │  └─ PluginItemViewModel.cs    单个插件列表项和启用命令
│  └─ PluginSystem/
│     ├─ PluginManager.cs          发现、加载、启用、禁用、保存配置
│     ├─ PluginBus.cs              消息总线、订阅会话、队列和自动退订
│     ├─ PluginDescriptor.cs       单个插件的运行时描述对象
│     ├─ PluginLoadContext.cs      每个插件独立的可卸载加载上下文
│     ├─ PluginContext.cs          IPluginContext 的宿主实现
│     ├─ PluginLogger.cs           插件日志格式化
│     ├─ PluginManifest.cs         清单 json 的读取和校验
│     ├─ PluginSettingsStore.cs    启用状态持久化
│     └─ PluginState.cs            插件生命周期状态枚举
└─ Plugins/                        插件源码和插件项目
   ├─ Directory.Build.props        所有插件共享的构建属性
   ├─ Directory.Build.targets      编译后生成清单并部署到宿主输出目录
   ├─ Calculator/                  示例：计算器插件
   │  ├─ Calculator.csproj
   │  ├─ CalculatorManifest.cs     插件清单类
   │  ├─ CalculatorPlugin.cs       插件入口（生命周期 + 界面提供者）
   │  ├─ ViewModels/CalculatorViewModel.cs
   │  └─ Views/
   │     ├─ CalculatorView.xaml
   │     └─ CalculatorView.xaml.cs
   └─ PLC/                         PLC 通讯插件
      ├─ PlcPlugin.cs              生命周期、总线接入、PLC 业务接口
      ├─ PlcManifest.cs            插件清单
      ├─ Configuration/           端口、单元和点位配置
      ├─ Communication/           PLC 客户端和通讯测试
      └─ Runtime/                 轮询、事件、CSV 和数据文件
```

> 插件运行时会创建 `data/` 数据目录，这类运行时数据不参与版本控制。

> Visual Studio 中的项目分组由 `.slnx` 里的 `<Folder>` 元素决定，而不是磁盘目录。
> 当前 Calculator 位于 `Plugins` 解决方案文件夹，PluginManifestGenerator 位于 `Tools` 解决方案文件夹。

编译后的宿主目录大致是：

```text
DataCollectionSystem/bin/Debug/net10.0-windows/
├─ DataCollectionSystem.exe
├─ DataCollectionSystem.dll
├─ Contracts.dll
├─ CommunityToolkit.Mvvm.dll
└─ Plugins/
   └─ Calculator/
      ├─ Calculator.dll
      ├─ Calculator.json          构建时自动生成的插件清单
      ├─ CommunityToolkit.Mvvm.dll
      └─ data/                    运行时自动创建
```

> 宿主运行时扫描的是**输出目录**下的 `Plugins`，不是源码目录 `Plugins/`。
> 因此修改源码后需要重新编译；直接把插件文件放进源码目录不会生效。

---

## 4. 整体架构

```text
App.xaml.cs
  ├─ PluginManager
  │    ├─ PluginSettingsStore
  │    ├─ PluginBus
  │    │    ├─ SubscriptionGroup<T> × N
  │    │    └─ PluginBusSession × N
  │    └─ PluginDescriptor × N
  │         ├─ PluginLoadContext
  │         ├─ PluginContext
  │         │    ├─ PluginLogger
  │         │    └─ Runtime → PluginBusSession
  │         └─ IPlugin 实例
  └─ MainWindowViewModel
       ├─ Plugins: PluginItemViewModel × N
       ├─ SelectedPlugin → 插件界面
       └─ LogText ← PluginManager.LogReceived
```

各项目的职责：

| 项目 | 职责 |
|---|---|
| `Contracts` | 定义宿主与插件都认识的接口和跨插件消息，不包含具体实现 |
| `DataCollectionSystem` | 宿主：界面、MVVM、插件管理、消息总线、日志、配置 |
| `Plugins/Calculator` | 示例插件：实现生命周期和自定义界面 |
| `Plugins/PLC` | PLC 通讯插件：采集、轮询、事件发布和结果回写 |
| `Tools/PluginManifestGenerator` | 构建工具：读取插件程序集并生成 `*.json` 清单 |

关键设计：

- 宿主不引用任何插件的具体类型，只通过 `Contracts` 中的接口通信；
- 插件项目不引用宿主项目，避免编译期耦合；
- 插件之间也不直接引用，统一通过宿主 `PluginBus` 发布/订阅 `Contracts.Messages`；
- `Contracts.dll` 由宿主统一提供，插件目录中即使带了也不会被加载；
- 插件清单是纯 json，宿主扫描清单时不会加载插件 dll；
- 真正加载哪些插件，由用户保存的启用状态决定。

---

## 5. 插件系统工作流程

### 5.1 启动流程

```text
App.OnStartup
  → 创建 PluginManager（内含 PluginBus）
  → 创建 MainWindowViewModel
  → 创建并显示 MainWindow

MainWindow.Loaded
  → MainWindowViewModel.InitializeAsync()
      1. PluginManager.DiscoverAsync()
         扫描插件目录，读取 json，创建 PluginDescriptor
      2. 为每个描述对象创建 PluginItemViewModel
      3. PluginManager.RestoreEnabledAsync()
         读取配置，对已启用插件执行 EnableAsync()
      4. 选中一个已启用插件，并创建它的界面
      5. 刷新顶部状态文字
```

这样设计的好处：

- 扫描阶段只读清单，某个插件损坏不会影响宿主启动；
- 未启用的插件不会加载 dll，也不会占用插件运行资源；
- 插件加载失败只会让对应插件进入异常状态，不影响其他插件。

### 5.2 插件发现

插件根目录默认是：

```text
宿主程序目录/Plugins
```

`PluginManager` 的构造函数也允许传入自定义 `pluginRoot`，便于测试或嵌入其他宿主。
宿主支持两种布局，构建系统默认使用子目录布局，扁平布局主要用于手工部署或兼容已有插件。

**子目录布局（推荐）**：

```text
Plugins/
└─ Calculator/
   ├─ Calculator.json
   └─ Calculator.dll
```

**扁平布局**：

```text
Plugins/
├─ Calculator.json
├─ Calculator.dll
├─ AnotherPlugin.json
└─ AnotherPlugin.dll
```

发现规则：

- 扫描 `Plugins` 根目录下的 `*.json`；
- 再扫描每个一级子目录下的 `*.json`；
- 跳过 `*.deps.json`，避免把依赖描述文件当成插件清单；
- 不会递归扫描更深层目录，也不会把 `data` 子目录中的 json 当成插件；
- 清单解析失败：记录日志并跳过该清单；
- 清单 ID 重复（忽略大小写）：先发现的插件生效，后续重复项跳过并记录日志；
- 清单存在但 `entryAssembly` 指向的 dll 不存在：标记为 `Invalid`，界面显示错误。

### 5.3 启用、禁用与状态保存

插件涉及四个容易混淆的概念：

| 名称 | 所在对象 | 含义 |
|---|---|---|
| `IsEnabled` | `PluginDescriptor` | 用户是否启用了插件，这个值会保存并在下次启动恢复 |
| `State` | `PluginDescriptor` | 插件当前的生命周期状态，例如加载中、运行中、异常 |
| `IsActive` | `PluginItemViewModel` | 插件当前是否在右侧显示，同一时间只有一个插件为 true |
| `IsRunning` | `PluginItemViewModel` | 底层状态是否为 `Running` |

启用规则：

- 配置文件不存在（第一次运行）：默认启用全部插件；
- 配置文件存在：只启用文件里记录的插件 ID；
- 配置文件存在但列表为空：全部插件保持禁用；
- 配置文件损坏：按“全部禁用”处理，避免意外启用插件；
- 保存配置失败：只影响下次启动是否记得，不影响当前运行。

配置文件内容示例：

```json
{
  "Enabled": [
    "com.example.calculator"
  ]
}
```

保存时会自动去重并按插件 ID 排序。

启用流程：

```text
勾选启用
  → 立即把 IsEnabled 设为 true 并保存
  → 创建插件数据目录
  → 创建 PluginBusSession
  → 创建独立 PluginLoadContext
  → 加载程序集，找到入口类型并创建实例
  → InitializeAsync
  → StartAsync
  → State = Running
```

> 启用状态会在加载前保存，因此插件启动失败后，下次启动仍会尝试加载它。
> 如果不想继续重试，取消勾选禁用即可。

同一插件的启用/禁用操作会排队执行，避免连续点击造成并发加载。

禁用流程：

```text
取消勾选
  → 立即把 IsEnabled 设为 false 并保存
  → 释放右侧界面
  → 调用 StopAsync
  → 释放 PluginBusSession（自动退订）
  → 调用 DisposeAsync
  → 卸载加载上下文
  → State = Disabled
```

关闭宿主时：

- 按插件加载的**倒序**依次停止和释放；
- 只停止/释放插件，不修改 `IsEnabled`；
- 因此下次启动仍能恢复上一次的启用/禁用选择。

主窗口关闭时，`MainWindow.OnClosing` 会先取消本次关闭，等待 ViewModel 异步释放完插件后再真正关闭窗口；
`App.xaml` 使用 `ShutdownMode="OnMainWindowClose"`。

### 5.4 加载隔离与卸载

每个插件启用时都会创建一个独立的 `PluginLoadContext`：

- 继承自 `AssemblyLoadContext`，`isCollectible: true`；
- 插件目录中的第三方 dll 优先从插件目录加载；
- 找不到时回退到默认加载上下文，例如 WPF 和 .NET 基础库；
- `Contracts` 和宿主程序集强制使用默认加载上下文，保证类型身份一致；
- 禁用时调用 `Unload()`，但程序集是否真正被回收由 GC 决定。

这就是为什么：

- 插件目录里不要带 `Contracts.dll`；
- 插件不要直接引用宿主项目；
- 插件之间不要直接互相引用；
- 插件之间需要交换数据时，使用 5.9 节的宿主消息总线和 `Contracts.Messages`。

卸载是“尽力而为”：WPF 控件、静态事件、后台线程等都可能阻止程序集回收。

### 5.5 生命周期与状态

`IPlugin` 定义四个阶段：

```text
InitializeAsync → StartAsync → StopAsync → DisposeAsync
```

| 方法 | 调用时机 | 适合做什么 |
|---|---|---|
| `InitializeAsync` | 插件加载后、创建实例后 | 保存上下文、读取配置、准备对象 |
| `StartAsync` | 初始化成功后 | 启动定时器、后台任务、数据监听 |
| `StopAsync` | 用户禁用或关闭宿主 | 停止任务、释放运行时资源 |
| `DisposeAsync` | 插件被卸载前 | 释放所有资源 |

状态流转：

```text
Discovered（枚举初始值）
   │ 发现完成
   ├─ dll 存在 ──► Disabled
   └─ dll 缺失 ──► Invalid

Disabled
   │ 勾选启用
   ▼
Loading ──失败──► Faulted
   │
   ▼
Loaded
   │
   ▼
Starting ──失败──► Faulted
   │
   ▼
Running
   │ 取消勾选
   ▼
Stopping ──► Stopped ──► Disabled

宿主关闭：Stopping ──► Stopped ──► Unloaded
```

界面中的状态文字：

| 状态 | 显示文字 |
|---|---|
| `Discovered` | 已发现 |
| `Disabled` | 已禁用 |
| `Loading` | 加载中 |
| `Loaded` | 已加载 |
| `Starting` | 启动中 |
| `Running` | 使用中 / 运行中（选中时为“使用中”） |
| `Stopping` | 停止中 |
| `Stopped` | 已停止 |
| `Unloaded` | 已卸载 |
| `Faulted` | 异常 |
| `Invalid` | 无效 |

> `PluginState` 还定义了 `Unloading`，当前实现释放完成后直接进入 `Unloaded`。

### 5.6 日志

插件通过 `IPluginContext.Logger` 写日志：

```csharp
context.Logger.Debug("调试信息");
context.Logger.Info("插件已启动");
context.Logger.Warn("数据目录不可写，但插件仍在运行");
context.Logger.Error("采集失败", exception);
```

宿主会把日志统一显示在窗口底部的“运行日志”区域：

- 宿主日志格式：`[时间] [宿主] 消息`；
- 插件日志格式：`[时间] [插件ID] [级别] 消息`；
- `Error` 传入异常时，会附带完整异常堆栈；
- 日志文本框只读，内容变化时自动滚动到最后一行；
- 日志超过 20 万字符时只保留最后 10 万字符，避免内存无限增长。

插件可以从后台线程写日志，ViewModel 会通过 WPF `Dispatcher` 切回 UI 线程。

### 5.7 数据目录

每个插件都会拿到独立的运行上下文，`IPluginContext` 提供：

| 属性 | 说明 |
|---|---|
| `PluginId` | 当前插件 ID，来自清单的 `id` |
| `PluginDirectory` | 插件所在目录，通常视为只读 |
| `DataDirectory` | 插件自己的可写数据目录 |
| `Logger` | 插件日志器 |
| `Runtime` | 跨插件运行时能力；当前通过 `Runtime.Bus` 提供消息总线 |

示例：

```csharp
public Task InitializeAsync(
    IPluginContext context,
    CancellationToken cancellationToken)
{
    var dataDirectory = context.DataDirectory;
    // 插件的配置、缓存、日志等文件写到这里
}
```

数据目录位置：

| 布局 | 插件位置 | 数据目录 |
|---|---|---|
| 子目录 | `Plugins/Calculator/Calculator.dll` | `Plugins/Calculator/data` |
| 扁平 | `Plugins/Calculator.dll` | `Plugins/Calculator/data` |

约定：

- `PluginDirectory` 通常视为只读，不要往插件根目录写业务文件；
- 插件运行时产生的文件写入 `DataDirectory`；
- 宿主的启用配置不属于插件数据，仍保存在 `%LocalAppData%\DataCollectionSystem\plugins.json`；
- 如果宿主安装在 `Program Files` 等只读目录，需要确保 `Plugins` 目录可写，或把程序部署到可写目录。

### 5.8 插件界面

没有界面的插件只需要实现 `IPlugin`；有界面的插件再实现 `IPluginViewProvider`：

```csharp
public sealed class MyPlugin : IPlugin, IPluginViewProvider
{
    public FrameworkElement CreateView()
    {
        return new MyView
        {
            DataContext = new MyViewModel()
        };
    }
}
```

界面规则：

- `CreateView()` 必须由宿主在 UI 线程调用，因为 WPF 控件只能在创建它的 UI 线程上操作；
- 界面第一次被选中时创建并缓存，之后直接复用；
- 禁用插件或关闭宿主时释放界面引用；
- 插件可以“已启用但没有界面”，此时它仍在后台运行，右侧显示“该插件没有界面”；
- 界面创建失败时，右侧显示“插件异常”和具体错误信息。

右侧提示面板的显示逻辑：

| 条件 | 标题 | 说明 |
|---|---|---|
| 没有插件 | 没有可用插件 | 请将插件放入 Plugins 目录后重启宿主 |
| 插件出错 | 插件异常 | 显示具体异常信息 |
| 插件未启用 | 插件未启用 | 勾选左侧“启用”后加载插件 |
| 已启用但没有界面 | 该插件没有界面 | 插件在后台运行 |
| 有界面但还没创建好 | 正在准备界面 | 请在左侧选择插件 |

### 5.9 插件间数据交换

插件之间不能直接引用彼此的程序集。每个插件运行在独立的可回收 `AssemblyLoadContext` 中，直接引用另一个插件的 DLL 会加载出第二份类型和静态状态，既访问不到宿主中的同一个插件实例，也会阻止程序集卸载。

当前系统采用**宿主中转的进程内消息总线**：

```text
┌────────────┐    Publish     ┌──────────────────────────┐    Dispatch    ┌────────────────┐
│  PLC 插件   │ ─────────────> │  宿主 PluginBus          │ ─────────────> │ 存储/MES/监控插件 │
│            │ <───────────── │  按消息类型路由、独立队列  │ <───────────── │                │
└────────────┘   Subscribe    └──────────────────────────┘   Publish      └────────────────┘
                                      │
                                      ├─ Contracts.Messages：跨插件消息契约
                                      ├─ PluginBusSession：每个插件独立订阅域
                                      └─ 自动退订 / 异常隔离 / 流量统计
```

#### 5.9.1 核心契约

| 类型 | 位置 | 作用 |
|---|---|---|
| `IPluginMessage` | `Contracts/Messaging/IPluginBus.cs` | 所有跨插件消息的公共接口，包含 `MessageId`、`OccurredAt` |
| `MessageContext` | 同上 | 投递上下文：主题、来源插件 ID、消息 ID、时间、关联 ID |
| `IPluginBus` | 同上 | `Subscribe`、`PublishAsync`、`TryPublish` |
| `IPluginSubscription` | 同上 | 订阅句柄，释放后不再收到消息 |
| `BusSubscriptionOptions` | 同上 | 订阅名称、队列容量、溢出策略 |
| `IPluginRuntime` | `Contracts/Messaging/IPluginRuntime.cs` | 插件运行时能力入口，当前提供 `Bus` |
| `PluginMessage` | `Contracts/Messages/PlcMessages.cs` | 消息基类，自动生成 `MessageId` 和 `OccurredAt` |
| `PluginBus` | `DataCollectionSystem/PluginSystem/PluginBus.cs` | 宿主总线实现：路由、队列、分发、指标 |
| `PluginBusSession` | 同上 | 单个插件的总线会话，负责跟踪和释放订阅 |

插件通过 `IPluginContext.Runtime.Bus` 获取总线：

```csharp
var bus = context.Runtime.Bus;
```

#### 5.9.2 发布和订阅

在 `InitializeAsync` 中订阅：

```csharp
using Contracts.Messaging;

private IPluginBus? _bus;
private readonly List<IPluginSubscription> _subscriptions = [];

public Task InitializeAsync(
    IPluginContext context,
    CancellationToken cancellationToken)
{
    _bus = context.Runtime.Bus;

    _subscriptions.Add(_bus.Subscribe<ProductionRecordMessage>(
        OnProductionRecordAsync));

    _subscriptions.Add(_bus.Subscribe<DeviceFeedbackMessage>(
        OnDeviceFeedbackAsync));

    return Task.CompletedTask;
}

private ValueTask OnProductionRecordAsync(
    ProductionRecordMessage message,
    MessageContext context,
    CancellationToken cancellationToken)
{
    // 订阅处理器在后台任务中执行，不要在这里直接操作 WPF 控件。
    _context?.Logger.Info(
        $"收到来自 {context.SourcePluginId} 的生产记录：{message.Kind}");

    return ValueTask.CompletedTask;
}
```

发布消息：

```csharp
// 实时路径：不阻塞发布者。没有订阅者或队列已满时返回 false。
var accepted = _bus!.TryPublish(new ProductionRecordMessage(
    machineNo,
    "Battery",
    values,
    saveData)
{
    OccurredAt = DateTimeOffset.UtcNow
});

// 需要等待消息进入订阅者队列时使用
await _bus.PublishAsync(
    new EquipmentStateMessage(unitId, state),
    cancellationToken: cancellationToken);
```

插件释放时应主动释放自己的订阅；宿主也会在插件清理时自动兜底退订：

```csharp
public async ValueTask DisposeAsync()
{
    foreach (var subscription in _subscriptions)
    {
        await subscription.DisposeAsync();
    }

    _subscriptions.Clear();
    _context = null;
}
```

#### 5.9.3 PLC 消息主题

PLC 插件已经把内部 `PlcEvent` 映射为 `Contracts.Messages` 消息。当前主题如下。

**PLC → 业务插件（事件）**

| 主题 | 消息 | 说明 |
|---|---|---|
| `plc/device-order/v1` | `DeviceOrderMessage` | 设备取数命令 |
| `plc/inbound-barcode/v1` | `InboundBarcodeMessage` | 进站条码验证 |
| `plc/scan-requested/v1` | `ScanRequestedMessage` | 请求扫码 |
| `plc/scan-matched/v1` | `ScanMatchedMessage` | 扫码匹配完成 |
| `plc/component-install-requested/v1` | `ComponentInstallRequestedMessage` | 零部件上机请求 |
| `plc/material-report/v1` | `MaterialReportMessage` | 上料、下料、寿命上报 |
| `plc/permission-requested/v1` | `PermissionRequestedMessage` | 权限校验请求 |
| `plc/equipment-state/v1` | `EquipmentStateMessage` | 设备状态 |
| `plc/production-record/v1` | `ProductionRecordMessage` | 完整生产数据 |
| `plc/cell-exit/v1` | `CellExitMessage` | 电芯出站数据 |

**业务插件 → PLC（命令/结果）**

| 主题 | 消息 | 对应 PLC 处理 |
|---|---|---|
| `plc/device-feedback/v1` | `DeviceFeedbackMessage` | 设备反馈、扫码反馈 |
| `plc/acquisition-result/v1` | `AcquisitionResultMessage` | 采集结果回写 |
| `plc/scan-result/v1` | `ScanResultMessage` | 扫码结果回写 |
| `plc/component-install-result/v1` | `ComponentInstallResultMessage` | 零部件上下机结果 |
| `plc/material-result/v1` | `MaterialResultMessage` | 物料结果 |
| `plc/permission-result/v1` | `PermissionResultMessage` | 权限校验结果 |
| `plc/process-parameters/v1` | `ProcessParametersMessage` | MES 工艺参数下发 |
| `plc/cell-exit-result/v1` | `CellExitResultMessage` | 电芯出站结果 |

业务插件只需要引用 `Contracts`，不需要引用 `Plugins/PLC`，也不需要知道 PLC 内部类型。例如存储插件可以只订阅 `ProductionRecordMessage`：

```csharp
_bus.Subscribe<ProductionRecordMessage>(async (message, context, cancellationToken) =>
{
    await _store.AppendAsync(message, cancellationToken);
});
```

#### 5.9.4 生命周期和自动退订

宿主为每个插件创建一个独立的 `PluginBusSession`。插件禁用的清理顺序是：

```text
StopAsync
  → PluginBusSession.DisposeAsync()   // 释放该插件的全部订阅
  → plugin.DisposeAsync()
  → PluginLoadContext.Unload()
```

这样可以保证：

- 插件停止后不会再有总线回调进入即将释放的对象；
- 总线不会继续持有插件的委托，避免阻止程序集回收；
- 即使插件忘记释放订阅，宿主也会兜底退订；
- 插件重新启用时会创建新的会话和订阅。

#### 5.9.5 线程、队列和异常

- `PublishAsync` / `TryPublish` **只负责入队**，不直接执行订阅者代码。
- 每个订阅者使用独立的有界 `Channel<T>` 和后台消费任务，慢消费者不会阻塞 PLC 轮询或其他插件。
- 可通过 `BusSubscriptionOptions` 设置容量和溢出策略：

```csharp
context.Runtime.Bus.Subscribe<ProductionRecordMessage>(
    OnProductionRecordAsync,
    new BusSubscriptionOptions
    {
        Name = "storage",
        Capacity = 2048,
        Overflow = BusOverflowPolicy.DropOldest
    });
```

- `DropOldest` / `DropNewest` 适合状态、遥测等允许丢失的事件；
- `Wait` 适合需要反压的工作项；`TryPublish` 在队列满时始终立即返回 `false`，不会阻塞 PLC 线程。
- 某个订阅者抛出异常只会记录到宿主日志，不会影响发布者或其他订阅者。
- 订阅处理器默认运行在后台任务中；如果必须更新 WPF 界面，请通过 `Dispatcher` 切回 UI 线程。
- 每个订阅者内部按入队顺序处理消息；多个发布者并发发布时，跨发布者的全局顺序不保证。

#### 5.9.6 可靠性边界

当前总线是**进程内、尽力而为**的投递机制：

- 没有持久化队列、Ack、重试和死信队列；
- 没有实现插件启动顺序控制，后启动的消费者可能错过更早的事件；
- 没有实现共享大文件存储，消息中不应放置图片、超大数组或二进制块；
- 生产数据仍应遵循“先写入本地文件或宿主存储，再发布通知”的原则；PLC 当前会先写本地 CSV，再发布总线消息；
- 关键业务可以用 `MessageId` 做消费端幂等去重；
- 如果将来需要跨进程或跨机器，可以保持 `IPluginBus` 契约不变，把宿主实现替换为命名管道、gRPC 或 MQTT 桥接。

#### 5.9.7 新增一种跨插件消息

1. 在 `Contracts/Messages` 中新增消息记录，继承 `PluginMessage`：

```csharp
[BusTopic("production/record/v1")]
public sealed record MyProductionMessage(
    string MachineNo,
    IReadOnlyList<string> Values) : PluginMessage;
```

2. 重新编译宿主和所有插件。`Contracts` 由宿主统一加载，不能把消息类型定义在某个插件程序集里。
3. 发布方调用 `TryPublish` 或 `PublishAsync`。
4. 订阅方调用 `Subscribe<T>`，并在自己的 `DisposeAsync` 中释放订阅。
5. 消息字段尽量使用不可变的基础类型和只读集合，不要放 WPF 控件、PLC 库对象或可变业务对象。
6. 主题名建议带版本，例如 `production/record/v1`，为后续兼容升级留出空间。

> 当前示例只接入了 PLC 与总线；存储、MES 适配等业务插件可以按照上面的契约继续实现。具体 MES 字段和存储格式需要根据现场协议补充。

---

## 6. 插件清单

插件清单 json 不放在源码目录里，也不需要手工维护，更不写在插件项目的 `csproj` 中。
每个插件在自己的代码里实现一个清单类，编译后由
`Tools/PluginManifestGenerator` 反射读取并序列化成 json。

### 6.1 清单类

`Plugins/Calculator/CalculatorManifest.cs`：

```csharp
using Contracts;

namespace Plugins.Calculator;

public sealed class CalculatorManifest : PluginManifestBase<CalculatorPlugin>
{
    public override string Id => "com.example.calculator";
    public override string Name => "计算器";
    public override string Description => "一个简单的加减乘除计算器插件。";
    public override string Author => "xiruika";
    public override string Version => "1.0.0";
}
```

`PluginManifestBase<TPlugin>` 会自动把 `EntryType` 设置为 `typeof(TPlugin)`，
所以清单类里不需要手写入口类型。

### 6.2 生成的 json

编译后会在宿主输出目录生成 `Calculator.json`：

```json
{
  "id": "com.example.calculator",
  "name": "计算器",
  "description": "一个简单的加减乘除计算器插件。",
  "author": "xiruika",
  "version": "1.0.0",
  "entryAssembly": "Calculator.dll",
  "entryType": "Plugins.Calculator.CalculatorPlugin"
}
```

字段说明：

| JSON 字段 | 来源 | 是否必填 | 说明 |
|---|---|---|---|
| `id` | `IPluginManifest.Id` | 是 | 插件唯一标识，建议使用反向域名；只能包含字母、数字、点、下划线和短横线 |
| `name` | `IPluginManifest.Name` | 是 | 显示名称，不能为空 |
| `description` | `IPluginManifest.Description` | 建议填写 | 显示在插件列表中 |
| `author` | `IPluginManifest.Author` | 建议填写 | 显示在插件列表中 |
| `version` | `IPluginManifest.Version` | 是 | 必须是可解析的版本号，例如 `1.0.0` |
| `entryAssembly` | 生成器自动填写 | 否 | 插件入口 dll 文件名；缺省时使用清单文件名 + `.dll` |
| `entryType` | `PluginManifestBase<TPlugin>.EntryType` | 否 | 入口类完整类型名；缺省时宿主自动查找唯一的 `IPlugin` 实现 |

### 6.3 清单校验规则

宿主读取 json 时：

- 属性名大小写不敏感；
- 允许注释和末尾多余逗号，方便调试；
- 强制校验 `id`、`name`、`version`；
- `entryAssembly` 必须是相对路径；
- `entryAssembly` 解析后的完整路径必须位于插件所在目录内，防止路径穿越。

生成清单时：

- 一个程序集只能有一个 `IPluginManifest` 实现，否则构建失败；
- 清单生成器会检查 `EntryType` 是否位于插件程序集内并实现 `IPlugin`。

异常处理：

- 清单解析失败：记录日志并跳过该清单；
- dll 缺失：插件标记为 `Invalid`；
- 加载或启动失败：插件进入 `Faulted`，并记录错误信息。

这些情况都不会让整个宿主崩溃。

---

## 7. 新建一个插件

新增插件有两种方式：

1. **复制示例插件**（推荐）：复制 `Plugins/Calculator`，改名并修改清单；
2. **从零创建**：新建项目、清单类和入口类。

无论使用哪种方式，一个能被宿主发现的插件至少包含：

| 组成 | 要求 |
|---|---|
| 插件项目 | 位于 `Plugins/<插件名>/<插件名>.csproj`，项目文件直接放在该目录下 |
| 清单类 | 实现 `IPluginManifest`，通常继承 `PluginManifestBase<TPlugin>` |
| 入口类 | 实现 `IPlugin`，并有公共无参构造函数 |
| 可选界面 | 实现 `IPluginViewProvider`，由宿主在 UI 线程调用 `CreateView()` |
| 构建产物 | `<AssemblyName>.dll` 和自动生成的 `<AssemblyName>.json` |

> 宿主扫描的是编译输出目录下的 `Plugins`，不是源码目录 `Plugins/`。新增或修改插件后必须重新编译，不能只把源码文件放进目录。

### 7.1 推荐流程：复制 Calculator

#### 第 1 步：复制插件目录

```text
Plugins/Calculator  →  Plugins/MyPlugin
```

复制后如果目录中存在 `bin/`、`obj/`，先删除，避免旧的程序集名、清单和中间文件干扰。

#### 第 2 步：重命名项目文件并修改项目属性

```text
Plugins/MyPlugin/Calculator.csproj  →  Plugins/MyPlugin/MyPlugin.csproj
```

打开新的 `.csproj`，至少修改：

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <!-- 生成 MyPlugin.dll 和 MyPlugin.json -->
    <AssemblyName>MyPlugin</AssemblyName>

    <!-- 建议改成与插件目录一致 -->
    <RootNamespace>Plugins.MyPlugin</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <!-- 只有使用 MVVM 时才需要；不用可以删除 -->
    <PackageReference Include="CommunityToolkit.Mvvm" Version="8.4.2" />
  </ItemGroup>

</Project>
```

不要重复添加以下内容，它们已经由 `Plugins/Directory.Build.props` 统一提供：

- `TargetFramework`、`UseWPF`、`Nullable`、`ImplicitUsings`；
- `Contracts` 项目引用；
- `PluginManifestGenerator` 项目引用；
- 插件部署目录和依赖复制设置。

也不要引用宿主项目 `DataCollectionSystem.csproj`，不要直接引用其他插件项目。

#### 第 3 步：重命名命名空间和类型

至少同步修改：

- `CalculatorManifest.cs` → `MyPluginManifest.cs`；
- `CalculatorPlugin.cs` → `MyPlugin.cs`；
- `namespace Plugins.Calculator` → `namespace Plugins.MyPlugin`；
- `CalculatorPlugin` → `MyPlugin`；
- `CalculatorManifest` → `MyPluginManifest`；
- XAML 中的 `x:Class`、后台代码的命名空间和类名；
- ViewModel、View 等文件的命名空间和类名。

建议把旧名字彻底改干净。只改文件名而保留旧命名空间，容易与示例插件混淆，也可能出现类型名重复。

#### 第 4 步：修改清单类

```csharp
using Contracts;

namespace Plugins.MyPlugin;

public sealed class MyPluginManifest : PluginManifestBase<MyPlugin>
{
    public override string Id => "com.example.myplugin";
    public override string Name => "我的插件";
    public override string Description => "我的第一个插件。";
    public override string Author => "你的名字";
    public override string Version => "1.0.0";
}
```

要点：

- `PluginManifestBase<MyPlugin>` 的泛型参数必须指向真正的入口类；
- `Id` 必须全局唯一（忽略大小写），只能包含字母、数字、点、下划线和短横线；
- `Name` 不能为空；
- `Version` 必须能被 `System.Version.TryParse` 解析，例如 `1.0.0`；不要写 `1.0.0-beta`；
- `Description`、`Author` 建议填写，会显示在插件列表中；
- 一个插件程序集只能有一个 `IPluginManifest` 实现；
- 清单类必须是 `public`、非抽象，并有公共无参构造函数。

#### 第 5 步：修改入口类

```csharp
using Contracts;

namespace Plugins.MyPlugin;

public sealed class MyPlugin : IPlugin
{
    private IPluginContext? _context;

    public Task InitializeAsync(
        IPluginContext context,
        CancellationToken cancellationToken)
    {
        _context = context;
        context.Logger.Info("我的插件初始化完成。");
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _context?.Logger.Info("我的插件已启动。");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _context?.Logger.Info("我的插件已停止。");
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _context = null;
        return ValueTask.CompletedTask;
    }
}
```

如果插件需要界面，再实现可选接口：

```csharp
using System.Windows;
using Contracts;

namespace Plugins.MyPlugin;

public sealed class MyPlugin : IPlugin, IPluginViewProvider
{
    // 生命周期方法同上……

    public FrameworkElement CreateView()
    {
        return new Views.MyView
        {
            DataContext = new ViewModels.MyViewModel()
        };
    }
}
```

注意：

- `CreateView()` 由宿主在 UI 线程调用，WPF 控件只能在 UI 线程创建；
- 返回的 `FrameworkElement` 不能为 `null`；
- 没有界面的后台插件不要实现 `IPluginViewProvider`。

#### 第 6 步：可选，把项目加入解决方案

修改 `DataCollectionSystem.slnx`，在 `/Plugins/` 文件夹下增加：

```xml
<Folder Name="/Plugins/">
  <Project Path="Plugins/Calculator/Calculator.csproj" />
  <Project Path="Plugins/MyPlugin/MyPlugin.csproj" />
</Folder>
```

这一步不是必须的。宿主项目通过下面的通配引用会自动发现并构建 `Plugins/<插件名>/*.csproj`：

```xml
<ProjectReference Include="..\Plugins\*\*.csproj"
                  ReferenceOutputAssembly="false"
                  Private="false" />
```

加入 `.slnx` 主要是方便在 Visual Studio 解决方案资源管理器中直接看到、编译和调试。

#### 第 7 步：编译

```powershell
dotnet build DataCollectionSystem.slnx
```

也可以只编译宿主（会连带构建插件）：

```powershell
dotnet build DataCollectionSystem/DataCollectionSystem.csproj
```

编译完成后检查宿主输出目录：

```text
DataCollectionSystem/bin/Debug/net10.0-windows/Plugins/MyPlugin/
├─ MyPlugin.dll
├─ MyPlugin.json
└─ <第三方依赖>.dll
```

如果输出目录没有 `MyPlugin.json`，说明清单生成或部署没有成功，先查看构建日志中的 `DeployPluginToHost` 和 `PluginManifestGenerator` 输出。

#### 第 8 步：启动并启用

1. 启动宿主 `DataCollectionSystem.exe`；
2. 左侧插件列表应该出现“我的插件”；
3. 勾选“启用”；
4. 如果实现了 `IPluginViewProvider`，右侧会显示插件界面；
5. 查看底部“运行日志”，确认初始化和启动成功。

首次运行且没有配置文件时，宿主会默认启用所有插件。之后启用状态保存在：

```text
%LocalAppData%\DataCollectionSystem\plugins.json
```

如果修改了插件 `Id`，旧的启用记录不会自动匹配新 ID，可能需要重新勾选启用。

#### 第 9 步：确认数据目录

插件通过 `IPluginContext.DataDirectory` 获取可写目录：

- 子目录布局：`Plugins/<插件目录>/data`；
- 扁平布局：`Plugins/<程序集名>/data`。

宿主会在调用 `InitializeAsync` 前创建该目录。插件的配置、缓存、日志、采集结果等应写到这里，不要写插件安装目录。

### 7.2 从零创建

如果不想复制示例插件，可以按下面的最小结构创建：

```text
Plugins/MyPlugin/
├─ MyPlugin.csproj
├─ MyPluginManifest.cs
└─ MyPlugin.cs
```

#### 7.2.1 项目文件

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <AssemblyName>MyPlugin</AssemblyName>
    <RootNamespace>Plugins.MyPlugin</RootNamespace>
  </PropertyGroup>

</Project>
```

这个项目文件已经足够，因为 `Plugins/Directory.Build.props` 会自动补充：

- `net10.0-windows`、WPF、可空引用、隐式 using；
- `Contracts` 引用；
- 清单生成器引用；
- 第三方依赖复制和部署设置。

如果插件使用 MVVM，再添加：

```xml
<ItemGroup>
  <PackageReference Include="CommunityToolkit.Mvvm" Version="8.4.2" />
</ItemGroup>
```

#### 7.2.2 清单类

与 7.1 第 4 步相同。

#### 7.2.3 入口类

与 7.1 第 5 步相同。

#### 7.2.4 可选界面

如果插件需要界面，建议把 View 和 ViewModel 放到子目录：

```text
Plugins/MyPlugin/
├─ Views/MyView.xaml
├─ Views/MyView.xaml.cs
├─ ViewModels/MyViewModel.cs
├─ MyPlugin.csproj
├─ MyPluginManifest.cs
└─ MyPlugin.cs
```

入口类实现 `IPluginViewProvider.CreateView()`，在 UI 线程返回一个 `UserControl` 或 `FrameworkElement`。

### 7.3 清单字段与校验

宿主读取的 JSON 由 `PluginManifestGenerator` 自动生成，通常不需要手写：

```json
{
  "id": "com.example.myplugin",
  "name": "我的插件",
  "description": "我的第一个插件。",
  "author": "你的名字",
  "version": "1.0.0",
  "entryAssembly": "MyPlugin.dll",
  "entryType": "Plugins.MyPlugin.MyPlugin"
}
```

| 字段 | 来源 | 必填 | 校验规则 |
|---|---|---|---|
| `id` | `IPluginManifest.Id` | 是 | 非空；只能包含字母、数字、点、下划线和短横线；全局唯一（忽略大小写） |
| `name` | `IPluginManifest.Name` | 是 | 非空 |
| `description` | `IPluginManifest.Description` | 建议 | 显示在插件列表 |
| `author` | `IPluginManifest.Author` | 建议 | 显示在插件列表 |
| `version` | `IPluginManifest.Version` | 是 | 必须能被 `System.Version.TryParse` 解析 |
| `entryAssembly` | 生成器 | 否 | 相对路径；解析后必须位于插件目录内 |
| `entryType` | `PluginManifestBase<TPlugin>.EntryType` | 否 | 完整类型名；必须在插件程序集内并实现 `IPlugin` |

补充说明：

- `entryAssembly` 和 `entryType` 由构建自动填写，不要手动修改生成的 JSON；
- 如果手写清单并省略 `entryType`，宿主会扫描程序集，要求恰好有一个非抽象 `IPlugin` 实现；
- 如果程序集中有多个 `IPlugin` 实现，必须通过 `entryType` 指定入口；
- 修改命名空间或类名后，必须重新编译生成新的 `entryType`，否则运行时会找不到入口类型；
- 清单 JSON 默认生成到宿主输出目录，源码目录中不会生成；
- 清单 `id` 重复时，先被扫描到的插件生效，后续重复项会被跳过并记录日志。

### 7.4 生命周期和线程注意事项

宿主调用顺序：

```text
InitializeAsync → StartAsync → StopAsync → DisposeAsync
```

| 方法 | 建议做什么 |
|---|---|
| `InitializeAsync` | 保存 `IPluginContext`、读取配置、准备对象；不要创建 WPF 控件 |
| `StartAsync` | 启动定时器、后台任务、数据监听 |
| `StopAsync` | 停止并等待后台任务、取消定时器、退订事件；建议可重复调用 |
| `DisposeAsync` | 释放所有资源、置空引用 |

注意：

- `InitializeAsync`、`StartAsync` 抛异常时，插件会进入 `Faulted`，宿主会记录日志并清理；
- `StopAsync` 和 `DisposeAsync` 应尽量幂等，避免重复停用或关闭时出错；
- 不要在 UI 线程执行长时间同步阻塞操作，否则主界面会卡住；耗时工作放到后台任务；
- 后台任务必须响应 `CancellationToken`，并在 `StopAsync`/`DisposeAsync` 中等待结束；
- 如果使用 `DispatcherTimer`、`System.Threading.Timer`、静态事件、`Task.Run` 循环，记得停止和退订，否则插件程序集可能无法卸载；
- 跨插件消息类型必须定义在 `Contracts` 程序集，不能在插件程序集里自定义后通过总线发送；
- 总线订阅建议在 `InitializeAsync`/`StartAsync` 建立，并在 `DisposeAsync` 释放；宿主也会在插件清理时统一退订；
- 总线处理器在后台任务中执行，更新 WPF 界面前必须使用 `Dispatcher`；
- WPF 控件只能在 UI 线程创建和访问；后台线程更新界面时要使用 `Dispatcher`；
- 有界面的插件，`CreateView()` 可能在插件首次被选中时才调用，不要假定 `InitializeAsync` 时界面已经创建；
- `CreateView()` 抛异常或返回 `null` 时，宿主会把错误显示在插件列表或右侧提示面板；
- 不要依赖 `Environment.CurrentDirectory` 定位插件文件；插件安装目录用 `IPluginContext.PluginDirectory`，可写数据用 `DataDirectory`；
- 插件日志使用 `context.Logger.Debug/Info/Warn/Error`，不要依赖 `Console.WriteLine`；
- `Error` 传入异常对象时，日志中会附带完整堆栈；
- `context.Logger` 的日志由宿主统一显示在界面；宿主还会通过 `CsvLogWriter` 写入输出目录下的 `日志/yyyy-MM-dd.csv`。

### 7.5 构建、部署和运行机制

`Plugins/Directory.Build.props` 会为所有插件统一设置：

- `net10.0-windows`、`UseWPF`、`Nullable`、`ImplicitUsings`；
- `Contracts` 项目引用（`Private=false`，不复制 `Contracts.dll`）；
- `PluginManifestGenerator` 项目引用；
- `CopyLocalLockFileAssemblies=true`；
- 部署目录：

```text
DataCollectionSystem/bin/$(Configuration)/net10.0-windows/Plugins/$(ProjectName)
```

`Plugins/Directory.Build.targets` 在插件编译完成后执行：

1. 调用 `PluginManifestGenerator`；
2. 生成 `<AssemblyName>.json`；
3. 把插件输出目录中的 `*.dll` 复制到部署目录；
4. 排除 `Contracts.dll` 和 `DataCollectionSystem.dll`。

因此：

- 插件项目文件必须直接位于 `Plugins/<插件名>/` 下，不能放得更深；
- 部署目录的文件夹名来自项目名，清单和 DLL 文件名来自 `AssemblyName`；建议三者保持一致，减少排查成本；
- 新增插件后不需要修改宿主 `.csproj`；
- 如果插件需要额外的配置文件、模板、图片、原生子目录等非 `*.dll` 内容，构建目标不会自动复制，需要手动复制或扩展 `Directory.Build.targets`；
- 重新编译前先关闭正在运行的宿主，否则 Windows 可能锁定插件 DLL，导致复制失败；
- Debug 和 Release 的输出目录不同，运行哪个配置的宿主，就要确保对应配置下部署了插件；
- 源码目录 `Plugins/` 不是宿主运行时扫描的目录，必须编译部署到 `bin/<Configuration>/net10.0-windows/Plugins`；
- 宿主只扫描 `Plugins` 根目录和一级子目录，手工扁平部署时要把 json 和 dll 放在同一目录；
- 不要把 `Contracts.dll` 手动复制到插件目录；
- 插件运行在宿主进程内，是受信任代码，没有安全沙箱，不要加载不可信插件。

发布时：

- `dotnet publish` 默认不会自动把 `Plugins` 复制到发布目录，需要手动复制或扩展发布目标；
- 发布目录中的 `Plugins` 必须对运行用户可写，否则插件无法创建 `data` 目录。

### 7.6 新增插件检查清单

新增插件后按下面顺序检查：

1. 项目文件是否位于 `Plugins/<插件名>/<插件名>.csproj`；
2. 是否只有一个 `public`、非抽象的 `IPluginManifest` 实现；
3. 清单类是否有公共无参构造函数，`Id`、`Name`、`Version` 是否合法；
4. 入口类是否实现 `IPlugin`，是否有公共无参构造函数；
5. `PluginManifestBase<TPlugin>` 的泛型参数是否指向入口类；
6. 是否意外引用了宿主项目或其他插件；
7. 是否重新编译，并在输出目录看到 `<AssemblyName>.dll` 和 `<AssemblyName>.json`；
8. 宿主输出目录中的 `Plugins` 是否与当前 Debug/Release 配置一致；
9. 如果插件有界面，是否实现 `IPluginViewProvider`，`CreateView()` 是否在 UI 线程返回非空控件；
10. 禁用/关闭时是否停止后台任务、取消定时器、退订事件；
11. 如果插件参与跨插件通信，消息类型是否定义在 `Contracts`，订阅是否在插件释放前退订。

### 7.7 常见问题

| 现象 | 优先检查 |
|---|---|
| 插件列表中没有插件 | 是否编译；输出目录是否有 json；`id`、`name`、`version` 是否合法；是否只有一个清单实现 |
| 显示“找不到插件程序集” | `entryAssembly` 是否指向插件目录内真实存在的 dll；dll 是否复制成功 |
| 显示“异常” | 查看底部运行日志；检查构造函数、`InitializeAsync`、`StartAsync` 是否抛异常；第三方依赖是否缺失 |
| 勾选“启用”没有反应 | 插件是否处于 `Invalid` 或 `Faulted`；查看错误信息和运行日志 |
| 右侧没有界面 | 是否实现 `IPluginViewProvider`；插件是否已启用并选中；`CreateView()` 是否抛异常 |
| 修改代码后行为没变 | 是否重新编译；是否关闭旧宿主；输出目录是否还残留旧 dll/json |
| 插件程序集无法卸载 | 是否有静态事件、后台线程、定时器、WPF 控件未释放；总线订阅是否残留 |
| 插件收不到跨插件消息 | 消息类型是否在 `Contracts`；订阅是否建立；`TryPublish` 是否返回 false；消费者是否启动过晚 |

更完整的排查见第 11 节“常见问题”。

---

## 8. 示例插件：计算器

计算器插件用于演示“既有生命周期、又有界面”的完整插件写法。

功能：

- 输入左操作数和右操作数；
- 支持加、减、乘、除；
- 输入非法时显示“请输入有效数字。”；
- 除数为 0 时显示“除数不能为 0。”；
- 计算结果使用不受系统区域设置影响的小数点格式；
- 初始化时在日志中输出自己的数据目录。

代码结构：

| 文件 | 作用 |
|---|---|
| `CalculatorManifest.cs` | 插件清单 |
| `CalculatorPlugin.cs` | 生命周期入口，提供界面 |
| `ViewModels/CalculatorViewModel.cs` | 计算逻辑和命令 |
| `Views/CalculatorView.xaml` | 计算器界面布局 |

使用方法：

1. 启动宿主；
2. 在左侧选中“计算器”；
3. 输入两个数字，点击 `+`、`-`、`×`、`÷`；
4. 在右侧查看结果或错误提示。

---

## 9. 构建与部署

### 9.1 宿主的插件项目发现

`DataCollectionSystem.csproj` 中有一项通配引用：

```xml
<ProjectReference Include="..\Plugins\*\*.csproj"
                  ReferenceOutputAssembly="false"
                  Private="false" />
```

含义：

- 自动发现 `Plugins/<插件名>/*.csproj`；
- 只保证插件先构建并部署，不把插件类型编译进宿主；
- 新增插件项目后重新编译宿主即可，不需要修改宿主项目文件。

### 9.2 插件共享构建属性

`Plugins/Directory.Build.props` 为所有插件统一提供：

- `net10.0-windows`、WPF、可空引用等基础设置；
- 对 `Contracts` 的项目引用，并设置 `Private=false`，避免复制 `Contracts.dll`；
- 对 `Tools/PluginManifestGenerator` 的项目引用，保证生成器先构建；
- `CopyLocalLockFileAssemblies=true`，把第三方依赖复制到插件输出目录；
- 插件部署目录：

```text
DataCollectionSystem/bin/$(Configuration)/net10.0-windows/Plugins/$(ProjectName)
```

### 9.3 插件部署目标

`Plugins/Directory.Build.targets` 在每个插件编译完成后执行：

1. 调用 `PluginManifestGenerator`，读取插件程序集；
2. 在宿主输出目录生成 `<AssemblyName>.json`；
3. 把插件输出目录中的 `*.dll` 复制到部署目录；
4. 排除 `Contracts.dll` 和 `DataCollectionSystem.dll`。

> 该目标只复制 `*.dll`。如果插件还需要配置文件、模板、图片或原生子目录等非 DLL 内容，需要手动复制，或扩展 `Plugins/Directory.Build.targets`。

最终生成：

```text
DataCollectionSystem/bin/Debug/net10.0-windows/Plugins/Calculator/
├─ Calculator.dll
├─ Calculator.json
└─ CommunityToolkit.Mvvm.dll
```

### 9.4 清单生成器

`PluginManifestGenerator` 是一个构建时控制台工具：

```text
PluginManifestGenerator <插件程序集路径> <输出 json 路径>
```

工作流程：

1. 加载插件程序集；
2. 查找唯一的 `IPluginManifest` 实现；
3. 创建清单实例；
4. 检查 `EntryType` 位于插件程序集内并实现 `IPlugin`；
5. 序列化为 UTF-8 json，写入宿主输出目录。

插件项目只包含代码和项目文件，源码目录中不会生成清单 json。

### 9.5 构建顺序

```text
dotnet build DataCollectionSystem.slnx
  ├─ Contracts
  ├─ PluginManifestGenerator
  ├─ Plugins/Calculator
  │    └─ 编译后：生成 Calculator.json，复制 dll 到宿主输出目录
  ├─ Plugins/PLC
  │    └─ 编译后：生成 DataCollectionSystem.PlcPlugin.json，复制 dll 到宿主输出目录
  └─ DataCollectionSystem（通过项目引用保证插件先构建）
```

### 9.6 发布说明

当前构建只把插件部署到 `bin/<Configuration>/net10.0-windows/Plugins`。
如果执行 `dotnet publish`，发布目录中的 `Plugins` 需要额外处理：

- 可以把构建输出中的 `Plugins` 目录一起复制到发布目录；
- 也可以扩展 `Directory.Build.targets`，在发布流程中增加复制步骤。

发布时请确保 `Plugins` 目录对运行用户可写，否则插件无法创建自己的 `data` 目录。

---

## 10. 代码阅读顺序

如果你是第一次阅读这个项目，建议按下面顺序看：

1. `Contracts/IPlugin.cs`
   - 先理解插件必须实现什么。
2. `DataCollectionSystem/PluginSystem/PluginManager.cs`
   - 理解发现、启用、禁用、保存配置的完整流程。
3. `DataCollectionSystem/PluginSystem/PluginManifest.cs`
   - 理解插件清单如何读取和校验。
4. `DataCollectionSystem/PluginSystem/PluginDescriptor.cs`
   - 理解一个插件在运行时有哪些状态和数据。
5. `DataCollectionSystem/PluginSystem/PluginLoadContext.cs`
   - 理解程序集隔离和卸载。
6. `DataCollectionSystem/PluginSystem/PluginContext.cs` 和 `PluginLogger.cs`
   - 理解插件如何拿到数据目录和写日志。
7. `DataCollectionSystem/PluginSystem/PluginSettingsStore.cs`
   - 理解启用状态如何持久化。
8. `DataCollectionSystem/ViewModels/MainWindowViewModel.cs`
   - 理解界面如何组织插件列表、选中项和日志。
9. `DataCollectionSystem/ViewModels/PluginItemViewModel.cs`
   - 理解复选框如何触发启用/禁用。
10. `DataCollectionSystem/Views/MainWindow.xaml`
    - 看界面布局和绑定。
11. `Plugins/Calculator/`
    - 看一个真实插件如何实现生命周期和界面。
12. `Plugins/Directory.Build.props`、`Directory.Build.targets` 和 `Tools/PluginManifestGenerator`
    - 看构建时如何自动生成清单并部署插件。

如果重点阅读插件间通信，建议按下面的补充顺序：

1. `Contracts/Messaging/IPluginBus.cs`、`IPluginRuntime.cs`：理解发布/订阅契约；
2. `DataCollectionSystem/PluginSystem/PluginBus.cs`：理解宿主队列、分发和自动退订；
3. `Contracts/Messages/PlcMessages.cs`：查看 PLC 事件和命令消息；
4. `Plugins/PLC/PlcPlugin.cs`：查看 PLC 如何发布事件、订阅反馈；
5. `DataCollectionSystem/PluginSystem/PluginManager.cs`：查看 `PluginBusSession` 的创建和释放时机。

---

## 11. 常见问题

### 11.1 插件列表里没有我的插件

检查：

- 宿主运行时扫描的是输出目录，不是源码目录：
  `DataCollectionSystem/bin/<Configuration>/net10.0-windows/Plugins`；
- 输出目录中是否存在 `Plugins/<项目名>/<AssemblyName>.json`；
- 插件项目是否重新编译过，清单是在编译时生成的；
- 插件项目中是否有且只有一个 `IPluginManifest` 实现；
- 清单类的 `Id`、`Name`、`Version` 是否填写正确；
- `PluginManifestBase<TPlugin>` 的泛型参数是否指向正确的插件入口类；
- 如果是扁平布局，清单和 dll 是否都放在 `Plugins` 根目录。

### 11.2 插件显示“找不到插件程序集”

说明 json 找到了，但 `entryAssembly` 指向的 dll 不存在。

检查：

```text
Plugins/<项目名>/<AssemblyName>.dll
```

同时确认：

- `entryAssembly` 是相对路径；
- `entryAssembly` 没有指向插件目录之外；
- 插件项目是否成功编译并部署。

### 11.3 插件显示“异常”

打开底部的“运行日志”，查看具体异常。

常见原因：

- 插件构造函数抛异常；
- `InitializeAsync` 或 `StartAsync` 抛异常；
- 插件依赖的第三方 dll 没有复制到插件目录；
- `entryType` 写错；
- 清单中的 `entryAssembly` 与实际 dll 文件名不一致。

### 11.4 勾选“启用”没有反应

可能原因：

- 插件状态是 `Invalid`，说明清单或 dll 有问题；
- 插件加载失败，查看错误信息和运行日志；
- 插件没有实现 `IPluginViewProvider`，所以没有界面，但它可能已经在后台运行；
- 插件启动失败后仍处于启用状态，可以查看日志中的异常。

### 11.5 重启后启用状态没有恢复

检查：

- `%LocalAppData%\DataCollectionSystem\plugins.json` 是否存在；
- 文件内容中是否有插件 ID；
- 当前用户是否有权限写入 `%LocalAppData%`；
- 配置文件是否损坏：损坏时会按“全部禁用”处理。

如果想恢复成“第一次运行”的状态，删除这个配置文件即可：

```powershell
Remove-Item "$env:LOCALAPPDATA\DataCollectionSystem\plugins.json"
```

下次启动会默认启用全部插件。

### 11.6 想默认禁用所有插件

当前逻辑是：第一次运行没有配置文件时，默认启用全部插件。
如果希望第一次运行默认全部禁用，可以修改
`PluginManager.RestoreEnabledAsync()` 中 `firstRun` 的处理逻辑，
让 `firstRun` 时也返回“未启用”。

### 11.7 新增插件没有部署

检查：

- 插件项目是否位于 `Plugins/<插件名>/<插件名>.csproj`；
- 是否重新编译了宿主或插件项目；
- 构建输出中是否有“插件 xxx 已部署到 xxx”的消息；
- `Plugins/Directory.Build.targets` 是否存在并被正确导入；
- 清单生成器是否构建成功。

### 11.8 日志和数据在哪里

- 运行日志：窗口底部“运行日志”区域；
- 日志文件：宿主输出目录下的 `日志/yyyy-MM-dd.csv`（宿主和插件日志都会写入）；
- 启用配置：`%LocalAppData%\DataCollectionSystem\plugins.json`；
- 插件数据：宿主输出目录下的 `Plugins/<插件名>/data`。

### 11.9 插件收不到其他插件的消息

按下面顺序检查：

1. 消息类型是否定义在 `Contracts/Messages`，而不是某个插件程序集里；
2. 发布方和订阅方是否都引用同一份 `Contracts`，并重新编译、重新部署；
3. 订阅是否在 `InitializeAsync` 或 `StartAsync` 中建立；
4. `TryPublish` 是否返回了 `false`：没有订阅者、订阅已释放或队列已满都会返回 `false`；
5. 发布方是否发送了正确的消息类型；总线按类型路由，不按字符串主题匹配；
6. 查看底部日志中是否有 `[总线]` 开头的订阅者异常或消费循环异常；
7. 如果消费者启动较晚，是否错过了更早的事件；当前没有持久化队列和启动回放。

---

## 12. 当前限制

- 已包含 Calculator 和 PLC 通讯插件，但尚未实现具体的存储、MES 业务适配器；
- 插件消息总线是进程内、尽力而为的投递机制，没有持久化队列、Ack、重试和死信队列；
- 总线没有实现启动顺序控制，后启动的消费者可能错过更早的事件；
- 总线没有实现共享大文件存储，图片、超大数组等数据应通过宿主存储传递；
- 跨插件消息类型必须定义在 `Contracts` 程序集中，修改后需要重新编译宿主和相关插件；
- 插件运行在宿主进程内，属于受信任代码，没有安全沙箱；
- 没有实现插件市场、在线安装、签名校验；
- 没有实现热重载，修改插件后需要禁用/启用或重启宿主；
- 插件卸载是“尽力而为”，WPF 控件、静态事件、后台线程等仍可能阻止程序集回收；
- 插件依赖优先从插件目录加载，但没有实现复杂的版本冲突解析；
- 仅支持 Windows（WPF）；
- 当前没有配置 `dotnet publish` 后自动复制 `Plugins` 的步骤；
- 当前包含 Calculator 和 PLC 两个插件，新增业务插件时建议拆成独立项目。

---

## 13. 版本控制

仓库根目录已提供 `.gitignore`，会忽略以下内容：

- `bin/`、`obj/`、`.vs/` 等编译生成目录；
- `*.user`、`*.suo` 等 Visual Studio 用户配置；
- `publish/`、`TestResults/`、日志等临时产物；
- `Plugins/*/data/` 等插件运行时数据。

首次把项目纳入 Git 时，在解决方案根目录执行：

```powershell
git init
git add .
git commit -m "初始化数据采集系统"
```

`.slnx`、`README.md`、各项目源码以及 `Plugins/Calculator` 等会正常提交。

---

## 14. 一句话总结

`Contracts` 定义插件规则和跨插件消息，`PluginManager` 负责发现和生命周期，
`PluginBus` 负责插件间消息路由、队列和自动退订，
`PluginSettingsStore` 负责记住启用状态，`PluginLoadContext` 负责程序集隔离与卸载，
`MainWindowViewModel` 负责界面和日志，
`Plugins/Calculator` 和 `Plugins/PLC` 是可直接参考的示例插件。
