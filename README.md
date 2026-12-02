![ToDoList · 任务 · 目标 · 专注](assets/cover.png)

<p align="center">一款轻量的 Windows 桌面待办应用，集任务管理、长短期目标、番茄钟和 MCP 连接于一体。</p>

<p align="center"><a href="https://github.com/Yichesir/ToDoList/releases/latest"><b>下载最新版</b></a> · <a href="docs/MCP.md">连接 MCP</a> · <a href="docs/UPDATES.md">使用与更新</a> · <a href="LICENSE">MIT License</a></p>

![ToDoList 主界面](assets/screenshot.png)

## 功能

| 功能 | 说明 |
| :--- | :--- |
| 待办管理 | 快速添加、编辑、完成和删除任务，支持备注、优先级与关键词搜索 |
| 日期回顾 | 通过日历查看过往任务，按完成状态筛选 |
| 长短期目标 | 设置目标与期限，关联待办，查看完成进度 |
| 专注计时 | 25 分钟番茄钟、5 分钟休息，以及自定义倒计时 |
| 桌面组件 | 将今日待办放在桌面层，随时添加或勾选完成 |
| MCP 连接 | 通过 Codex 等客户端读取、创建和修改任务与目标 |

## 下载与安装

**运行环境：Windows 10 / 11，.NET Framework 4.8。**

1. 前往 [Releases](https://github.com/Yichesir/ToDoList/releases/latest)，下载 `ToDoList-版本-Setup.exe`。
2. 将安装包放入用于保存应用的可写文件夹，运行并点击「安装 / 修复」。
3. 安装完成后打开应用。默认安装位置为该文件夹下的 `installed\Qing`，之后可运行其中的 `Qing.exe`。

## 日常使用

在输入框中写下任务，按 **Enter** 即可添加。需要安排日期、填写备注或关联目标时，点击「详细添加」；双击已有任务即可编辑。

| 任务编辑 | 日期选择 |
| :---: | :---: |
| ![任务编辑窗口](assets/task-dialog-1.1.png) | ![中文日历](assets/calendar-1.1.png) |

| 操作 | 快捷键 |
| :--- | :--- |
| 新建详细待办 | `Ctrl + N` |
| 搜索任务 | `Ctrl + F` |
| 完成 / 撤销完成 | 选中任务后按 `Space` |
| 删除任务 | 选中任务后按 `Delete` |
| 收起主窗口 | `Esc` |

关闭或最小化主窗口后，应用会收起到托盘。双击托盘图标可恢复窗口；需要退出时，使用托盘菜单中的退出选项。

## 桌面待办与独立计时器

在「连接与设置」中分别开启两个组件，也可以通过托盘菜单切换。拖动组件顶部调整位置，应用会记住位置和开关状态。

| 桌面待办 | 独立计时器 |
| :---: | :---: |
| ![桌面待办组件](assets/desktop-widget.png) | ![独立计时器](assets/timer-widget.png) |
| 附着在桌面层，普通窗口可以覆盖；支持直接添加和完成任务 | 与主窗口共用计时，可单独开关置顶；关闭组件后计时继续 |

## 通过 MCP 管理待办

打开「连接与设置」，复制 MCP 配置并添加到 Codex 或其他支持 stdio MCP 的客户端。连接后，可以直接用自然语言操作待办，例如：

> 添加明天的待办「整理项目文档」，设为高优先级。

> 列出今天未完成的任务。

> 建立一个长期目标「完成阅读计划」。

桌面应用与 MCP 共用同一份数据，客户端的修改会同步到界面。配置步骤与工具说明见 [MCP 连接指南](docs/MCP.md)。

## 数据与更新

任务、目标和设置保存在安装目录的 `data` 文件夹。备份时，退出应用并断开 MCP 连接，再复制整个文件夹即可。

将新版安装包放入原工作目录后，在「连接与设置 → 从安装包更新」中选择它。应用会保存任务与计时状态，并在更新后重新打开。迁移、恢复和卸载步骤见 [安装与更新指南](docs/UPDATES.md)。

## 开发

在 Windows PowerShell 中进入仓库目录，执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

构建使用系统已有的 .NET Framework 编译器，应用产物位于 `.build`，安装包位于 `release`。

[产品规格](docs/SPEC.md) · [桌面组件实现](docs/DESKTOP.md) · [性能说明](docs/PERFORMANCE.md) · [测试记录](docs/VALIDATION.md) · [设计说明](docs/DESIGN.md)

## 许可

[MIT License](LICENSE)