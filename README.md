# DeskVeil · 桌面纱

> 一键把桌面图标收进纱后，只留壁纸。按 `Ctrl+Alt+D` 随时掀开。

![DeskVeil](docs/hero.jpg)

Windows 10/11 上的一个小工具：**让桌面图标默认隐藏，需要时一键显示**。单文件 30 KB，零依赖，离线运行，不碰你的任何文件。

用启动器（DawnLauncher、Rolan、Lucy 之类）把快捷方式都收进面板之后，桌面往往还是被几十个图标占着——壁纸再好看也没用。DeskVeil 就是补上最后这一刀。

## 功能

- **`Ctrl+Alt+D` 全局热键**，随时显示 / 隐藏桌面图标，不打断手上的事
- **托盘常驻**，双击图标即切换；右键有完整菜单
- **开机默认隐藏** + 开机自启，开机就是干净桌面
- **临时显示 5 分钟**，看完文件自动收回
- **守护机制**：桌面按 F5、资源管理器崩溃重启后，图标会自己冒出来，DeskVeil 在 1 秒内把它按回隐藏状态
- **完全可逆**：只切换窗口显示状态，不移动、不删除、不改文件属性

## 快速开始

1. 下载本仓库 `dist/DeskVeil.exe`（或 Releases 里的版本）
2. 双击运行，托盘出现图标，桌面图标立即隐去
3. 想看一眼桌面时按 `Ctrl+Alt+D`

程序会自己登记开机自启。不需要的话，右键托盘图标，取消勾选「开机自动启动」。

## 用法

| 操作 | 效果 |
| --- | --- |
| `Ctrl+Alt+D` | 显示 / 隐藏桌面图标 |
| 双击托盘图标 | 同上 |
| 右键托盘图标 → 显示 / 隐藏桌面图标 | 手动切换 |
| 右键 → 临时显示 5 分钟 | 露出图标，5 分钟后自动收回 |
| 右键 → 开机自动启动 | 开关自启（默认开） |
| 右键 → 开机后默认隐藏 | 开关默认状态（默认开） |
| 右键 → 退出 | 退出，图标立刻恢复显示 |

### 命令行参数

适合被启动器、脚本、快捷方式调用：

```
DeskVeil.exe              常驻托盘；已在运行时等同于一次切换
DeskVeil.exe --toggle     切换（有常驻进程时交给它处理）
DeskVeil.exe --show       强制显示
DeskVeil.exe --hide       强制隐藏
DeskVeil.exe --silent     静默启动，按「默认隐藏」配置执行（开机自启用它）
```

### 挂进 DawnLauncher

1. DawnLauncher 里进入目标分类，添加项目 → 文件
2. 选一个指向 `DeskVeil.exe`、参数为 `--toggle` 的快捷方式
3. 点一下就切换，全程无窗口闪现

（别直接添加 `.bat`，会闪一下黑框；用 `.lnk` 最干净。）

## 工作原理

桌面图标本质是资源管理器里的一个 `SysListView32` 窗口，挂在 `Progman`（或 `WorkerW`）下的 `SHELLDLL_DefView` 里。DeskVeil 找到它，然后：

```csharp
ShowWindow(listView, SW_HIDE);   // 隐藏
ShowWindow(listView, SW_SHOW);   // 显示
```

只改窗口可见性，不触碰文件系统。常驻进程每秒巡检一次状态一致性，所以 F5 刷新、explorer 重启都不会让图标"复活"。

进程内用一个隐藏窗口接收全局热键（`RegisterHotKey`）和来自其它实例的指令（`PostMessage`），保证双击、热键、命令行、启动器多个入口的状态永远一致——不会出现"我点了显示，1 秒后又被守护逻辑收回去"的打架。

## 常见问题

**图标去哪了？会被删掉吗**
不会。文件还在桌面文件夹（通常是 `C:\Users\<你>\Desktop`），只是不绘制。`Win+E`、启动器、`Win+D` 都能正常访问。

**`Win+D` 还正常吗**
正常，那是"显示桌面/最小化窗口"，和图标显隐是两件事。

**多显示器？**
所有显示器上的桌面图标一起隐藏。

**把文件夹挪走之后自启失效了**
自启登记的是 exe 的绝对路径。右键托盘图标，把「开机自动启动」关掉再勾一次即可重新登记。

**安全软件报警？**
程序会注册全局热键、读取窗口句柄，个别安全软件会比较敏感。源码就在 `src/Program.cs`，两百多行，可以自行审查后从源码构建。

**怎么彻底卸载**
托盘菜单退出 → 删除注册表项 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\DeskVeil` → 删掉 exe 和 `%APPDATA%\DeskVeil` 目录 → 桌面按 F5，图标立即回来。

## 构建

不需要安装 .NET SDK，用 Windows 自带的 .NET Framework 编译器即可：

```powershell
.\build.ps1
```

脚本会先用 `scripts/make-icon.ps1` 生成多尺寸图标，再调用 `csc.exe` 编译出 `dist/DeskVeil.exe`。

```
DeskVeil/
├─ src/Program.cs          全部逻辑，单文件，C# 5
├─ scripts/make-icon.ps1   生成多尺寸 ICO
├─ build.ps1               一键构建
├─ assets/icon.ico
├─ dist/DeskVeil.exe       构建产物
└─ docs/
```

## 兼容性

Windows 10 / 11（自带资源管理器）。Windows 8.1 及更早版本未测试。

如果机器上装了第三方桌面整理工具（如 Fences）接管了桌面，隐藏可能不生效——DeskVeil 只处理系统原生的那个图标窗口。

## License

[MIT](LICENSE)

DeskVeil 是独立项目，与 DawnLauncher 及其作者无隶属关系，只是可以配合使用。
