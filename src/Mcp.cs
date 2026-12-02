using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Qing
{
    // On-demand stdio server: no listener, polling loop, SDK runtime, or service installation.
    internal static class McpProgram
    {
        private const int MaxLine = 131072;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = Store.MaximumFileBytes, RecursionLimit = 32 };
        private static Store store;
        private static bool initialized, ready;
        private sealed class RpcException : Exception
        {
            public int Code;
            public RpcException(int code, string message) : base(message) { Code = code; }
        }

        public static int Main(string[] args)
        {
            Console.InputEncoding = new UTF8Encoding(false);
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
                if (args.Length == 2 && args[0] == "--data-dir") directory = Path.GetFullPath(args[1]);
                else if (args.Length != 0) throw new ArgumentException("Usage: Qing.Mcp.exe [--data-dir <directory>]");
                store = new Store(directory);
                while (true)
                {
                    bool oversized;
                    string line = ReadLine(out oversized);
                    if (line == null) break;
                    if (oversized) { Error(null, -32700, "Message exceeds 131072 characters."); continue; }
                    if (System.String.IsNullOrWhiteSpace(line)) continue;
                    Handle(line);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine("ToDoList MCP: " + ex.Message); return 1; }
        }

        private static string ReadLine(out bool oversized)
        {
            oversized = false;
            StringBuilder result = new StringBuilder(256);
            int value;
            while ((value = Console.In.Read()) != -1)
            {
                if (value == '\n') break;
                if (result.Length < MaxLine) result.Append((char)value); else oversized = true;
            }
            return value == -1 && result.Length == 0 && !oversized ? null : result.ToString();
        }

        private static void Handle(string line)
        {
            Dictionary<string, object> request;
            try { request = Json.DeserializeObject(line) as Dictionary<string, object>; }
            catch (Exception) { Error(null, -32700, "Parse error."); return; }
            if (request == null) { Error(null, -32600, "Expected one JSON-RPC object per line; batches are unsupported."); return; }
            object id = request.ContainsKey("id") ? request["id"] : null;
            object version, methodValue;
            if (!request.TryGetValue("jsonrpc", out version) || !(version is string) || (string)version != "2.0" ||
                !request.TryGetValue("method", out methodValue) || !(methodValue is string) ||
                (id != null && !(id is string) && !(id is int) && !(id is long)))
            { Error(null, -32600, "Invalid JSON-RPC request."); return; }
            bool notification = !request.ContainsKey("id");
            string method = (string)methodValue;
            try
            {
                var parameters = new Dictionary<string, object>();
                if (request.ContainsKey("params"))
                {
                    parameters = request["params"] as Dictionary<string, object>;
                    if (parameters == null) throw new RpcException(-32602, "params must be an object.");
                }
                if (notification)
                {
                    if (method == "notifications/initialized" && initialized) ready = true;
                    return;
                }
                object result;
                if (method == "initialize")
                {
                    if (initialized) throw new RpcException(-32600, "Already initialized.");
                    string protocol = String(parameters, "protocolVersion", true);
                    // Explicitly negotiate supported revisions rather than claim future wire compatibility.
                    if (protocol != "2025-03-26" && protocol != "2025-11-25") protocol = "2025-11-25";
                    result = new { protocolVersion = protocol, capabilities = new { tools = new { listChanged = false } }, serverInfo = new { name = "qing", title = "ToDoList", version = typeof(McpProgram).Assembly.GetName().Version.ToString(3) }, instructions = "Local ToDoList tasks and goals. Dates use yyyy-MM-dd. Priority: 1 high, 2 normal, 3 low. Use the same --data-dir as the desktop app." };
                    initialized = true;
                }
                else if (method == "ping") result = new { };
                else
                {
                    if (method != "tools/list" && method != "tools/call") throw new RpcException(-32601, "Method not found.");
                    if (!ready) throw new RpcException(-32002, "Initialize and send notifications/initialized first.");
                    if (method == "tools/list") result = new { tools = Tools() };
                    else
                    {
                        string name = String(parameters, "name", true);
                        Dictionary<string, object> arguments = new Dictionary<string, object>();
                        if (parameters.ContainsKey("arguments"))
                        {
                            arguments = parameters["arguments"] as Dictionary<string, object>;
                            if (arguments == null) throw new RpcException(-32602, "arguments must be an object.");
                        }
                        result = Call(name, arguments);
                    }
                }
                Write(new { jsonrpc = "2.0", id = id, result = result });
            }
            catch (RpcException ex) { if (!notification) Error(id, ex.Code, ex.Message); }
            catch (Exception ex) { if (!notification) Error(id, -32603, "Internal error: " + ex.Message); }
        }

        private static void Write(object value) { Console.Out.WriteLine(Json.Serialize(value)); Console.Out.Flush(); }
        private static void Error(object id, int code, string message) { Write(new { jsonrpc = "2.0", id = id, error = new { code = code, message = message } }); }
        private static object Field(string type, string description) { return new { type = type, description = description }; }
        private static object TextField(int maximum, string description) { return new { type = "string", maxLength = maximum, description = description }; }
        private static object DateField(string description) { return new { type = "string", pattern = "^\\d{4}-\\d{2}-\\d{2}$", description = description }; }
        private static object Tool(string name, string description, Dictionary<string, object> fields, string[] required, bool read, bool destructive)
        {
            return new { name = name, description = description, inputSchema = new { type = "object", properties = fields, required = required, additionalProperties = false }, annotations = new { readOnlyHint = read, destructiveHint = destructive, idempotentHint = read || name.StartsWith("update_"), openWorldHint = false } };
        }
        private static Dictionary<string, object> TaskFields(bool update)
        {
            var fields = new Dictionary<string, object> {
                { "title", TextField(200, "Non-empty task title.") }, { "notes", TextField(4000, "Optional notes.") },
                { "date", DateField("Scheduled local calendar date, yyyy-MM-dd; add defaults to today.") },
                { "priority", new { type = "integer", minimum = 1, maximum = 3, description = "1 high, 2 normal (default), 3 low." } },
                { "goal_id", TextField(36, "Goal ID, or empty string to unlink.") }, { "completed", Field("boolean", "Completion state.") }
            };
            if (update) fields.Add("id", TextField(36, "Task ID."));
            return fields;
        }
        private static Dictionary<string, object> GoalFields(bool update)
        {
            var fields = new Dictionary<string, object> {
                { "title", TextField(200, "Non-empty goal title.") },
                { "kind", new { type = "string", @enum = new string[] { "short", "long" }, description = "short (default) or long." } },
                { "due_date", TextField(10, "yyyy-MM-dd, or empty for no deadline.") },
                { "completed", Field("boolean", "Manually completed state.") }
            };
            if (update) fields.Add("id", TextField(36, "Goal ID."));
            return fields;
        }
        private static object[] Tools()
        {
            return new object[] {
                Tool("list_tasks", "Search local tasks by date, status, goal, or title/notes. Returns a bounded page and total count.", new Dictionary<string, object> {
                    { "date", DateField("Exact scheduled date.") }, { "query", TextField(200, "Case-insensitive title/notes search.") },
                    { "completed", Field("boolean", "Filter completed or incomplete tasks.") }, { "goal_id", TextField(36, "Filter goal; empty string means unlinked.") },
                    { "limit", new { type = "integer", minimum = 1, maximum = 200, description = "Page size; default 100." } },
                    { "offset", new { type = "integer", minimum = 0, maximum = 10000 } }
                }, new string[0], true, false),
                Tool("add_task", "Add a task to the local ToDoList app.", TaskFields(false), new [] { "title" }, false, false),
                Tool("update_task", "Edit or complete a task by ID. Unspecified fields are preserved.", TaskFields(true), new [] { "id" }, false, false),
                Tool("delete_task", "Permanently delete a task by ID. Confirm the user's intent before calling.", new Dictionary<string, object> { { "id", TextField(36, "Task ID.") } }, new [] { "id" }, false, true),
                Tool("list_goals", "List goals and progress from their associated tasks.", new Dictionary<string, object> { { "kind", new { type = "string", @enum = new [] { "short", "long" } } }, { "completed", Field("boolean", "Filter manual completion.") } }, new string[0], true, false),
                Tool("add_goal", "Create a short- or long-term goal.", GoalFields(false), new [] { "title" }, false, false),
                Tool("update_goal", "Update a goal by ID; unspecified fields are preserved.", GoalFields(true), new [] { "id" }, false, false),
                Tool("delete_goal", "Delete a goal and unlink associated tasks; tasks are preserved. Confirm intent before calling.", new Dictionary<string, object> { { "id", TextField(36, "Goal ID.") } }, new [] { "id" }, false, true)
            };
        }

        private static string String(Dictionary<string, object> args, string key, bool required)
        {
            object value;
            if (!args.TryGetValue(key, out value))
            { if (required) throw new RpcException(-32602, "Missing required argument: " + key); return null; }
            if (!(value is string)) throw new RpcException(-32602, key + " must be a string.");
            return (string)value;
        }
        private static int Integer(Dictionary<string, object> args, string key, int fallback, int min, int max)
        {
            object value;
            if (!args.TryGetValue(key, out value)) return fallback;
            if (!(value is int) || (int)value < min || (int)value > max) throw new RpcException(-32602, key + " must be an integer between " + min + " and " + max + ".");
            return (int)value;
        }
        private static bool Boolean(Dictionary<string, object> args, string key)
        { if (!(args[key] is bool)) throw new RpcException(-32602, key + " must be a boolean."); return (bool)args[key]; }
        private static void Allowed(Dictionary<string, object> args, params string[] keys)
        { foreach (string key in args.Keys) if (!keys.Contains(key)) throw new RpcException(-32602, "Unknown argument: " + key); }
        private static string Text(Dictionary<string, object> args, string key, int max, bool required)
        {
            string value = String(args, key, required);
            if (value != null && value.Length > max) throw new RpcException(-32602, key + " exceeds " + max + " characters.");
            return value;
        }
        private static object TaskView(TaskItem task)
        { return new { id = task.Id, title = task.Title, notes = task.Notes, date = task.Date, priority = task.Priority, goal_id = task.GoalId, completed = task.Completed, created_at = task.CreatedAt }; }
        private static object GoalView(GoalItem goal, AppData data)
        { var tasks = data.Tasks.Where(t => t.GoalId == goal.Id).ToList(); return new { id = goal.Id, title = goal.Title, kind = goal.Kind, due_date = goal.DueDate, completed = goal.Completed, total_tasks = tasks.Count, completed_tasks = tasks.Count(t => t.Completed) }; }
        private static void ApplyTask(TaskItem task, Dictionary<string, object> args)
        {
            if (args.ContainsKey("title")) task.Title = Text(args, "title", 200, true).Trim();
            if (args.ContainsKey("notes")) task.Notes = Text(args, "notes", 4000, true);
            if (args.ContainsKey("date")) task.Date = String(args, "date", true);
            if (args.ContainsKey("priority")) task.Priority = Integer(args, "priority", 2, 1, 3);
            if (args.ContainsKey("goal_id")) task.GoalId = Text(args, "goal_id", 36, true);
            if (args.ContainsKey("completed")) task.Completed = Boolean(args, "completed");
        }
        private static void ApplyGoal(GoalItem goal, Dictionary<string, object> args)
        {
            if (args.ContainsKey("title")) goal.Title = Text(args, "title", 200, true).Trim();
            if (args.ContainsKey("kind")) goal.Kind = String(args, "kind", true);
            if (args.ContainsKey("due_date")) goal.DueDate = Text(args, "due_date", 10, true);
            if (args.ContainsKey("completed")) goal.Completed = Boolean(args, "completed");
        }

        private static object Call(string name, Dictionary<string, object> args)
        {
            if (!new [] { "list_tasks", "add_task", "update_task", "delete_task", "list_goals", "add_goal", "update_goal", "delete_goal" }.Contains(name))
                throw new RpcException(-32602, "Unknown tool: " + name);
            try
            {
                object result = null;
                if (name == "list_tasks")
                {
                    Allowed(args, "date", "query", "completed", "goal_id", "limit", "offset");
                    string date = String(args, "date", false), query = Text(args, "query", 200, false), goal = Text(args, "goal_id", 36, false);
                    if (date != null) Store.ValidateDate(date, "date", false);
                    int limit = Integer(args, "limit", 100, 1, 200), offset = Integer(args, "offset", 0, 0, 10000);
                    bool completed = args.ContainsKey("completed") && Boolean(args, "completed");
                    IEnumerable<TaskItem> tasks = store.Read().Tasks;
                    if (date != null) tasks = tasks.Where(t => t.Date == date);
                    if (query != null) tasks = tasks.Where(t => t.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 || (t.Notes ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (goal != null) tasks = tasks.Where(t => (t.GoalId ?? "") == goal);
                    if (args.ContainsKey("completed")) tasks = tasks.Where(t => t.Completed == completed);
                    var selected = tasks.OrderByDescending(t => t.Date).ThenBy(t => t.Priority).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id).ToList();
                    result = new { total = selected.Count, offset = offset, tasks = selected.Skip(offset).Take(limit).Select(TaskView).ToArray() };
                }
                else if (name == "list_goals")
                {
                    Allowed(args, "kind", "completed");
                    string kind = String(args, "kind", false);
                    if (kind != null && kind != "short" && kind != "long") throw new RpcException(-32602, "kind must be short or long.");
                    bool completed = args.ContainsKey("completed") && Boolean(args, "completed");
                    AppData data = store.Read();
                    var goals = data.Goals.Where(g => (kind == null || g.Kind == kind) && (!args.ContainsKey("completed") || g.Completed == completed));
                    result = new { goals = goals.Select(g => GoalView(g, data)).ToArray() };
                }
                else if (name == "add_task" || name == "update_task")
                {
                    if (name == "add_task") Allowed(args, "title", "notes", "date", "priority", "goal_id", "completed");
                    else Allowed(args, "id", "title", "notes", "date", "priority", "goal_id", "completed");
                    bool adding = name == "add_task";
                    string id = adding ? null : Text(args, "id", 36, true);
                    if (adding) Text(args, "title", 200, true);
                    else if (args.Count < 2) throw new RpcException(-32602, "Provide at least one field to update.");
                    store.Mutate(delegate(AppData data)
                    {
                        TaskItem task = adding ? new TaskItem() : data.Tasks.FirstOrDefault(t => t.Id == id);
                        if (task == null) throw new ArgumentException("Task ID was not found.");
                        ApplyTask(task, args);
                        if (adding) data.Tasks.Add(task);
                        result = new { task = TaskView(task) };
                    });
                }
                else if (name == "add_goal" || name == "update_goal")
                {
                    if (name == "add_goal") Allowed(args, "title", "kind", "due_date", "completed");
                    else Allowed(args, "id", "title", "kind", "due_date", "completed");
                    bool adding = name == "add_goal";
                    string id = adding ? null : Text(args, "id", 36, true);
                    if (adding) Text(args, "title", 200, true);
                    else if (args.Count < 2) throw new RpcException(-32602, "Provide at least one field to update.");
                    store.Mutate(delegate(AppData data)
                    {
                        GoalItem goal = adding ? new GoalItem() : data.Goals.FirstOrDefault(g => g.Id == id);
                        if (goal == null) throw new ArgumentException("Goal ID was not found.");
                        ApplyGoal(goal, args);
                        if (adding) data.Goals.Add(goal);
                        result = new { goal = GoalView(goal, data) };
                    });
                }
                else
                {
                    Allowed(args, "id");
                    string id = Text(args, "id", 36, true);
                    store.Mutate(delegate(AppData data)
                    {
                        if (name == "delete_task")
                        { if (data.Tasks.RemoveAll(t => t.Id == id) == 0) throw new ArgumentException("Task ID was not found."); }
                        else
                        {
                            if (data.Goals.RemoveAll(g => g.Id == id) == 0) throw new ArgumentException("Goal ID was not found.");
                            foreach (TaskItem task in data.Tasks.Where(t => t.GoalId == id)) task.GoalId = "";
                        }
                    });
                    result = new { deleted = id };
                }
                return new { content = new [] { new { type = "text", text = Json.Serialize(result) } }, structuredContent = result, isError = false };
            }
            catch (RpcException) { throw; }
            catch (Exception ex)
            { return new { content = new [] { new { type = "text", text = ex.Message } }, isError = true }; }
        }
    }
}
