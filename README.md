# 外设电量

[简体中文](README.md) | [English](README.en.md)

Windows 10 / 11 任务栏小工具：在任务栏自动选位常驻显示外接键鼠耳机各自的电池图标（透明无背景），点击弹出带百分比的简洁设备列表。

## 预览

| 预览 | 浅色主题 | 深色主题 |
| :--- | :---: | :---: |
| **任务栏组件** | <img src="docs/preview/widget-light.png" width="320" alt="浅色任务栏组件"> | <img src="docs/preview/widget-dark.png" width="320" alt="深色任务栏组件"> |
| **设备列表** | <img src="docs/preview/popup-light.png" width="320" alt="浅色设备列表"> | <img src="docs/preview/popup-dark.png" width="320" alt="深色设备列表"> |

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

## 安装

系统要求：Windows 10 / 11 x64。推荐直接下载 Release 里的安装包，一键装好；安装包内置自包含单文件程序，**不需要预先安装 .NET 运行时**，也无需管理员权限。

### 方式一：安装包（推荐）

1. 打开 [Releases](https://github.com/Huaixiangxxxhc/PeripheralBattery/releases/latest) 页面，下载 `PeripheralBattery-Setup-1.0.0.exe`。
2. 双击运行安装程序，在语言选择对话框中选择「简体中文 / English」。在「附加任务」页可勾选：
   - **开机自动启动**（默认勾选，随当前 Windows 用户登录自启，写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`）；
   - **创建桌面快捷方式**（按需勾选）。
3. 点击「安装」，完成后点击「完成」并保留勾选的「立即启动 外设电量」（默认勾选）。
4. 默认安装到**第一个可用的非系统固定盘**（例如 `D:\PeripheralBattery\`；没有其他本地固定盘时回退到当前用户目录 `%LOCALAPPDATA%\Programs\PeripheralBattery\`），可在「选择目标位置」页自行修改；无需管理员权限。会创建「开始」菜单快捷方式，并在「设置 → 应用 → 安装的应用」中登记为「外设电量」。
5. 升级：直接运行新版安装包即可（自动关闭旧进程并覆盖安装，自启项会指向新目录）。

静默安装（批量部署，可按需去掉 `autostart`，用 `/LANG=zh` 或 `/LANG=en` 指定安装界面语言）：

```powershell
PeripheralBattery-Setup-1.0.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS="autostart" /LANG=zh
```

> 安装包内置自包含单文件程序，体积约 48 MB；首次启动会解压运行时文件，稍慢数秒。

### 方式二：从源码构建

需要 .NET 10 SDK（官网 <https://dotnet.microsoft.com/download/dotnet/10.0>，或 `winget install Microsoft.DotNet.SDK.10`，安装后 `dotnet --version` 确认）。

```powershell
git clone https://github.com/Huaixiangxxxhc/PeripheralBattery.git
cd PeripheralBattery
dotnet build PeripheralBattery.csproj -c Release
Start-Process .\bin\Release\net10.0-windows10.0.19041.0\PeripheralBattery.exe
```

- 这样得到的是框架依赖版本（输出 6 个文件，约 25 MB），需要本机已安装 .NET 10 Desktop Runtime；可以把整个输出目录复制到任意独立文件夹（如 `D:\PeripheralBattery`）再运行。
- 仓库自带 `NuGet.config`：只用 nuget.org，并把 fallback 目录清空，避免离线/无效源导致 `NU1301`。
- 启动后组件直接出现在任务栏停靠位置（全屏玩游戏或看视频时，回到桌面再显示）；程序为单实例，重复启动不会出现第二个组件。

### 自己打包安装器

需要 .NET 10 SDK 与 Inno Setup 6（`winget install JRSoftware.InnoSetup`）。在仓库根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File installer\build.ps1
```

脚本先把程序发布为自包含单文件（`dist\app\PeripheralBattery.exe`），再用 `installer\PeripheralBattery.iss` 编译，输出 `dist\PeripheralBattery-Setup-1.0.0.exe`。

### 卸载

- **安装包版本**：「设置 → 应用 → 安装的应用」找到「外设电量」→ 卸载；或运行安装目录下的 `unins000.exe`（默认如 `D:\PeripheralBattery\unins000.exe`，回退目录为 `%LOCALAPPDATA%\Programs\PeripheralBattery\unins000.exe`）。卸载会自动关闭正在运行的进程、删除程序目录，并移除安装器写入的开机自启项与快捷方式（若你手动设置过其他自启项，请手动清理）。
- **源码 / 便携版**：右键任务栏组件 → 取消勾选「开机自启」→ 点「退出」，然后删除程序目录即可。

## 命令行参数

| 参数 | 作用 |
| --- | --- |
| `--diagnostics [输出路径]` | 一次性诊断：导出本机 HID 集合清单、各协议源的读数、蓝牙枚举结果，写到指定文件（默认 `%TEMP%\PeripheralBattery-diag.txt`）。遇到某些型号读不到时，把这份文件发来即可定位。 |
| `--show` | 启动后立即展开设备列表（任务栏组件已停靠时）。 |

## 使用

- 看电量：任务栏上停靠位置处每台在线设备各自的「类型图标 + 电池图形」，不显示百分比文字；悬停可看名称与电量。
- 看全部设备：左键点击该组件；再点一次或按 `Esc` 收起。
- 刷新 / 自启 / 退出：右键点击该组件。

## 设置开机自启

程序支持随当前用户登录自动启动：写入当前用户的 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 注册表项（项名 `PeripheralBattery`），无需管理员权限。

通过安装包安装时，安装向导「附加任务」里的「开机自动启动」默认勾选，装好后即已生效；如果当时没有勾选，用下面任一方式补上即可（任选其一）。

### 方式一：右键菜单（推荐）

1. 在任务栏找到电量组件（鼠标 / 键盘 / 耳机图标 + 电池图标）。
2. 右键点击组件 → 勾选「开机自启」。
3. 之后每次登录 Windows，组件都会自动启动；再点一次取消勾选即关闭。

菜单里的勾选状态直接读取注册表，与实际是否生效一致。菜单写入的是**当前正在运行的可执行文件路径**。

### 方式二：命令行写入注册表

不方便右键时（比如脚本部署），手动写入同一个注册表项：

```powershell
# 按实际安装目录填写：安装器默认装到第一个非系统固定盘（通常为 D:\PeripheralBattery）；
# 若没有非系统固定盘则回退到 "$env:LOCALAPPDATA\Programs\PeripheralBattery\PeripheralBattery.exe"
$exe = "D:\PeripheralBattery\PeripheralBattery.exe"
Set-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "PeripheralBattery" -Value "`"$exe`""
```

取消开机自启：

```powershell
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "PeripheralBattery"
```

校验写入结果：

```powershell
(Get-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "PeripheralBattery").PeripheralBattery
# 输出示例："D:\PeripheralBattery\PeripheralBattery.exe"
```

### 方式三：启动文件夹快捷方式

不想动注册表时，可把快捷方式放进当前用户的「启动」文件夹，登录时由系统启动：

```powershell
# 按实际安装目录填写（安装器默认：第一个非系统固定盘下的 PeripheralBattery）
$exe = "D:\PeripheralBattery\PeripheralBattery.exe"
$ws = New-Object -ComObject WScript.Shell
$lnk = $ws.CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup\PeripheralBattery.lnk")
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = Split-Path -Parent $exe
$lnk.Save()
```

> 提示：
> - 只设一种方式即可；方式一/二与方式三同时设置虽然单实例机制不会出现两个组件，但属于重复配置。右键菜单的勾选状态只反映它自己写入的 `PeripheralBattery` 注册表项。
> - 自启项记录的是 exe 的绝对路径：**移动或改名安装目录后，请重新勾选一次「开机自启」**（或按新路径重新执行对应命令）。
> - 自启是当前用户、登录后触发；被任务管理器「启动」页禁用或使用其他 Windows 账户登录时不会自动启动。
> - 如果开机后长时间停在全屏游戏里，组件会自动隐藏，回到桌面即恢复显示。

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
README.en.md               英文版 README
installer/
  PeripheralBattery.iss    Inno Setup 6 安装器脚本（简体中文 / English 双语界面、默认装到非系统固定盘、可选自启与桌面快捷方式）
  build.ps1                发布自包含单文件并编译安装器
  ChineseSimplified.isl    安装向导简体中文语言文件（取自 Inno Setup 官方仓库；英文使用 Inno Setup 内置 Default.isl）
```

## 已知限制

- 组件只贴合**主显示器**的系统任务栏；副屏任务栏不显示。
- 任务栏设为「自动隐藏」或使用第三方任务栏替换程序时，组件隐藏不显示。
- 居中布局时组件紧靠居中按钮组左侧；左对齐布局时组件停靠在应用按钮组与托盘之间；任务栏按钮过多、两侧都没有足够空位时会回退到最左端并可能遮住开始按钮。
- 前台全屏窗口时组件与列表自动隐藏，这是有意设计。
