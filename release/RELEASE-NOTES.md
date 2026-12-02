# ToDoList 1.1.2

首个公开发布版本。

- 白灰、紫色与珊瑚色原生桌面界面，统一清单 Logo、任务表单与中文月历。
- 支持任务增删改查、日期回顾、长短期目标、番茄钟和倒计时。
- 桌面待办附着 Explorer 桌面层，独立计时器可选置顶；托盘后台与计时状态恢复。
- 提供八个本地 stdio MCP 工具，可连接支持 MCP 的客户端。
- 安装器在运行时确定工作目录，公开包不嵌入开发环境路径；保留原子替换、数据保存和更新失败回滚。
- 公开源码使用独立的发布历史，排除个人提交信息、真实任务、备份和本机环境报告。

## 下载

从 [GitHub Releases](https://github.com/Yichesir/ToDoList/releases/latest) 获取 `ToDoList-1.1.2-Setup.exe` 与 `SHA256SUMS.txt`。将安装包放入可写文件夹后运行，默认安装到其旁边的 `installed\Qing`，启动其中的 `Qing.exe`。

需要 Windows 10/11 和 .NET Framework 4.8。安装包未签名，不安装系统级运行环境，也不修改注册表或 PATH。更新需短暂重启；桌面 Shell 与混合 DPI 兼容性仍需更多环境验证。
