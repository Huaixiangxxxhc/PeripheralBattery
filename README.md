# 外设电量

Windows 10 / 11 任务栏小工具：在任务栏自动选位常驻显示外接键鼠耳机各自的电池图标（透明无背景），点击弹出带百分比的简洁设备列表。

## 预览

![浅色任务栏组件](docs/preview/widget-light.png) ![深色任务栏组件](docs/preview/widget-dark.png)
![浅色设备列表](docs/preview/popup-light.png) ![深色设备列表](docs/preview/popup-dark.png)

> 上图：鼠标 65%、耳机 90%、键盘 100% 三台设备各自的「类型图标 + 电池」并排显示；任务栏组件不显示百分比文字，百分比只在点击后的列表中出现。预览由离屏渲染生成，实际显示随 DPI 缩放。

## 功能

- **任务栏常驻组件**：每台在线设备用「设备类型图标 + 电池图形」表示，按电量从低到高最多同时显示 3 台（鼠标、键盘、耳机各自的电池图标并排）；**不显示百分比文字**，电池颜色区分电量（绿色正常 / 橙黄色偏低 / 红色低电，充电中变蓝并带闪电）。悬停提示可看到设备名称、电量与充电状态；没有可读数据时显示一个空电池图标。
- **透明分层窗口**：使用 `UpdateLayeredWindow` 逐像素透明；不是托盘图标，不占用系统托盘位置，也不出现在「隐藏的图标」里。
- **自动适配任务栏布局**：每 1.5 秒读取 `Shell_TrayWnd`、开始按钮、应用按钮组与系统托盘的位置，自动选择停靠位置：任务栏为「居中」布局时紧贴居中按钮组（开始按钮）左侧；任务栏为「左对齐」布局时放到应用按钮组与系统托盘之间的空白处、紧靠托盘一侧；两侧都放不下时回退到最左端。宽度随显示设备数变化；兼容 DPI 缩放、任务栏宽度变化和资源管理器重启。
- **全屏时自动隐藏**：前台窗口为全屏（游戏、播放器）或任务栏自动隐藏时隐藏；回到桌面后自动恢复。
- **设备列表**：左键点击组件弹出紧凑卡片，**百分比在这里显示**：只列出在线设备（类型图标、名称、百分比；充电中显示闪电并以蓝色标示），最多 6 行，超出可滚轮滚动；`Esc` 或焦点离开即收起。
- **右键菜单**：立即刷新 / 开机自启（写入 `HKCU\...\Run`）/ 退出。
- **单实例、低占用**：WinForms + 零第三方依赖；每 10 秒轮询一次，各协议源独立超时互不阻塞；离线设备保留 5 分钟记录后清理，重新上线自动恢复。

## 支持的外设

读取方式均为只读取查询，不修改设备设置。协议来自公开社区逆向资料，同品牌不同型号 / 固件可能使用不同协议；只列出已实现并有对应识别的协议族。

| 品牌 / 协议族 | 实现范围 |
| --- | --- |
| 蓝牙通用 | Windows 蓝牙设备电池属性（`CfgMgr32`）；BLE GATT Battery Service（0x180F / 0x2A19）。适用于系统本身能报电量的蓝牙耳机、键鼠。 |
| 迈从 MCHOSE | 键盘 `13 4A` 帧（K87、G98 Pro、Z75S 等）；键盘 V2 `0x0900`（K87/G87 V3、K7 V2 Ultra+、V7 Pro、K99 V3 等）；`0x06` 反转 feature（A7 V2 系列、L7 Pro+、Realtek 5253 接收器线）；A5 系列（A5 Pro Max 等）；V9 / V9 Turbo / X9 / R9 耳机（`55 65` 与 AA 音频帧）。 |
| 狼蛛 AULA | Sonix HFD 2.4G 接收器（`0C45:FEFE` 等，FF60:0061，`AA 10` 帧）；A7 Pro 耳机；F108 Pro 键盘；V9 Max+ 鼠标；SC580 SE 鼠标。 |
| 西伯利亚 XIBERIA | `legacy-55` 协议（FF90:0001，`55 10 01` 状态查询，K03S V2 PRO 等）；旧 `55 65` 协议（K03S / T7）。 |
| 罗技 Logitech | HID++ 2.0 电池 feature（0x1004 / 0x1000 / 0x1001 / 0x1F20），支持接收器和直连，按接收器配对槽位查询。 |
| 雷蛇 Razer | Razer HID 电量查询。 |
| CompX / ATK / LEOBOG 等 | 17 字节 CompX 帧（`3554:FA09` 输出长度 17 时等）。 |

说明：

- 某些型号只在键盘 / 鼠标本人有输入、未休眠时才会应答查询（如部分 2.4G 键盘、K99 V3）；休眠期间显示上一次读数或灰显。
- 「充电中但电量不可信」的型号只显示充电状态，不虚报电量。
- 没有在表中列出的型号可先试通用蓝牙；如果系统里也读不到，就不会出现在列表中。

## 运行

需要 .NET 10 SDK（构建）或 .NET 10 Desktop Runtime（运行框架依赖版）。构建并运行：

```powershell
dotnet build PeripheralBattery.csproj -c Release
.\bin\Release\net10.0-windows10.0.19041.0\PeripheralBattery.exe
```

> 框架依赖发布，整个输出目录可放到任意独立文件夹运行。

> 仓库自带 `NuGet.config`：只用 nuget.org，并清空本机无效的 fallback 目录，避免 `NU1301`。

命令行参数：

| 参数 | 作用 |
| --- | --- |
| `--diagnostics [输出路径]` | 一次性诊断：导出本机 HID 集合清单、各协议源的读数、蓝牙枚举结果，写到指定文件（默认 `%TEMP%\PeripheralBattery-diag.txt`）。遇到某些型号读不到时，把这份文件发来即可定位。 |
| `--show` | 启动后立即展开设备列表（任务栏组件已停靠时）。 |

## 使用

- 看电量：任务栏上停靠位置处每台在线设备各自的「类型图标 + 电池图形」，不显示百分比文字；悬停可看名称与电量。
- 看全部设备：左键点击该组件；再点一次或按 `Esc` 收起。
- 刷新 / 自启 / 退出：右键点击该组件。

## 项目结构

```
PeripheralBattery.csproj   入口，net10.0-windows10.0.19041.0，WinForms，PerMonitorV2
Models.cs                  BatteryReading / DeviceState / DeviceKind / 类型猜测
DeviceService.cs           周期轮询、并发超时、合并设备状态与离线清理
Native/Hid.cs              SetupAPI + hid.dll 枚举与 64 字节读写（含 feature / input report）
Native/BluetoothNative.cs  CfgMgr32 蓝牙设备节点与电池属性
Providers/                 各品牌协议实现
  BluetoothProvider.cs     系统蓝牙电池属性 + BLE GATT Battery Service
  LogitechProvider.cs      HID++ 2.0
  RazerProvider.cs         Razer HID
  MchoseProvider.cs        迈从各系列
  AulaProvider.cs          狼蛛：Sonix HFD、A7 Pro、F108 Pro、V9 Max+、SC580 SE
  XiberiaProvider.cs       西伯利亚：legacy-55 与 55 65
  CompxProvider.cs         CompX 17 字节帧
UI/UiDrawing.cs            主题颜色与矢量图标（电池、鼠标、键盘、耳机、闪电）
UI/WidgetForm.cs           任务栏透明常驻组件（UpdateLayeredWindow，多设备图标并排、无百分比文字）
UI/PopupForm.cs            紧凑设备列表
TrayApplicationContext.cs  组件、列表、右键菜单与生命周期
Diagnostics.cs             --diagnostics 实现
app.manifest               PerMonitorV2 DPI 感知
NuGet.config               仅 nuget.org 源
```

## 已知限制

- 组件只贴合**主显示器**的系统任务栏；副屏任务栏不显示。
- 任务栏设为「自动隐藏」或使用第三方任务栏替换程序时，组件隐藏不显示。
- 居中布局时组件紧靠居中按钮组左侧；左对齐布局时组件停靠在应用按钮组与托盘之间；任务栏按钮过多、两侧都没有足够空位时会回退到最左端并可能遮住开始按钮。
- 前台全屏窗口时组件与列表自动隐藏，这是有意设计。
