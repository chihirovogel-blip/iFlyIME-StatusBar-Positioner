# iFlyIME-StatusBar-Positioner

讯飞输入法 PC 版（3.x）悬浮状态栏默认位置设置工具。解决“手动拖动状态栏后不保存坐标，每次重启应用或开机恢复默认右下角位置”的问题。

> **English Summary**: A tiny, zero-dependency Windows tool (GUI + CLI) that persistently configures the default floating status bar position (`Windows_Left` / `Windows_Top`) for **iFlytek Input Method (讯飞输入法 PC 3.x)** by safely updating `%LocalLow%\iFly Info Tek\iFlyIME\config.kv`, `config.crc` (IEEE CRC32), and live shared memory (`Local\__G_FILE_MAPPING_IFLY_IME_CONFIG__`).

---

## 为什么需要这个工具？

在讯飞输入法 PC 版（如 `3.0.1750`）中：
- 状态栏窗口在创建时会读取配置项 `Windows_Left` 与 `Windows_Top`（内部查询 `"Windows Left"` / `"Windows Top"` 时会自动将空格转换为下划线 `_`）。
- 当这两项不存在时，状态栏会停靠在默认右下角工作区边缘；而用户鼠标手动拖动状态栏后，输入法并不会将其回写到持久化配置中，导致每次开机或重启后位置重置（容易遮挡桌面右下角挂件、快捷工具或窗口按钮）。
- 讯飞输入法使用自定义的 KV 二进制文件 `config.kv` + `config.crc`（IEEE CRC32）及本地共享内存 `Local\__G_FILE_MAPPING_IFLY_IME_CONFIG__` 存储配置，无法直接通过普通记事本修改。

本工具通过原生 Win32 / .NET 实现完整的读写、校验与同步逻辑，无需安装 Python 或额外运行库，单文件 `.exe` 体积仅几十 KB。

---

## 主要功能

- **实时捕获位置**：一键读取当前桌面上讯飞输入法悬浮状态栏的精确物理坐标 `(X, Y)`。
- **屏幕拖拽定位框**：弹出与状态栏实际 DPI 缩放尺寸一致的半透明悬浮定位框，直接拖到桌面任意位置（支持方向键 `1px` / `Shift+方向键` `10px` 微调，回车或双击确认）。
- **可视化屏幕预览 + 常用预设**：内置主屏幕比例预览画布，支持左下角、底部居中、右下避让（左移约 `140px`）、右下角、左上角、右上角等一键预设。
- **磁盘 + 内存双同步**：同时更新 `config.kv`、`config.crc` 与运行中的共享内存映射，并支持一键重启 `iFlyInput.exe` 立即生效。
- **自动备份与还原**：首次写入前自动备份为 `config.kv.bak_pos` 与 `config.crc.bak_pos`（不会覆盖首次备份），支持随时“恢复内置默认”或“从备份还原”。
- **命令行模式 (CLI)**：支持脚本化查询、设置、捕获、重置与还原。

---

## 快速使用

### 1. 图形界面模式

直接双击运行 `iFlyIME-StatusBar-Positioner.exe`：
1. 点击 **「捕获当前屏幕状态栏位置」**（或 **「打开屏幕拖拽定位框」** / 选择预设 / 直接输入 `X, Y`）。
2. 勾选 **「保存后自动重启讯飞输入法 (iFlyInput.exe) 立即生效」**。
3. 点击 **「保存为默认位置」** 即可。

### 2. 命令行模式 (CLI)

```powershell
# 查看当前配置、屏幕分辨率与 CRC32
.\iFlyIME-StatusBar-Positioner.exe --get

# 设置默认坐标为 X=1610, Y=956 并重启输入法
.\iFlyIME-StatusBar-Positioner.exe --set 1610 956

# 捕获当前屏幕上状态栏位置并直接保存
.\iFlyIME-StatusBar-Positioner.exe --capture --save

# 仅修改配置但不重启 iFlyInput.exe
.\iFlyIME-StatusBar-Positioner.exe --set 1610 956 --no-restart

# 清除自定义坐标，恢复讯飞内置默认位置
.\iFlyIME-StatusBar-Positioner.exe --reset

# 从首次修改前的 .bak_pos 备份还原
.\iFlyIME-StatusBar-Positioner.exe --restore
```

---

## 本地零依赖编译

Windows 10 / 11 系统自带 `.NET Framework 4.x` 编译器 `csc.exe`，无需安装 Visual Studio 或 .NET SDK：

```cmd
:: 方式一：运行批处理脚本
build.bat
```

```powershell
# 方式二：运行 PowerShell 脚本并执行单元测试
.\build.ps1 -RunTests
```

编译产物位于 `dist\iFlyIME-StatusBar-Positioner.exe`。

---

## 技术原理简述

1. **配置路径**：`%USERPROFILE%\AppData\LocalLow\iFly Info Tek\iFlyIME\`（通过 `SHGetKnownFolderPath(FOLDERID_LocalAppDataLow)` 解析）。
2. **`config.kv` 格式**：前 8 字节为小端 `uint64` 载荷长度，随后为 Protobuf 风格的顺序键值对记录（外层 tag `0x0B` + varint 长度，内层 `0x0A` key + `0x12` value + 7 字节尾部标记 `F8 03 CC FA B8 F9 01`），文件末尾以 `0x00` 对齐填充至 `4096` 字节整数倍。
3. **`config.crc` 校验**：4 字节小端 `uint32`，对应 `config.kv` 载荷区（偏移 `8` 起共 `payload_len` 字节）的标准 IEEE CRC32。
4. **键名转换机制**：`iFlyBaseLogic.dll` 在读取/写入前会将键名中的空格（`0x20`）统一替换为下划线（`0x5F`），因此需持久化写入 `Windows_Left` 与 `Windows_Top`。
5. **实时共享内存**：`Local\__G_FILE_MAPPING_IFLY_IME_CONFIG__` 按 `516` 字节步长（`4` 字节头 + `256` 字节 UTF-8 键 + `256` 字节 UTF-8 值）存储当前会话配置，由命名互斥体 `G_METUX_IFLY_IME_METUX_CONFIG__` 保护。
6. **DPI 适配**：`iFlyInput.exe` 与本工具均启用 `PerMonitorV2` DPI 感知，所有坐标均为物理像素坐标；当超出当前工作区时输入法自身会钳位到屏幕工作区内，避免窗口跑出屏幕外。

---

## 适用范围与免责声明

- 已在 **Windows 10 / 11** 与 **讯飞输入法 PC 版 3.0.1750** 验证通过。
- 本项目为开源学习与个人效率辅助工具，修改前会自动保留 `.bak_pos` 备份文件，使用前请确认并自行承担使用风险。
- 采用 [MIT License](LICENSE) 开源。
