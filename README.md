<p align="center"><img src="assets/logo-small.png" width="64" alt="ToDoList Logo"></p>

![ToDoList · 任务 · 目标 · 专注](assets/cover.png)

<p align="center"><b>本地优先的 Windows 桌面待办应用</b><br>原生界面 · 桌面组件 · 番茄钟 · MCP 自动化</p>

<p align="center"><a href="https://github.com/Yichesir/ToDoList/releases/latest">下载最新版</a> · <a href="docs/MCP.md">连接 MCP</a> · <a href="docs/SPEC.md">产品规格</a> · <a href="LICENSE">MIT License</a></p>

---

## 开始使用

1. 从 [GitHub Releases](https://github.com/Yichesir/ToDoList/releases/latest) 下载 **[ToDoList-1.1.2-Setup.exe](https://github.com/Yichesir/ToDoList/releases/download/v1.1.2/ToDoList-1.1.2-Setup.exe)**。
2. 把安装包放在你希望保存程序与数据的可写文件夹，例如 `C:\ToDoList`，再运行「安装 / 修复」。
3. 独立下载的安装包默认安装到其旁边的 `installed\Qing` 子目录。运行安装目录中的 `Qing.exe`。

需要 **Windows 10/11 和 .NET Framework 4.8**。应用不使用浏览器内核，无需 Node.js、Python 或额外下载的运行时；Python 仅用于可选 MCP 开发测试。安装器不会修改注册表、全局 PATH 或系统服务。安装包未签名，可将文件的 SHA-256 与 Release 中的 `SHA256SUMS.txt` 比对。

产品名称为 **ToDoList**。内部 `Qing.exe`、`Qing.Mcp.exe` 文件名和 `qing` 配置键为兼容已有连接而保留。

## 任务、目标与专注

![ToDoList 实际窗口，内容为合成演示任务](assets/screenshot.png)

| 功能 | 使用方式 |
| :--- | :--- |
| 任务管理 | 输入标题后按 Enter 快速添加；详细编辑支持备注、日期、优先级和关联目标 |
| 日期回顾 | 按日期查阅与修改历史任务，组合关键词和完成状态筛选 |
| 长短期目标 | 设置期限，关联任务查看进度，也可手动标记目标完成 |
| 专注计时 | 25 分钟番茄钟、5 分钟休息，或 1–1,440 分钟倒计时 |
| 托盘后台 | 关闭、最小化或 Esc 隐藏主窗；双击托盘恢复，菜单中真正退出 |
| MCP 连接 | 让支持 stdio MCP 的客户端读取、创建、修改或删除本地任务与目标 |

**快捷键：** `Ctrl + N` 详细新建 · `Ctrl + F` 搜索 · `Enter` 快捷添加 / 编辑选中项 · `Space` 完成 / 撤销 · `Delete` 删除 · `Esc` 隐藏主窗。编辑弹窗中 Esc 取消。

| 编辑任务 | 中文日历 |
| :---: | :---: |
| ![任务编辑窗口](assets/task-dialog-1.1.png) | ![自绘月历](assets/calendar-1.1.png) |

## 两个独立组件

在「连接与设置」或托盘菜单中切换组件。拖动顶部调整位置，下次启动恢复。

| 桌面待办 | 独立计时器 |
| :---: | :---: |
| ![桌面待办](assets/desktop-widget.png) | ![独立计时器](assets/timer-widget.png) |
| 附着 Explorer 桌面层，普通窗口可以覆盖；支持添加和完成任务 | 与主窗共享计时，可单独开关置顶；关闭组件不停止计时 |

桌面组件需要兼容的 Windows Shell。不支持时会明确报错；混合 DPI、多显示器和不同 Shell 版本仍可能存在差异。实现方式和验证边界见 [桌面组件说明](docs/DESKTOP.md)。

## 连接 Codex 或其他 MCP 客户端

在「连接与设置」中复制实际配置。以下路径只是示例，请按安装位置调整：

```toml
[mcp_servers.qing]
command = 'C:/ToDoList/installed/Qing/Qing.Mcp.exe'
args = ['--data-dir', 'C:/ToDoList/installed/Qing/data']
```

桌面与 MCP 必须指向同一个数据目录。连接后可以让客户端「添加明天的待办」「列出今天未完成的任务」或「创建一个长期目标」。ToDoList 本身不调用模型，也不修改用户级客户端配置。

提供 `list_tasks`、`add_task`、`update_task`、`delete_task`、`list_goals`、`add_goal`、`update_goal`、`delete_goal` 八个工具。字段、示例与权限边界见 [MCP 文档](docs/MCP.md)。

## 数据与更新

数据默认位于安装目录的 `data` 文件夹：

| 文件 | 内容 |
| :--- | :--- |
| `qing.json` | 任务、目标与专注统计 |
| `qing.json.bak` | 上一次成功写入的数据库版本 |
| `ui.json` | 组件状态、位置与计时快照 |

备份前退出应用并断开 MCP 客户端，复制整个 `data` 文件夹。数据库为**未加密的本地 JSON**，请根据内容自行保护备份。安装、修复和卸载保留用户数据；卸载后若要删除数据，需要另行处理。

更新时，将新版安装包放入当前安装所属的工作目录，再选择「连接与设置 → 从安装包更新」。更新保存状态、短暂重启并替换程序，失败时恢复程序文件。没有自动下载或周期联网检查。完整路径规则、手动更新与恢复步骤见 [更新说明](docs/UPDATES.md)。

应用本身无账户、无遥测、无网络监听端口。连接 MCP 后，客户端如何处理或上传任务内容由该客户端决定。

## 从源码构建

在 Windows PowerShell 中进入仓库目录：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

脚本使用系统已有的 .NET Framework C# 编译器，不安装 SDK 或库。构建产物在 `.build` 和 `release`，公开安装包不包含开发者的绝对工作目录。若系统缺少所需组件，脚本报错并停止。

主要回归测试：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\core-test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\ui-test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\modern-ui-test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\widget-test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\state-test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\installer-test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\public-release-test.ps1
python -B .\tests\test_mcp.py
```

测试使用 `.build` 内的隔离数据。窗口与组件测试需要可交互的 Windows 桌面，会短暂创建测试窗口。公开版本的 198 项断言与安装集成结果见 [验收记录](docs/VALIDATION.md)。性能采样可运行 `scripts/measure-performance.ps1`；测量方式见 [性能说明](docs/PERFORMANCE.md)。

```text
ToDoList/
├─ assets/     Logo、封面和合成数据截图
├─ docs/       规格、MCP、组件与更新说明
├─ src/        桌面应用、存储、MCP 与安装器
├─ scripts/    构建、图标转换与性能采样
├─ tests/      隔离回归测试
└─ release/    发布说明；安装包通过 GitHub Releases 分发
```

## 当前边界

- 最多 10,000 项任务、1,000 个目标，数据库文件上限 64 MiB；写入会序列化整份数据库。
- 不提供云同步、重复任务、账户体系或跨设备通知。
- 系统通知是否弹出取决于 Windows 设置；计时按绝对截止时间恢复，避免休眠后的逐秒累积误差。
- 桌面宿主兼容性不等于所有 Windows / DPI 组合已经验证。

公开仓库只包含源码、测试与演示资源，不包含本地使用数据或原始开发历史。提交问题前请移除任务内容、凭据和个人路径，参见 [安全报告说明](SECURITY.md)。

Logo 与封面使用绘图工具生成，界面截图来自实际应用，内容为测试夹具。[设计说明](docs/DESIGN.md) · [发布说明](release/RELEASE-NOTES.md) · [MIT License](LICENSE)
