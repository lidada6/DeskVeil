# DeskVeil · 桌面纱

> 桌面图标可以藏起来，常用软件可以漂在磨砂玻璃上。

![DeskVeil 主界面](docs/ui-main.png)

Windows 10/11 上的桌面整理工具，两件事：

1. **一键隐去桌面图标** —— 图标默认藏起来，按 `Ctrl+Alt+D` 随时掀开（v1.0.0）
2. **磨砂玻璃启动器** —— 桌面上什么都不用留，常用软件全收进一块半透明面板里（v1.1.0）

## 第二次的更新（v1.1.0）

v1.0.0 只解决了"看不见图标"，但快捷方式还是散落在桌面。v1.1.0 直接把启动器做进了同一个程序里：**图标藏着，软件照样一把点开**。

### 新增

- **磨砂玻璃启动器**：无边框窗口，背景是真实桌面的模糊副本（截图 → 高斯模糊 → 着色），窗口边缘透明圆角，可调磨砂强度 35%–96%
- **自动扫描桌面**：启动时读取真实桌面上的全部快捷方式 / 文件夹 / 文件，提取 128px 高清图标（透明通道正常，不会有黑底方块），实测本机扫到 42 项
- **分类侧栏**：默认「桌面」分类跟随真实桌面自动增删；可自建分类、改名、删除，右键菜单操作
- **即时搜索**：`Ctrl+K` 聚焦，边打边过滤，回车即启动
- **磁贴网格**：图标 56–120px 可调，hover 上浮、选中环、双击启动、右键菜单（打开位置 / 重命名 / 移动分类 / 移除）
- **拖拽添加**：把文件、文件夹直接拖进窗口就能加入当前分类
- **深浅主题**：深色 / 浅色一键切换
- **托盘常驻 + 双热键**：`Ctrl+Alt+D` 切图标显隐，`Ctrl+Alt+Space` 唤起 / 收起启动器
- **底部状态栏**：实时显示"桌面图标：已隐藏 / 显示中"，右侧一个开关直接切
- **静默启动**：`--min` 直接进托盘，适合开机自启

<p>
  <img src="docs/ui-search.png" width="49%" />
  <img src="docs/ui-settings.png" width="49%" />
</p>

### 架构

WPF / Electron 重写打包都试过，最后选的是**原生内核 + Web 界面**：

```
DeskVeil.exe            Electron 壳（界面、托盘、热键、窗口）
resources/core/         C# 原生内核（17 KB）
  DeskVeilCore.exe      state / rescan / icons / guard / launch / acrylic
resources/app/          前端（HTML + CSS + JS，无框架、无构建步骤）
```

- **C# 内核**只管脏活：找 `SysListView32` 隐显图标、`IShellItemImageFactory` 提图标、启动进程、守护轮询。用 Windows 自带的 `csc.exe` 编译，不依赖 .NET SDK
- **Electron** 只负责好看：磨砂面板、动画、搜索、拖拽
- 两边用命令行 + JSON 通信，内核可以单独替换

### 磨砂是怎么做的

Windows 的 `SetWindowCompositionAttribute`（亚克力）在 Electron 的无边框透明窗口上不生效，`backgroundMaterial: 'acrylic'` 在这台机器上也是纯色。所以改成：

1. 窗口显示前（此时还藏着）用 `desktopCapturer` 截一张当前屏幕
2. 作为 `<div class="backdrop">` 的背景，`background-position` 对齐窗口在屏幕上的位置
3. CSS `filter: blur(30px) saturate(160%)` + 半透明深色叠加

好处是不依赖 DWM、不挑显卡，换什么壁纸都对；代价是每次唤起时的"背后"是唤起那一刻的画面，不是实时的。

### 已知限制（老实说）

- 拼音首字母搜索（输入 `wx` 匹配「微信」）还没做，目前是子串匹配
- 磁吸贴边自动隐藏、桌面收纳盒（desk_tidy 的两个卖点）没有实现
- 主题只有深 / 浅两档，没有"跟随系统"
- 便携版用的是 Electron 默认 exe 图标，任务栏图标还没换（托盘图标是自己的）

## 快速开始

**方式一：下载便携版**

到 [Releases](https://github.com/lidada6/DeskVeil/releases) 下载 `DeskVeil-1.1.0-win-x64.zip`，解压，双击 `DeskVeil.exe`。免安装、免运行时。

**方式二：从源码构建**

```powershell
cd app
npm install            # 只装 electron 一个开发依赖
cd ..
.\build-portable.ps1   # 编译内核 + 组装便携版 + 打包 zip
```

产物在 `release\DeskVeil-1.1.0-win-x64\`。

开发调试：

```powershell
cd app
npx electron .         # 直接跑源码
npx electron . --shot=out.png   # 自动截图后退出，用于做演示图
```

## 用法

| 操作 | 效果 |
| --- | --- |
| `Ctrl+Alt+Space` | 唤起 / 收起启动器 |
| `Ctrl+Alt+D` | 显示 / 隐藏桌面图标 |
| `Ctrl+K` | 聚焦搜索框 |
| 双击磁贴 | 启动 |
| 右键磁贴 | 打开位置 / 重命名 / 移动分类 / 移除 |
| 拖文件进窗口 | 加入当前分类 |
| 底部开关 | 切换桌面图标显隐 |
| 托盘单击 / 双击 | 唤起启动器 |
| `--min` | 静默启动，只留托盘 |

命令行（v1.0.0 的能力仍然保留，可以单独调用）：

```
DeskVeil.exe --min       静默启动进托盘
DeskVeil.exe --toggle    切换桌面图标（交给常驻实例处理）
DeskVeil.exe --show      强制显示图标
DeskVeil.exe --hide      强制隐藏图标
```

## 工作原理

**图标显隐**：桌面图标本质是资源管理器里的一个 `SysListView32` 窗口，挂在 `Progman`（或 `WorkerW`）下的 `SHELLDLL_DefView` 里。找到它 `ShowWindow(SW_HIDE / SW_SHOW)` 即可，只改窗口可见性，不移动、不删除、不改文件属性。内核对 `state.ini` 做 1.2 秒一次的守护轮询，所以按 F5、资源管理器崩溃重启后图标也不会"复活"。

**图标提取**：`SHCreateItemFromParsingName` + `IShellItemImageFactory::GetImage`（128px，`SIIGBF_ICONONLY`），再用 `GetDIBits` 取回 32bpp 的 alpha 通道写成 PNG。`Image.FromHbitmap` 会丢 alpha，所以必须自己读像素。

**启动**：`Process.Start`，带工作目录；`.lnk` 走 `ProcessStartInfo` 直接执行，`.url` 交给 shell 打开。

## 常见问题

**图标会被删掉吗**
不会。文件还在桌面文件夹（通常是 `C:\Users\<你>\Desktop`），只是不绘制。

**多显示器**
所有显示器上的桌面图标一起隐藏。

**安全软件报警**
程序会注册全局热键、读取窗口句柄、截屏做磨砂底。内核 700 行 C# 全在 `core-src/DeskVeilCore.cs`，前端全在 `app/`，可以自行审查后从源码构建。

**怎么彻底卸载**
托盘右键退出 → 删注册表项 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\DeskVeil` → 删掉程序目录和 `%APPDATA%\DeskVeilLauncher`（新版配置）/ `%APPDATA%\DeskVeil`（旧版配置）→ 桌面按 F5。

## 仓库结构

```
DeskVeil/
├─ app/                      Electron 前端
│  ├─ main.js                主进程：窗口 / 托盘 / 热键 / 截屏磨砂 / IPC
│  ├─ preload.js             contextBridge 白名单
│  ├─ renderer/              index.html + style.css + app.js
│  ├─ assets/icon.ico
│  └─ core/DeskVeilCore.exe  内核（构建产物）
├─ core-src/DeskVeilCore.cs  C# 原生内核
├─ src/Program.cs            v1.0.0 的 30 KB 单文件版（仍可单独编译）
├─ build-portable.ps1        便携版打包
├─ build.ps1                 v1.0.0 单文件构建
├─ dist/DeskVeil.exe         v1.0.0 产物
└─ docs/                     截图
```

## 版本

- **v1.1.0**（2026-12-20，第二次更新）：磨砂玻璃启动器、桌面自动扫描与高清图标、分类、搜索、拖拽添加、深浅主题、托盘与双热键
- **v1.0.0**（2026-12-19）：一键隐去桌面图标，`Ctrl+Alt+D` 切换，30 KB 零依赖

## 兼容性

Windows 10 / 11。如果机器上装了第三方桌面整理工具（如 Fences）接管了桌面，图标显隐可能不生效——DeskVeil 只处理系统原生的那个图标窗口。

## License

[MIT](LICENSE)

DeskVeil 是独立项目，与 DawnLauncher、desk_tidy 及其作者无隶属关系。外观参考了 desk_tidy 的磨砂玻璃思路。
