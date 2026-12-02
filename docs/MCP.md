# MCP 连接

ToDoList 提供独立的 `Qing.Mcp.exe`，供本地 stdio MCP 客户端读取和修改任务、目标。服务由客户端按需启动，不要求先打开桌面窗口，也不监听 HTTP 端口。

## 配置

在桌面应用「连接与设置」中复制实际配置。下面使用中性示例路径，需按你的安装位置修改：

```toml
[mcp_servers.qing]
command = 'C:/ToDoList/installed/Qing/Qing.Mcp.exe'
args = ['--data-dir', 'C:/ToDoList/installed/Qing/data']
```

接受 `mcpServers` JSON 的客户端可参考：

```json
{
  "mcpServers": {
    "qing": {
      "command": "C:/ToDoList/installed/Qing/Qing.Mcp.exe",
      "args": ["--data-dir", "C:/ToDoList/installed/Qing/data"]
    }
  }
}
```

配置键 `qing` 和程序文件名保留兼容，服务展示名称为 ToDoList。桌面与 MCP 必须使用同一数据目录；不指定 `--data-dir` 时，各自使用 EXE 所在目录下的 `data`。开发构建与正式安装的默认数据目录通常不同。

ToDoList 仅生成配置文字，不修改用户级客户端配置，也不表示服务已经在客户端启用。添加配置和重新加载连接的方式取决于客户端版本。

## 八个工具

| 工具 | 必填参数 | 可选参数 / 行为 |
| :--- | :--- | :--- |
| `list_tasks` | 无 | `date`、`query`、`completed`、`goal_id`、`limit`、`offset` |
| `add_task` | `title` | `notes`、`date`、`priority`、`goal_id`、`completed` |
| `update_task` | `id`，以及至少一个修改字段 | 与创建任务相同的字段；其余字段保留 |
| `delete_task` | `id` | 删除任务 |
| `list_goals` | 无 | `kind`、`completed`；返回关联任务总数和完成数 |
| `add_goal` | `title` | `kind`、`due_date`、`completed` |
| `update_goal` | `id`，以及至少一个修改字段 | 与创建目标相同的字段 |
| `delete_goal` | `id` | 删除目标并解除任务关联，保留任务 |

- 标题去掉两端空白后须为 1–200 字；备注最多 4,000 字。
- 日期使用实际有效的 `yyyy-MM-dd`。任务默认当天；目标期限可为空。
- 优先级 `1` 高、`2` 中、`3` 低，默认 `2`；目标类型 `short` / `long`，默认 `short`。
- 完成状态使用布尔值。目标 ID 必须存在，空字符串可解除任务关联。
- `query` 匹配标题或备注；任务筛选可组合使用。`limit` 为 1–200，默认 100；`offset` 为 0–10,000，默认 0。
- 未知字段、无效日期、重复 ID、超限数据会被拒绝。ID 使用创建或查询结果中的原值。

以客户端发现的 `tools/list` JSON Schema 为准，定义位于 [Mcp.cs](../src/Mcp.cs)。创建操作不是幂等的；请求后连接中断时，应先查询是否已创建，避免盲目重试。删除工具不会弹出桌面确认框，应由客户端确认用户删除意图。

## 调试协议

输入为 UTF-8，每行一个 JSON-RPC 对象。先初始化，再发送初始化完成通知：

```json
{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"local-client","version":"1.0"}}}
{"jsonrpc":"2.0","method":"notifications/initialized"}
{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}
```

添加一项合成任务的示例：

```json
{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"add_task","arguments":{"title":"整理项目提纲","date":"2027-01-15","priority":2}}}
```

支持的初始化协议版本是 `2025-11-25` 和 `2025-03-26`；其他请求版本会收到服务提出的 `2025-11-25`，客户端自行判断兼容性。当前不提供 HTTP/SSE、resources、prompts 或远程连接。

支持 `initialize`、`notifications/initialized`、`ping`、`tools/list`、`tools/call`。通知无响应；stdin EOF 后退出。stdout 只输出协议消息，错误写入 stderr；单行最多 131,072 字符，不接受批量数组。

## 数据和访问范围

桌面与 MCP 使用同一存储实现，通过跨进程互斥锁、读取最新快照和原子替换避免覆盖并发改动。数据上限为 10,000 项任务、1,000 个目标和 64 MiB；损坏数据不会被静默清空。

MCP 没有额外 API Key 或 OAuth。能够启动服务并访问该目录的客户端具有读写权限。服务本身不联网；客户端可能将工具结果发送给模型服务，请自行检查客户端的数据处理设置。

| 现象 | 排查 |
| :--- | :--- |
| 找不到服务 | 确认 EXE 绝对路径，使用 `Qing.Mcp.exe` 而非桌面程序 |
| 任务与桌面不一致 | 比对两个进程的 `--data-dir` |
| `-32002` | 完成 initialize 和初始化完成通知 |
| `-32700` / `-32600` | 检查 JSON、行分隔、封装和消息大小 |
| 更新失败，核心库被占用 | 断开 MCP 客户端后重试更新 |
