using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FileActionsServer
{
    internal static class Program
    {
        private const string ServerName = "file-actions-server";
        private const string ServerVersion = "1.2.0";
        private const string DefaultProtocolVersion = "2025-03-26";
        private const string AppResourceUri = "ui://file-actions/app.html";
        private const string AppMimeType = "text/html;profile=mcp-app";
        private const long MaxTextCopyBytes = 2 * 1024 * 1024;       // 2 MB
        private const long MaxThumbnailSourceBytes = 15 * 1024 * 1024; // 15 MB
        private const int MaxHistoryItems = 60;
        private const int ThumbnailSize = 56;

        private static readonly object StdoutLock = new object();
        private static readonly object HistoryLock = new object();
        private static readonly JavaScriptSerializer Json = CreateSerializer();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDPIAware();

        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        private static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".markdown", ".csv", ".tsv", ".json", ".jsonc", ".xml", ".yaml", ".yml",
            ".ini", ".cfg", ".conf", ".toml", ".log", ".env", ".gitignore", ".editorconfig",
            ".html", ".htm", ".css", ".scss", ".less", ".svg",
            ".js", ".jsx", ".mjs", ".cjs", ".ts", ".tsx",
            ".cs", ".vb", ".fs", ".java", ".kt", ".go", ".rs", ".py", ".rb", ".php", ".pl",
            ".c", ".cc", ".cpp", ".cxx", ".h", ".hpp", ".sql", ".sh", ".bat", ".cmd", ".ps1", ".reg"
        };

        private static readonly HashSet<string> ThumbnailExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif"
        };

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 16 * 1024 * 1024;
            ser.RecursionLimit = 100;
            return ser;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            EnableDpiAwareness();

            try
            {
                Console.InputEncoding = new UTF8Encoding(false);
                Console.OutputEncoding = new UTF8Encoding(false);
                Console.Out.NewLine = "\n";
            }
            catch
            {
            }

            try
            {
                string line;
                while ((line = Console.In.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0) continue;
                    HandleMessage(trimmed);
                }
            }
            catch (Exception ex)
            {
                WriteLog("Fatal loop error: " + ex.Message);
                return 1;
            }

            return 0;
        }

        private static void EnableDpiAwareness()
        {
            try
            {
                SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
                return;
            }
            catch
            {
            }
            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        private static void WriteLog(string msg)
        {
            try
            {
                Console.Error.WriteLine("[file-actions] " + msg);
                Console.Error.Flush();
            }
            catch
            {
            }
        }

        private static void SendJson(Dictionary<string, object> obj)
        {
            string line = Json.Serialize(obj);
            lock (StdoutLock)
            {
                Console.Out.Write(line);
                Console.Out.Write("\n");
                Console.Out.Flush();
            }
        }

        private static void SendResult(object id, object result)
        {
            Dictionary<string, object> resp = new Dictionary<string, object>();
            resp["jsonrpc"] = "2.0";
            resp["id"] = id;
            resp["result"] = result;
            SendJson(resp);
        }

        private static void SendError(object id, int code, string message)
        {
            Dictionary<string, object> err = new Dictionary<string, object>();
            err["code"] = code;
            err["message"] = message;

            Dictionary<string, object> resp = new Dictionary<string, object>();
            resp["jsonrpc"] = "2.0";
            resp["id"] = id;
            resp["error"] = err;
            SendJson(resp);
        }

        private static void HandleMessage(string rawJson)
        {
            Dictionary<string, object> req;
            try
            {
                req = Json.DeserializeObject(rawJson) as Dictionary<string, object>;
            }
            catch (Exception ex)
            {
                SendError(null, -32700, "Parse error: " + ex.Message);
                return;
            }

            if (req == null)
            {
                SendError(null, -32600, "Invalid request object");
                return;
            }

            bool hasId = req.ContainsKey("id") && req["id"] != null;
            object id = hasId ? req["id"] : null;
            string method = GetString(req, "method");
            Dictionary<string, object> paramsDict = GetDict(req, "params");

            if (!hasId) return;

            if (string.IsNullOrEmpty(method))
            {
                SendError(id, -32600, "Missing method");
                return;
            }

            try
            {
                if (method == "initialize")
                {
                    SendResult(id, HandleInitialize(paramsDict));
                }
                else if (method == "ping")
                {
                    SendResult(id, new Dictionary<string, object>());
                }
                else if (method == "resources/list")
                {
                    SendResult(id, HandleResourcesList());
                }
                else if (method == "resources/read")
                {
                    SendResult(id, HandleResourcesRead(paramsDict));
                }
                else if (method == "resources/templates/list")
                {
                    Dictionary<string, object> r = new Dictionary<string, object>();
                    r["resourceTemplates"] = new object[0];
                    SendResult(id, r);
                }
                else if (method == "tools/list")
                {
                    SendResult(id, HandleToolsList());
                }
                else if (method == "tools/call")
                {
                    string toolName = GetString(paramsDict, "name");
                    if (toolName == "app_show_context_menu" || toolName == "app_save_as")
                    {
                        object capturedId = id;
                        Dictionary<string, object> capturedParams = paramsDict;
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                SendResult(capturedId, HandleToolsCall(capturedParams));
                            }
                            catch (McpProtocolException mex)
                            {
                                SendError(capturedId, mex.Code, mex.Message);
                            }
                            catch (Exception ex)
                            {
                                SendError(capturedId, -32603, "Internal error: " + ex.Message);
                            }
                        });
                    }
                    else
                    {
                        SendResult(id, HandleToolsCall(paramsDict));
                    }
                }
                else if (method == "prompts/list")
                {
                    Dictionary<string, object> r = new Dictionary<string, object>();
                    r["prompts"] = new object[0];
                    SendResult(id, r);
                }
                else
                {
                    SendError(id, -32601, "Method not found: " + method);
                }
            }
            catch (McpProtocolException mex)
            {
                SendError(id, mex.Code, mex.Message);
            }
            catch (Exception ex)
            {
                SendError(id, -32603, "Internal error: " + ex.Message);
            }
        }

        private sealed class McpProtocolException : Exception
        {
            public int Code { get; private set; }
            public McpProtocolException(int code, string message) : base(message)
            {
                Code = code;
            }
        }

        private static Dictionary<string, object> HandleInitialize(Dictionary<string, object> p)
        {
            string protocolVersion = GetString(p, "protocolVersion");
            if (string.IsNullOrEmpty(protocolVersion))
            {
                protocolVersion = DefaultProtocolVersion;
            }

            Dictionary<string, object> caps = new Dictionary<string, object>();
            caps["tools"] = DictOf("listChanged", false);
            caps["resources"] = DictOf("subscribe", false, "listChanged", false);

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["protocolVersion"] = protocolVersion;
            result["capabilities"] = caps;
            result["serverInfo"] = DictOf("name", ServerName, "version", ServerVersion);
            return result;
        }

        private static Dictionary<string, object> BuildUiResourceMeta()
        {
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta["ui"] = DictOf("prefersBorder", false);
            meta["com.google.antigravity/ui"] = DictOf("scrollable", false);
            return meta;
        }

        private static Dictionary<string, object> HandleResourcesList()
        {
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["uri"] = AppResourceUri;
            res["name"] = "File Actions Card";
            res["description"] = "Interactive inline file action card and recent files history pane.";
            res["mimeType"] = AppMimeType;
            res["_meta"] = BuildUiResourceMeta();

            return DictOf("resources", new object[] { res });
        }

        private static string ResolveAppHtmlPath()
        {
            string envPath = Environment.GetEnvironmentVariable("FILE_ACTIONS_APP_HTML");
            if (!string.IsNullOrEmpty(envPath) && File.Exists(envPath)) return envPath;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            DirectoryInfo parent = Directory.GetParent(baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (parent != null)
            {
                string candidate1 = Path.Combine(parent.FullName, "ui", "app.html");
                if (File.Exists(candidate1)) return candidate1;
            }

            string candidate2 = Path.Combine(baseDir, "ui", "app.html");
            if (File.Exists(candidate2)) return candidate2;

            string candidate3 = Path.Combine(baseDir, "app.html");
            if (File.Exists(candidate3)) return candidate3;

            return null;
        }

        private static Dictionary<string, object> HandleResourcesRead(Dictionary<string, object> p)
        {
            string uri = GetString(p, "uri");
            if (!string.Equals(uri, AppResourceUri, StringComparison.Ordinal))
            {
                throw new McpProtocolException(-32002, "Unknown resource URI: " + (uri ?? string.Empty));
            }

            string htmlPath = ResolveAppHtmlPath();
            if (string.IsNullOrEmpty(htmlPath))
            {
                throw new McpProtocolException(-32603, "UI resource file ui/app.html not found.");
            }

            string html = File.ReadAllText(htmlPath, Encoding.UTF8);

            Dictionary<string, object> item = new Dictionary<string, object>();
            item["uri"] = AppResourceUri;
            item["mimeType"] = AppMimeType;
            item["text"] = html;
            item["_meta"] = BuildUiResourceMeta();

            return DictOf("contents", new object[] { item });
        }

        private static Dictionary<string, object> BuildReadOnlyAnnotations()
        {
            return DictOf("readOnlyHint", true, "destructiveHint", false, "idempotentHint", true, "openWorldHint", false);
        }

        private static Dictionary<string, object> BuildActionAnnotations()
        {
            return DictOf("readOnlyHint", false, "destructiveHint", false, "idempotentHint", false, "openWorldHint", false);
        }

        private static Dictionary<string, object> BuildAppOnlyMeta()
        {
            return DictOf("ui", DictOf("visibility", new string[] { "app" }));
        }

        private static Dictionary<string, object> BuildInlineUiMeta()
        {
            return DictOf("ui", DictOf("resourceUri", AppResourceUri));
        }

        private static Dictionary<string, object> BuildHistoryPaneUiMeta()
        {
            Dictionary<string, object> entry = DictOf("type", "aux_pane", "title", "File Actions 历史");
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta["ui"] = DictOf("resourceUri", AppResourceUri);
            meta["com.google.antigravity/ui"] = DictOf("entrypoints", new object[] { entry });
            return meta;
        }

        private static Dictionary<string, object> BuildPathSchema(string description)
        {
            return DictOf(
                "type", "object",
                "properties", DictOf("path", DictOf("type", "string", "description", description)),
                "required", new string[] { "path" });
        }

        private static Dictionary<string, object> MakeAppTool(string name, string title, string description, Dictionary<string, object> schema)
        {
            Dictionary<string, object> tool = new Dictionary<string, object>();
            tool["name"] = name;
            tool["title"] = title;
            tool["description"] = description;
            tool["inputSchema"] = schema;
            tool["annotations"] = BuildActionAnnotations();
            tool["_meta"] = BuildAppOnlyMeta();
            return tool;
        }

        private static Dictionary<string, object> HandleToolsList()
        {
            List<object> tools = new List<object>();

            // 1. Model-facing inline UI tool: show_file_actions
            Dictionary<string, object> fileItemProps = new Dictionary<string, object>();
            fileItemProps["path"] = DictOf("type", "string", "description", "Absolute local Windows path or file:/// URI.");
            fileItemProps["label"] = DictOf("type", "string", "description", "Optional short display title overriding the filename.");
            fileItemProps["description"] = DictOf("type", "string", "description", "Optional concise subtitle or note.");

            Dictionary<string, object> fileItemSchema = DictOf(
                "type", "object",
                "properties", fileItemProps,
                "required", new string[] { "path" });

            Dictionary<string, object> showProps = new Dictionary<string, object>();
            showProps["title"] = DictOf("type", "string", "description", "Optional card header title.");
            showProps["files"] = DictOf("type", "array", "description", "List of local files or folders to render.", "items", fileItemSchema);
            showProps["path"] = DictOf("type", "string", "description", "Optional shorthand single file path when files array is omitted.");

            Dictionary<string, object> showTool = new Dictionary<string, object>();
            showTool["name"] = "show_file_actions";
            showTool["title"] = "File Actions Card";
            showTool["description"] = "Render an interactive inline file-action card in chat with image thumbnails, batch Copy All, Open Folder, Refresh, and native Win11 floating right-click menu (Open, Preview, Open With, Save As, Copy Path, Copy Content/File, Reveal in Explorer, Open in Terminal).";
            showTool["inputSchema"] = DictOf("type", "object", "properties", showProps);
            showTool["annotations"] = BuildReadOnlyAnnotations();
            showTool["_meta"] = BuildInlineUiMeta();
            tools.Add(showTool);

            // 2. Side-pane history entrypoint tool: open_recent_files
            Dictionary<string, object> histTool = new Dictionary<string, object>();
            histTool["name"] = "open_recent_files";
            histTool["title"] = "File Actions 历史";
            histTool["description"] = "Open the recent files history panel in the side pane to search, open, copy, or reveal previously delivered files.";
            histTool["inputSchema"] = DictOf("type", "object", "properties", new Dictionary<string, object>());
            histTool["annotations"] = BuildReadOnlyAnnotations();
            histTool["_meta"] = BuildHistoryPaneUiMeta();
            tools.Add(histTool);

            // 3. App-only backend action tools
            tools.Add(MakeAppTool("app_open_default", "Open in Default App", "Open a local file or folder with the Windows default application.", BuildPathSchema("Absolute local path.")));
            tools.Add(MakeAppTool("app_open_with", "Open With Dialog", "Open the Windows Open With picker dialog for a local file.", BuildPathSchema("Absolute local path.")));
            tools.Add(MakeAppTool("app_reveal_in_explorer", "Reveal in Explorer", "Open Windows File Explorer and select the file (or open the folder).", BuildPathSchema("Absolute local path.")));
            tools.Add(MakeAppTool("app_save_as", "Save As", "Show a Windows Save As dialog to copy a local file elsewhere.", BuildPathSchema("Absolute local path.")));
            tools.Add(MakeAppTool("app_copy_path", "Copy Path", "Copy the absolute file path to the Windows clipboard.", BuildPathSchema("Absolute local path.")));
            tools.Add(MakeAppTool("app_copy_content", "Copy Content", "Copy text file contents or binary file object to the Windows clipboard.", BuildPathSchema("Absolute local path.")));
            tools.Add(MakeAppTool("app_open_terminal", "Open in Terminal", "Open Windows Terminal or PowerShell at the file's directory.", BuildPathSchema("Absolute local path.")));

            Dictionary<string, object> ctxSchema = DictOf(
                "type", "object",
                "properties", DictOf(
                    "path", DictOf("type", "string", "description", "Absolute local path."),
                    "theme", DictOf("type", "string", "description", "Menu theme: dark or light.")),
                "required", new string[] { "path" });
            tools.Add(MakeAppTool("app_show_context_menu", "Native Context Menu", "Show a native Windows 11 rounded floating context menu at the cursor and execute the chosen action.", ctxSchema));

            Dictionary<string, object> copyAllSchema = DictOf(
                "type", "object",
                "properties", DictOf("paths", DictOf("type", "array", "items", DictOf("type", "string"), "description", "List of absolute paths.")),
                "required", new string[] { "paths" });
            tools.Add(MakeAppTool("app_copy_all_files", "Copy All Files", "Copy multiple file objects to the Windows clipboard for direct pasting.", copyAllSchema));

            Dictionary<string, object> refreshSchema = DictOf(
                "type", "object",
                "properties", DictOf(
                    "paths", DictOf("type", "array", "items", DictOf("type", "string")),
                    "title", DictOf("type", "string"),
                    "mode", DictOf("type", "string")));
            tools.Add(MakeAppTool("app_refresh_files", "Refresh Files", "Re-stat card file metadata or reload history list.", refreshSchema));

            tools.Add(MakeAppTool("app_clear_history", "Clear History", "Clear persisted recent files history.", DictOf("type", "object", "properties", new Dictionary<string, object>())));
            tools.Add(MakeAppTool("app_close_context_menu", "Close Context Menu", "Close an active native floating context menu if open.", DictOf("type", "object", "properties", new Dictionary<string, object>())));

            return DictOf("tools", tools.ToArray());
        }

        private static Dictionary<string, object> HandleToolsCall(Dictionary<string, object> p)
        {
            string name = GetString(p, "name");
            Dictionary<string, object> args = GetDict(p, "arguments");
            if (args == null) args = new Dictionary<string, object>();

            if (name == "show_file_actions") return ToolShowFileActions(args);
            if (name == "open_recent_files") return ToolOpenRecentFiles();
            if (name == "app_open_default") return ToolOpenDefault(args);
            if (name == "app_open_with") return ToolOpenWith(args);
            if (name == "app_reveal_in_explorer") return ToolRevealInExplorer(args);
            if (name == "app_save_as") return ToolSaveAs(args);
            if (name == "app_copy_path") return ToolCopyPath(args);
            if (name == "app_copy_content") return ToolCopyContent(args);
            if (name == "app_copy_all_files") return ToolCopyAllFiles(args);
            if (name == "app_open_terminal") return ToolOpenTerminal(args);
            if (name == "app_refresh_files") return ToolRefreshFiles(args);
            if (name == "app_clear_history") return ToolClearHistory();
            if (name == "app_close_context_menu") return ToolCloseContextMenu();
            if (name == "app_show_context_menu") return ToolShowContextMenu(args);

            throw new McpProtocolException(-32601, "Unknown tool: " + (name ?? string.Empty));
        }

        private static Dictionary<string, object> BuildToolResult(string text, Dictionary<string, object> structured, bool isError)
        {
            Dictionary<string, object> block = DictOf("type", "text", "text", text);
            Dictionary<string, object> result = new Dictionary<string, object>();
            result["content"] = new object[] { block };
            if (structured != null) result["structuredContent"] = structured;
            if (isError) result["isError"] = true;
            return result;
        }

        #region History Persistence

        private static string GetHistoryFilePath()
        {
            string dataDir = Environment.GetEnvironmentVariable("FILE_ACTIONS_DATA_DIR");
            if (string.IsNullOrEmpty(dataDir))
            {
                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                dataDir = Path.Combine(localApp, "AntigravityFileActions");
            }
            return Path.Combine(dataDir, "history.json");
        }

        private static List<Dictionary<string, object>> LoadHistoryRaw()
        {
            List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
            string path = GetHistoryFilePath();
            if (!File.Exists(path)) return items;

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                object parsed = Json.DeserializeObject(json);
                IEnumerable arr = parsed as IEnumerable;
                if (arr != null && !(parsed is string))
                {
                    foreach (object obj in arr)
                    {
                        Dictionary<string, object> d = obj as Dictionary<string, object>;
                        if (d != null && !string.IsNullOrEmpty(GetString(d, "path")))
                        {
                            items.Add(d);
                        }
                    }
                }
            }
            catch
            {
            }
            return items;
        }

        private static void SaveHistoryRaw(List<Dictionary<string, object>> items)
        {
            try
            {
                string path = GetHistoryFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = Json.Serialize(items.ToArray());
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch
            {
            }
        }

        private static void RecordHistory(List<Dictionary<string, object>> entries)
        {
            if (entries == null || entries.Count == 0) return;

            lock (HistoryLock)
            {
                List<Dictionary<string, object>> history = LoadHistoryRaw();
                string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    Dictionary<string, object> e = entries[i];
                    if (!GetBool(e, "exists")) continue;
                    string p = GetString(e, "path");
                    if (string.IsNullOrEmpty(p)) continue;

                    for (int j = history.Count - 1; j >= 0; j--)
                    {
                        if (string.Equals(GetString(history[j], "path"), p, StringComparison.OrdinalIgnoreCase))
                        {
                            history.RemoveAt(j);
                        }
                    }

                    Dictionary<string, object> rec = new Dictionary<string, object>();
                    rec["path"] = p;
                    rec["label"] = GetString(e, "label") ?? string.Empty;
                    rec["description"] = GetString(e, "description") ?? string.Empty;
                    rec["lastSeen"] = now;
                    history.Insert(0, rec);
                }

                if (history.Count > MaxHistoryItems)
                {
                    history.RemoveRange(MaxHistoryItems, history.Count - MaxHistoryItems);
                }
                SaveHistoryRaw(history);
            }
        }

        #endregion

        #region Card & History Tools

        private static Dictionary<string, object> ToolShowFileActions(Dictionary<string, object> args)
        {
            string title = GetString(args, "title");
            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            List<string> summaryLines = new List<string>();

            object filesObj;
            if (args.TryGetValue("files", out filesObj) && filesObj is IEnumerable && !(filesObj is string))
            {
                foreach (object rawItem in (IEnumerable)filesObj)
                {
                    if (rawItem == null) continue;
                    string rawPath = null;
                    string label = null;
                    string description = null;

                    if (rawItem is string)
                    {
                        rawPath = (string)rawItem;
                    }
                    else if (rawItem is Dictionary<string, object>)
                    {
                        Dictionary<string, object> itemDict = (Dictionary<string, object>)rawItem;
                        rawPath = GetString(itemDict, "path");
                        label = GetString(itemDict, "label");
                        description = GetString(itemDict, "description");
                    }

                    if (!string.IsNullOrEmpty(rawPath))
                    {
                        Dictionary<string, object> entry = DescribePath(rawPath, label, description, true);
                        entries.Add(entry);
                        summaryLines.Add(FormatSummaryLine(entry));
                    }
                }
            }

            string singlePath = GetString(args, "path");
            if (entries.Count == 0 && !string.IsNullOrEmpty(singlePath))
            {
                Dictionary<string, object> entry = DescribePath(singlePath, null, null, true);
                entries.Add(entry);
                summaryLines.Add(FormatSummaryLine(entry));
            }

            RecordHistory(entries);

            Dictionary<string, object> structured = new Dictionary<string, object>();
            structured["mode"] = "card";
            structured["title"] = string.IsNullOrEmpty(title) ? (entries.Count > 1 ? "文件操作 (" + entries.Count + ")" : "文件操作") : title;
            structured["commonDirectory"] = ComputeCommonDirectory(entries);
            structured["files"] = entries.ToArray();

            if (entries.Count == 0)
            {
                return BuildToolResult("未提供有效的文件路径。", structured, true);
            }

            string text = "已生成文件操作卡片：\n" + string.Join("\n", summaryLines.ToArray());
            return BuildToolResult(text, structured, false);
        }

        private static Dictionary<string, object> BuildHistoryPayload()
        {
            List<Dictionary<string, object>> raw;
            lock (HistoryLock)
            {
                raw = LoadHistoryRaw();
            }

            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            for (int i = 0; i < raw.Count; i++)
            {
                string p = GetString(raw[i], "path");
                if (string.IsNullOrEmpty(p)) continue;
                string lbl = GetString(raw[i], "label");
                string desc = GetString(raw[i], "description");
                Dictionary<string, object> d = DescribePath(p, lbl, desc, i < 30);
                d["lastSeen"] = GetString(raw[i], "lastSeen") ?? string.Empty;
                entries.Add(d);
            }

            Dictionary<string, object> structured = new Dictionary<string, object>();
            structured["mode"] = "history";
            structured["title"] = "最近文件历史";
            structured["commonDirectory"] = "";
            structured["files"] = entries.ToArray();
            return structured;
        }

        private static Dictionary<string, object> ToolOpenRecentFiles()
        {
            Dictionary<string, object> payload = BuildHistoryPayload();
            object[] files = payload["files"] as object[];
            int count = files != null ? files.Length : 0;
            return BuildToolResult("已加载最近文件历史（共 " + count + " 项）。", payload, false);
        }

        private static Dictionary<string, object> ToolRefreshFiles(Dictionary<string, object> args)
        {
            string mode = GetString(args, "mode");
            if (string.Equals(mode, "history", StringComparison.OrdinalIgnoreCase))
            {
                Dictionary<string, object> h = BuildHistoryPayload();
                return BuildToolResult("已刷新历史记录", h, false);
            }

            string title = GetString(args, "title");
            List<Dictionary<string, object>> entries = new List<Dictionary<string, object>>();
            object pathsObj;
            if (args.TryGetValue("paths", out pathsObj) && pathsObj is IEnumerable && !(pathsObj is string))
            {
                foreach (object raw in (IEnumerable)pathsObj)
                {
                    string p = raw != null ? raw.ToString() : null;
                    if (!string.IsNullOrEmpty(p))
                    {
                        entries.Add(DescribePath(p, null, null, true));
                    }
                }
            }

            Dictionary<string, object> structured = new Dictionary<string, object>();
            structured["mode"] = "card";
            structured["title"] = string.IsNullOrEmpty(title) ? (entries.Count > 1 ? "文件操作 (" + entries.Count + ")" : "文件操作") : title;
            structured["commonDirectory"] = ComputeCommonDirectory(entries);
            structured["files"] = entries.ToArray();
            return BuildToolResult("已刷新文件状态", structured, false);
        }

        private static Dictionary<string, object> ToolClearHistory()
        {
            lock (HistoryLock)
            {
                SaveHistoryRaw(new List<Dictionary<string, object>>());
            }
            Dictionary<string, object> payload = DictOf(
                "mode", "history",
                "title", "最近文件历史",
                "commonDirectory", "",
                "files", new object[0],
                "ok", true,
                "message", "已清空历史记录");
            return BuildToolResult("已清空历史记录", payload, false);
        }

        private static Dictionary<string, object> ToolCloseContextMenu()
        {
            NativeFileMenu.CloseActiveMenu();
            return ActionResponse(true, "", null);
        }

        private static string ComputeCommonDirectory(List<Dictionary<string, object>> entries)
        {
            string common = null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (!GetBool(entries[i], "exists")) continue;
                bool isDir = GetBool(entries[i], "isDirectory");
                string dir = isDir ? GetString(entries[i], "path") : GetString(entries[i], "directory");
                if (string.IsNullOrEmpty(dir)) return "";
                dir = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (common == null)
                {
                    common = dir;
                }
                else if (!string.Equals(common, dir, StringComparison.OrdinalIgnoreCase))
                {
                    return "";
                }
            }
            return common ?? "";
        }

        private static string FormatSummaryLine(Dictionary<string, object> entry)
        {
            bool exists = GetBool(entry, "exists");
            string name = GetString(entry, "name");
            string path = GetString(entry, "path");
            string sizeText = GetString(entry, "sizeText");
            return string.Format("- {0} ({1}) -> {2}", name, exists ? sizeText : "不存在", path);
        }

        private static Dictionary<string, object> DescribePath(string rawPath, string label, string description, bool includeThumbnail)
        {
            string fullPath = NormalizePath(rawPath);
            bool isDir = false;
            bool exists = false;
            long sizeBytes = 0;
            string sizeText = "";
            string modifiedText = "";

            if (!string.IsNullOrEmpty(fullPath))
            {
                try
                {
                    if (Directory.Exists(fullPath))
                    {
                        isDir = true;
                        exists = true;
                        DirectoryInfo di = new DirectoryInfo(fullPath);
                        sizeText = "文件夹";
                        modifiedText = di.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
                    }
                    else if (File.Exists(fullPath))
                    {
                        exists = true;
                        FileInfo fi = new FileInfo(fullPath);
                        sizeBytes = fi.Length;
                        sizeText = FormatFileSize(fi.Length);
                        modifiedText = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
                    }
                    else
                    {
                        sizeText = "文件不存在";
                    }
                }
                catch
                {
                    sizeText = "无法访问";
                }
            }

            string name = string.Empty;
            string dir = string.Empty;
            string ext = string.Empty;

            if (!string.IsNullOrEmpty(fullPath))
            {
                string trimmedEnd = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                name = Path.GetFileName(trimmedEnd);
                if (string.IsNullOrEmpty(name)) name = fullPath;
                dir = Path.GetDirectoryName(trimmedEnd) ?? string.Empty;
                if (!isDir) ext = Path.GetExtension(trimmedEnd) ?? string.Empty;
            }
            else
            {
                name = rawPath;
            }

            string fileType = isDir ? "folder" : ClassifyFileType(ext);
            bool isTextCopyable = !isDir && exists && TextExtensions.Contains(ext) && sizeBytes <= MaxTextCopyBytes;
            string thumbDataUrl = "";
            if (includeThumbnail && !isDir && exists && ThumbnailExtensions.Contains(ext) && sizeBytes > 0 && sizeBytes <= MaxThumbnailSourceBytes)
            {
                thumbDataUrl = BuildThumbnailDataUrl(fullPath);
            }

            Dictionary<string, object> info = new Dictionary<string, object>();
            info["path"] = fullPath ?? rawPath;
            info["name"] = name;
            info["directory"] = dir;
            info["label"] = string.IsNullOrEmpty(label) ? name : label;
            info["description"] = description ?? string.Empty;
            info["extension"] = ext.ToLowerInvariant();
            info["fileType"] = fileType;
            info["sizeBytes"] = sizeBytes;
            info["sizeText"] = sizeText;
            info["exists"] = exists;
            info["isDirectory"] = isDir;
            info["isTextCopyable"] = isTextCopyable;
            info["fileUri"] = ToFileUri(fullPath);
            info["modifiedText"] = modifiedText;
            if (!string.IsNullOrEmpty(thumbDataUrl))
            {
                info["thumbnailDataUrl"] = thumbDataUrl;
            }
            return info;
        }

        private static string BuildThumbnailDataUrl(string fullPath)
        {
            try
            {
                byte[] srcBytes = File.ReadAllBytes(fullPath);
                using (MemoryStream inMs = new MemoryStream(srcBytes))
                using (Image src = Image.FromStream(inMs, false, true))
                {
                    if (src.Width <= 0 || src.Height <= 0) return "";
                    int side = Math.Min(src.Width, src.Height);
                    int sx = (src.Width - side) / 2;
                    int sy = (src.Height - side) / 2;

                    using (Bitmap thumb = new Bitmap(ThumbnailSize, ThumbnailSize, PixelFormat.Format24bppRgb))
                    using (Graphics g = Graphics.FromImage(thumb))
                    {
                        g.Clear(Color.FromArgb(30, 33, 40));
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.DrawImage(
                            src,
                            new Rectangle(0, 0, ThumbnailSize, ThumbnailSize),
                            new Rectangle(sx, sy, side, side),
                            GraphicsUnit.Pixel);

                        using (MemoryStream outMs = new MemoryStream())
                        {
                            ImageCodecInfo jpegCodec = GetJpegEncoder();
                            if (jpegCodec != null)
                            {
                                using (EncoderParameters ep = new EncoderParameters(1))
                                {
                                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                                    thumb.Save(outMs, jpegCodec, ep);
                                }
                            }
                            else
                            {
                                thumb.Save(outMs, ImageFormat.Jpeg);
                            }
                            return "data:image/jpeg;base64," + Convert.ToBase64String(outMs.ToArray());
                        }
                    }
                }
            }
            catch
            {
                return "";
            }
        }

        private static ImageCodecInfo GetJpegEncoder()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid)
                {
                    return codecs[i];
                }
            }
            return null;
        }

        #endregion

        #region Action Tools

        private static string ClassifyFileType(string ext)
        {
            string e = (ext ?? string.Empty).ToLowerInvariant();
            switch (e)
            {
                case ".xls":
                case ".xlsx":
                case ".xlsm":
                case ".xlsb":
                case ".csv":
                case ".tsv":
                    return "excel";
                case ".doc":
                case ".docx":
                case ".rtf":
                case ".odt":
                    return "word";
                case ".ppt":
                case ".pptx":
                case ".odp":
                    return "ppt";
                case ".pdf":
                    return "pdf";
                case ".png":
                case ".jpg":
                case ".jpeg":
                case ".gif":
                case ".webp":
                case ".svg":
                case ".bmp":
                case ".ico":
                    return "image";
                case ".zip":
                case ".rar":
                case ".7z":
                case ".tar":
                case ".gz":
                case ".bz2":
                    return "archive";
                case ".exe":
                case ".msi":
                case ".bat":
                case ".cmd":
                case ".ps1":
                    return "exe";
                default:
                    if (TextExtensions.Contains(e)) return "code";
                    return "file";
            }
        }

        private static string NormalizePath(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string s = raw.Trim();
            if ((s.StartsWith("\"") && s.EndsWith("\"")) || (s.StartsWith("'") && s.EndsWith("'")))
            {
                if (s.Length >= 2) s = s.Substring(1, s.Length - 2).Trim();
            }

            if (s.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Uri uri = new Uri(s);
                    if (uri.IsFile) s = uri.LocalPath;
                    else s = Uri.UnescapeDataString(s.Substring(7));
                }
                catch
                {
                    s = Uri.UnescapeDataString(s.Substring(7));
                    if (s.StartsWith("/") && s.Length > 2 && s[2] == ':') s = s.Substring(1);
                }
            }

            s = s.Replace('/', '\\');
            try
            {
                return Path.GetFullPath(s);
            }
            catch
            {
                return s;
            }
        }

        private static string ToFileUri(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return string.Empty;
            try
            {
                return new Uri(fullPath).AbsoluteUri;
            }
            catch
            {
                string slash = fullPath.Replace('\\', '/');
                if (!slash.StartsWith("/")) slash = "/" + slash;
                return "file://" + slash;
            }
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024.0) return string.Format("{0:0.#} KB", kb);
            double mb = kb / 1024.0;
            if (mb < 1024.0) return string.Format("{0:0.##} MB", mb);
            double gb = mb / 1024.0;
            return string.Format("{0:0.##} GB", gb);
        }

        private static Dictionary<string, object> ActionResponse(bool ok, string message, Dictionary<string, object> extra)
        {
            Dictionary<string, object> data = new Dictionary<string, object>();
            data["ok"] = ok;
            data["message"] = message;
            if (extra != null)
            {
                foreach (KeyValuePair<string, object> kv in extra)
                {
                    data[kv.Key] = kv.Value;
                }
            }
            return BuildToolResult(message, data, !ok);
        }

        private static bool PathExists(string fullPath, out bool isDir)
        {
            isDir = false;
            if (string.IsNullOrEmpty(fullPath)) return false;
            if (Directory.Exists(fullPath))
            {
                isDir = true;
                return true;
            }
            return File.Exists(fullPath);
        }

        private static Dictionary<string, object> ToolOpenDefault(Dictionary<string, object> args)
        {
            string fullPath = NormalizePath(GetString(args, "path"));
            bool isDir;
            if (!PathExists(fullPath, out isDir))
            {
                return ActionResponse(false, "找不到文件或目录：" + (fullPath ?? ""), null);
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(fullPath);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return ActionResponse(true, isDir ? "已打开文件夹" : "已在默认应用中打开", null);
            }
            catch (Exception ex)
            {
                return ActionResponse(false, "打开失败：" + ex.Message, null);
            }
        }

        private static Dictionary<string, object> ToolOpenWith(Dictionary<string, object> args)
        {
            string fullPath = NormalizePath(GetString(args, "path"));
            bool isDir;
            if (!PathExists(fullPath, out isDir))
            {
                return ActionResponse(false, "找不到文件：" + (fullPath ?? ""), null);
            }
            if (isDir)
            {
                return ActionResponse(false, "文件夹不支持「打开方式」", null);
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + fullPath);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return ActionResponse(true, "已打开「打开方式」选择框", null);
            }
            catch (Exception ex)
            {
                return ActionResponse(false, "调用失败：" + ex.Message, null);
            }
        }

        private static Dictionary<string, object> ToolRevealInExplorer(Dictionary<string, object> args)
        {
            string fullPath = NormalizePath(GetString(args, "path"));
            bool isDir;
            if (!PathExists(fullPath, out isDir))
            {
                return ActionResponse(false, "找不到文件或目录：" + (fullPath ?? ""), null);
            }

            try
            {
                string explorerArgs = isDir ? "\"" + fullPath + "\"" : "/select,\"" + fullPath + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", explorerArgs);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return ActionResponse(true, "已在资源管理器中定位", null);
            }
            catch (Exception ex)
            {
                return ActionResponse(false, "打开资源管理器失败：" + ex.Message, null);
            }
        }

        private static string FindWindowsTerminal()
        {
            string localWt = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WindowsApps", "wt.exe");
            if (File.Exists(localWt)) return localWt;

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            string[] dirs = pathEnv.Split(Path.PathSeparator);
            for (int i = 0; i < dirs.Length; i++)
            {
                string d = dirs[i].Trim();
                if (d.Length == 0) continue;
                try
                {
                    string candidate = Path.Combine(d, "wt.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch
                {
                }
            }
            return null;
        }

        private static Dictionary<string, object> ToolOpenTerminal(Dictionary<string, object> args)
        {
            string fullPath = NormalizePath(GetString(args, "path"));
            bool isDir;
            if (!PathExists(fullPath, out isDir))
            {
                return ActionResponse(false, "找不到文件或目录：" + (fullPath ?? ""), null);
            }

            string targetDir = isDir ? fullPath : (Path.GetDirectoryName(fullPath) ?? fullPath);
            try
            {
                string wt = FindWindowsTerminal();
                if (!string.IsNullOrEmpty(wt))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(wt, "-d \"" + targetDir.TrimEnd('\\') + "\"");
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return ActionResponse(true, "已在 Windows Terminal 中打开", null);
                }

                string escaped = targetDir.Replace("'", "''");
                ProcessStartInfo ps = new ProcessStartInfo("powershell.exe", "-NoExit -Command \"Set-Location -LiteralPath '" + escaped + "'\"");
                ps.UseShellExecute = true;
                Process.Start(ps);
                return ActionResponse(true, "已在 PowerShell 中打开", null);
            }
            catch (Exception ex)
            {
                return ActionResponse(false, "打开终端失败：" + ex.Message, null);
            }
        }

        private static Dictionary<string, object> ToolSaveAs(Dictionary<string, object> args)
        {
            string fullPath = NormalizePath(GetString(args, "path"));
            bool isDir;
            if (!PathExists(fullPath, out isDir))
            {
                return ActionResponse(false, "找不到文件：" + (fullPath ?? ""), null);
            }
            if (isDir)
            {
                return ActionResponse(false, "暂不支持对文件夹执行另存为", null);
            }

            bool ok = false;
            bool cancelled = false;
            string savedPath = null;
            string message = "";

            Exception threadEx = RunOnSta(delegate
            {
                using (Form owner = new Form())
                {
                    owner.ShowInTaskbar = false;
                    owner.FormBorderStyle = FormBorderStyle.None;
                    owner.StartPosition = FormStartPosition.CenterScreen;
                    owner.Size = new Size(1, 1);
                    owner.Opacity = 0;
                    owner.TopMost = true;
                    owner.Show();
                    owner.Activate();

                    using (SaveFileDialog dlg = new SaveFileDialog())
                    {
                        string fileName = Path.GetFileName(fullPath);
                        string ext = (Path.GetExtension(fullPath) ?? string.Empty).TrimStart('.');
                        dlg.FileName = fileName;
                        dlg.InitialDirectory = Path.GetDirectoryName(fullPath) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                        dlg.OverwritePrompt = true;
                        dlg.RestoreDirectory = true;
                        if (ext.Length > 0)
                        {
                            dlg.DefaultExt = ext;
                            dlg.Filter = ext.ToUpperInvariant() + " 文件 (*." + ext + ")|*." + ext + "|所有文件 (*.*)|*.*";
                        }
                        else
                        {
                            dlg.Filter = "所有文件 (*.*)|*.*";
                        }
                        dlg.Title = "另存为";

                        DialogResult dr = dlg.ShowDialog(owner);
                        if (dr == DialogResult.OK && !string.IsNullOrEmpty(dlg.FileName))
                        {
                            savedPath = dlg.FileName;
                            if (!string.Equals(Path.GetFullPath(fullPath), Path.GetFullPath(savedPath), StringComparison.OrdinalIgnoreCase))
                            {
                                File.Copy(fullPath, savedPath, true);
                            }
                            ok = true;
                            message = "已另存为：" + Path.GetFileName(savedPath);
                        }
                        else
                        {
                            ok = true;
                            cancelled = true;
                            message = "已取消另存为";
                        }
                    }

                    owner.Close();
                }
            });

            if (threadEx != null)
            {
                return ActionResponse(false, "另存为失败：" + threadEx.Message, null);
            }

            return ActionResponse(ok, message, DictOf("cancelled", cancelled, "savedPath", savedPath ?? string.Empty));
        }

        private static Dictionary<string, object> ToolCopyPath(Dictionary<string, object> args)
        {
            string fullPath = NormalizePath(GetString(args, "path"));
            if (string.IsNullOrEmpty(fullPath))
            {
                return ActionResponse(false, "无效路径", null);
            }

            Exception threadEx = RunOnSta(delegate
            {
                WithClipboardRetry(delegate
                {
                    Clipboard.SetText(fullPath, TextDataFormat.UnicodeText);
                });
            });

            if (threadEx != null)
            {
                return ActionResponse(false, "复制路径失败：" + threadEx.Message, null);
            }

            return ActionResponse(true, "已复制路径到剪贴板", null);
        }

        private static Dictionary<string, object> ToolCopyContent(Dictionary<string, object> args)
        {
            string fullPath = NormalizePath(GetString(args, "path"));
            bool isDir;
            if (!PathExists(fullPath, out isDir))
            {
                return ActionResponse(false, "找不到文件或目录：" + (fullPath ?? ""), null);
            }

            if (!isDir)
            {
                FileInfo fi = new FileInfo(fullPath);
                string ext = Path.GetExtension(fullPath) ?? string.Empty;
                if (TextExtensions.Contains(ext) && fi.Length <= MaxTextCopyBytes)
                {
                    string content = ReadTextSmart(fullPath);
                    Exception textEx = RunOnSta(delegate
                    {
                        WithClipboardRetry(delegate
                        {
                            Clipboard.SetText(content, TextDataFormat.UnicodeText);
                        });
                    });
                    if (textEx != null)
                    {
                        return ActionResponse(false, "复制内容失败：" + textEx.Message, null);
                    }
                    return ActionResponse(true, "已复制文件内容到剪贴板", DictOf("mode", "text"));
                }
            }

            Exception dropEx = RunOnSta(delegate
            {
                WithClipboardRetry(delegate
                {
                    StringCollection files = new StringCollection();
                    files.Add(fullPath);
                    Clipboard.SetFileDropList(files);
                });
            });
            if (dropEx != null)
            {
                return ActionResponse(false, "复制文件失败：" + dropEx.Message, null);
            }
            return ActionResponse(true, "已复制文件对象，可 Ctrl+V 粘贴到微信或文件夹", DictOf("mode", "file"));
        }

        private static Dictionary<string, object> ToolCopyAllFiles(Dictionary<string, object> args)
        {
            StringCollection list = new StringCollection();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            object pathsObj;
            if (args.TryGetValue("paths", out pathsObj) && pathsObj is IEnumerable && !(pathsObj is string))
            {
                foreach (object raw in (IEnumerable)pathsObj)
                {
                    string p = NormalizePath(raw != null ? raw.ToString() : null);
                    bool isDir;
                    if (!string.IsNullOrEmpty(p) && PathExists(p, out isDir) && !isDir && !seen.Contains(p))
                    {
                        seen.Add(p);
                        list.Add(p);
                    }
                }
            }

            if (list.Count == 0)
            {
                return ActionResponse(false, "没有可复制的有效文件", DictOf("count", 0));
            }

            Exception dropEx = RunOnSta(delegate
            {
                WithClipboardRetry(delegate
                {
                    Clipboard.SetFileDropList(list);
                });
            });
            if (dropEx != null)
            {
                return ActionResponse(false, "批量复制失败：" + dropEx.Message, DictOf("count", 0));
            }

            return ActionResponse(
                true,
                "已复制 " + list.Count + " 个文件，可 Ctrl+V 一次全发微信/文件夹",
                DictOf("count", list.Count));
        }

        private static Dictionary<string, object> ToolShowContextMenu(Dictionary<string, object> args)
        {
            string rawPath = GetString(args, "path");
            string theme = GetString(args, "theme");
            bool isDark = !string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);

            Dictionary<string, object> info = DescribePath(rawPath, null, null, false);
            bool exists = GetBool(info, "exists");
            bool isDir = GetBool(info, "isDirectory");
            bool isTextCopyable = GetBool(info, "isTextCopyable");
            string name = GetString(info, "name") ?? "";
            string sizeText = GetString(info, "sizeText") ?? "";
            string headerText = string.IsNullOrEmpty(sizeText) ? name : (name + " · " + sizeText);

            string action = NativeFileMenu.ShowMenu(isDark, isDir, exists, isTextCopyable, headerText);
            if (string.IsNullOrEmpty(action))
            {
                return ActionResponse(true, "", DictOf("cancelled", true, "action", "none"));
            }

            if (action == "preview")
            {
                return ActionResponse(true, "", DictOf("cancelled", false, "action", "preview"));
            }

            Dictionary<string, object> result = null;
            if (action == "open_default") result = ToolOpenDefault(args);
            else if (action == "open_with") result = ToolOpenWith(args);
            else if (action == "save_as") result = ToolSaveAs(args);
            else if (action == "copy_path") result = ToolCopyPath(args);
            else if (action == "copy_content") result = ToolCopyContent(args);
            else if (action == "reveal") result = ToolRevealInExplorer(args);
            else if (action == "open_terminal") result = ToolOpenTerminal(args);
            else return ActionResponse(false, "未知操作：" + action, DictOf("action", action));

            if (result != null && result.ContainsKey("structuredContent"))
            {
                Dictionary<string, object> sc = result["structuredContent"] as Dictionary<string, object>;
                if (sc != null) sc["action"] = action;
            }
            return result;
        }

        private static string ReadTextSmart(string fullPath)
        {
            byte[] bytes = File.ReadAllBytes(fullPath);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            try
            {
                UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                return strictUtf8.GetString(bytes);
            }
            catch
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static void WithClipboardRetry(Action action)
        {
            Exception last = null;
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    action();
                    return;
                }
                catch (ExternalException ex)
                {
                    last = ex;
                    Thread.Sleep(60);
                }
            }
            if (last != null) throw last;
        }

        private static Exception RunOnSta(Action action)
        {
            Exception caught = null;
            Thread t = new Thread(new ThreadStart(delegate
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    caught = ex;
                }
            }));
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            return caught;
        }

        private static Dictionary<string, object> DictOf(params object[] kv)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2)
            {
                d[(string)kv[i]] = kv[i + 1];
            }
            return d;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            return val.ToString();
        }

        private static bool GetBool(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return false;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return false;
            if (val is bool) return (bool)val;
            bool b;
            if (bool.TryParse(val.ToString(), out b)) return b;
            return false;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            return val as Dictionary<string, object>;
        }

        #endregion
    }
}
