using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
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
        private const string ServerVersion = "1.1.1";
        private const string DefaultProtocolVersion = "2025-03-26";
        private const string AppResourceUri = "ui://file-actions/app.html";
        private const string AppMimeType = "text/html;profile=mcp-app";
        private const long MaxTextCopyBytes = 2 * 1024 * 1024; // 2 MB

        private static readonly object StdoutLock = new object();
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

            // Ignore JSON-RPC notifications (no id).
            if (!hasId)
            {
                return;
            }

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

            Dictionary<string, object> toolsCap = new Dictionary<string, object>();
            toolsCap["listChanged"] = false;

            Dictionary<string, object> resourcesCap = new Dictionary<string, object>();
            resourcesCap["subscribe"] = false;
            resourcesCap["listChanged"] = false;

            Dictionary<string, object> caps = new Dictionary<string, object>();
            caps["tools"] = toolsCap;
            caps["resources"] = resourcesCap;

            Dictionary<string, object> serverInfo = new Dictionary<string, object>();
            serverInfo["name"] = ServerName;
            serverInfo["version"] = ServerVersion;

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["protocolVersion"] = protocolVersion;
            result["capabilities"] = caps;
            result["serverInfo"] = serverInfo;
            return result;
        }

        private static Dictionary<string, object> BuildUiResourceMeta()
        {
            Dictionary<string, object> uiMeta = new Dictionary<string, object>();
            uiMeta["prefersBorder"] = false;

            Dictionary<string, object> agyMeta = new Dictionary<string, object>();
            agyMeta["scrollable"] = false;

            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta["ui"] = uiMeta;
            meta["com.google.antigravity/ui"] = agyMeta;
            return meta;
        }

        private static Dictionary<string, object> HandleResourcesList()
        {
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["uri"] = AppResourceUri;
            res["name"] = "File Actions Card";
            res["description"] = "Interactive inline file action card with Codex-style context menu.";
            res["mimeType"] = AppMimeType;
            res["_meta"] = BuildUiResourceMeta();

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["resources"] = new object[] { res };
            return result;
        }

        private static string ResolveAppHtmlPath()
        {
            string envPath = Environment.GetEnvironmentVariable("FILE_ACTIONS_APP_HTML");
            if (!string.IsNullOrEmpty(envPath) && File.Exists(envPath))
            {
                return envPath;
            }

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

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["contents"] = new object[] { item };
            return result;
        }

        private static Dictionary<string, object> BuildReadOnlyAnnotations()
        {
            Dictionary<string, object> ann = new Dictionary<string, object>();
            ann["readOnlyHint"] = true;
            ann["destructiveHint"] = false;
            ann["idempotentHint"] = true;
            ann["openWorldHint"] = false;
            return ann;
        }

        private static Dictionary<string, object> BuildActionAnnotations()
        {
            Dictionary<string, object> ann = new Dictionary<string, object>();
            ann["readOnlyHint"] = false;
            ann["destructiveHint"] = false;
            ann["idempotentHint"] = false;
            ann["openWorldHint"] = false;
            return ann;
        }

        private static Dictionary<string, object> BuildAppOnlyMeta()
        {
            Dictionary<string, object> ui = new Dictionary<string, object>();
            ui["visibility"] = new string[] { "app" };
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta["ui"] = ui;
            return meta;
        }

        private static Dictionary<string, object> BuildInlineUiMeta()
        {
            Dictionary<string, object> ui = new Dictionary<string, object>();
            ui["resourceUri"] = AppResourceUri;
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta["ui"] = ui;
            return meta;
        }

        private static Dictionary<string, object> BuildPathSchema(string description)
        {
            Dictionary<string, object> pathProp = new Dictionary<string, object>();
            pathProp["type"] = "string";
            pathProp["description"] = description;

            Dictionary<string, object> props = new Dictionary<string, object>();
            props["path"] = pathProp;

            Dictionary<string, object> schema = new Dictionary<string, object>();
            schema["type"] = "object";
            schema["properties"] = props;
            schema["required"] = new string[] { "path" };
            return schema;
        }

        private static Dictionary<string, object> MakeAppTool(string name, string title, string description, string pathDesc)
        {
            Dictionary<string, object> tool = new Dictionary<string, object>();
            tool["name"] = name;
            tool["title"] = title;
            tool["description"] = description;
            tool["inputSchema"] = BuildPathSchema(pathDesc);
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

            Dictionary<string, object> fileItemSchema = new Dictionary<string, object>();
            fileItemSchema["type"] = "object";
            fileItemSchema["properties"] = fileItemProps;
            fileItemSchema["required"] = new string[] { "path" };

            Dictionary<string, object> showProps = new Dictionary<string, object>();
            showProps["title"] = DictOf("type", "string", "description", "Optional card header title.");
            showProps["files"] = DictOf("type", "array", "description", "List of local files or folders to render.", "items", fileItemSchema);
            showProps["path"] = DictOf("type", "string", "description", "Optional shorthand single file path when files array is omitted.");

            Dictionary<string, object> showSchema = new Dictionary<string, object>();
            showSchema["type"] = "object";
            showSchema["properties"] = showProps;

            Dictionary<string, object> showTool = new Dictionary<string, object>();
            showTool["name"] = "show_file_actions";
            showTool["title"] = "File Actions Card";
            showTool["description"] = "Render an interactive inline file-action card in chat with one-click Open in Default App, Built-in Preview, Open With, Save As, Copy Path, Copy File/Content, and Reveal in File Explorer actions (plus right-click context menu). Use after creating, modifying, or handing off concrete local files.";
            showTool["inputSchema"] = showSchema;
            showTool["annotations"] = BuildReadOnlyAnnotations();
            showTool["_meta"] = BuildInlineUiMeta();
            tools.Add(showTool);

            // 2. App-only backend action tools
            tools.Add(MakeAppTool("app_open_default", "Open in Default App", "Open a local file or folder with the Windows default application.", "Absolute local path."));
            tools.Add(MakeAppTool("app_open_with", "Open With Dialog", "Open the Windows Open With picker dialog for a local file.", "Absolute local path."));
            tools.Add(MakeAppTool("app_reveal_in_explorer", "Reveal in Explorer", "Open Windows File Explorer and select the file (or open the folder).", "Absolute local path."));
            tools.Add(MakeAppTool("app_save_as", "Save As", "Show a Windows Save As dialog to copy a local file elsewhere.", "Absolute local path."));
            tools.Add(MakeAppTool("app_copy_path", "Copy Path", "Copy the absolute file path to the Windows clipboard.", "Absolute local path."));
            tools.Add(MakeAppTool("app_copy_content", "Copy Content", "Copy text file contents or binary file object to the Windows clipboard.", "Absolute local path."));

            Dictionary<string, object> ctxProps = new Dictionary<string, object>();
            ctxProps["path"] = DictOf("type", "string", "description", "Absolute local path.");
            ctxProps["theme"] = DictOf("type", "string", "description", "Menu theme: dark or light.");
            Dictionary<string, object> ctxSchema = new Dictionary<string, object>();
            ctxSchema["type"] = "object";
            ctxSchema["properties"] = ctxProps;
            ctxSchema["required"] = new string[] { "path" };

            Dictionary<string, object> ctxMenuTool = new Dictionary<string, object>();
            ctxMenuTool["name"] = "app_show_context_menu";
            ctxMenuTool["title"] = "Native Context Menu";
            ctxMenuTool["description"] = "Show a native Windows 11 rounded floating context menu at the cursor and execute the chosen file action.";
            ctxMenuTool["inputSchema"] = ctxSchema;
            ctxMenuTool["annotations"] = BuildActionAnnotations();
            ctxMenuTool["_meta"] = BuildAppOnlyMeta();
            tools.Add(ctxMenuTool);

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["tools"] = tools.ToArray();
            return result;
        }

        private static Dictionary<string, object> HandleToolsCall(Dictionary<string, object> p)
        {
            string name = GetString(p, "name");
            Dictionary<string, object> args = GetDict(p, "arguments");
            if (args == null) args = new Dictionary<string, object>();

            if (name == "show_file_actions")
            {
                return ToolShowFileActions(args);
            }
            if (name == "app_open_default")
            {
                return ToolOpenDefault(args);
            }
            if (name == "app_open_with")
            {
                return ToolOpenWith(args);
            }
            if (name == "app_reveal_in_explorer")
            {
                return ToolRevealInExplorer(args);
            }
            if (name == "app_save_as")
            {
                return ToolSaveAs(args);
            }
            if (name == "app_copy_path")
            {
                return ToolCopyPath(args);
            }
            if (name == "app_copy_content")
            {
                return ToolCopyContent(args);
            }
            if (name == "app_show_context_menu")
            {
                return ToolShowContextMenu(args);
            }

            throw new McpProtocolException(-32601, "Unknown tool: " + (name ?? string.Empty));
        }

        private static Dictionary<string, object> BuildToolResult(string text, Dictionary<string, object> structured, bool isError)
        {
            Dictionary<string, object> block = new Dictionary<string, object>();
            block["type"] = "text";
            block["text"] = text;

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["content"] = new object[] { block };
            if (structured != null)
            {
                result["structuredContent"] = structured;
            }
            if (isError)
            {
                result["isError"] = true;
            }
            return result;
        }

        private static Dictionary<string, object> ToolShowFileActions(Dictionary<string, object> args)
        {
            string title = GetString(args, "title");
            List<object> entries = new List<object>();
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
                        Dictionary<string, object> entry = DescribePath(rawPath, label, description);
                        entries.Add(entry);
                        summaryLines.Add(FormatSummaryLine(entry));
                    }
                }
            }

            string singlePath = GetString(args, "path");
            if (entries.Count == 0 && !string.IsNullOrEmpty(singlePath))
            {
                Dictionary<string, object> entry = DescribePath(singlePath, null, null);
                entries.Add(entry);
                summaryLines.Add(FormatSummaryLine(entry));
            }

            Dictionary<string, object> structured = new Dictionary<string, object>();
            structured["title"] = string.IsNullOrEmpty(title) ? (entries.Count > 1 ? "文件操作 (" + entries.Count + ")" : "文件操作") : title;
            structured["files"] = entries.ToArray();

            if (entries.Count == 0)
            {
                return BuildToolResult("未提供有效的文件路径。", structured, true);
            }

            string text = "已生成文件操作卡片：\n" + string.Join("\n", summaryLines.ToArray());
            return BuildToolResult(text, structured, false);
        }

        private static string FormatSummaryLine(Dictionary<string, object> entry)
        {
            bool exists = GetBool(entry, "exists");
            string name = GetString(entry, "name");
            string path = GetString(entry, "path");
            string sizeText = GetString(entry, "sizeText");
            return string.Format("- {0} ({1}) -> {2}", name, exists ? sizeText : "不存在", path);
        }

        private static Dictionary<string, object> DescribePath(string rawPath, string label, string description)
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
                if (!isDir)
                {
                    ext = Path.GetExtension(trimmedEnd) ?? string.Empty;
                }
            }
            else
            {
                name = rawPath;
            }

            string fileType = isDir ? "folder" : ClassifyFileType(ext);
            bool isTextCopyable = !isDir && exists && TextExtensions.Contains(ext) && sizeBytes <= MaxTextCopyBytes;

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
            return info;
        }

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
                    if (uri.IsFile)
                    {
                        s = uri.LocalPath;
                    }
                    else
                    {
                        s = Uri.UnescapeDataString(s.Substring(7));
                    }
                }
                catch
                {
                    s = Uri.UnescapeDataString(s.Substring(7));
                    if (s.StartsWith("/") && s.Length > 2 && s[2] == ':')
                    {
                        s = s.Substring(1);
                    }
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
                // CRITICAL: Do NOT wrap fullPath in outer quotes for rundll32 OpenAs_RunDLL!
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
                string explorerArgs = isDir
                    ? "\"" + fullPath + "\""
                    : "/select,\"" + fullPath + "\"";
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

            Dictionary<string, object> extra = new Dictionary<string, object>();
            extra["cancelled"] = cancelled;
            extra["savedPath"] = savedPath ?? string.Empty;
            return ActionResponse(ok, message, extra);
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

        private static Dictionary<string, object> ToolShowContextMenu(Dictionary<string, object> args)
        {
            string rawPath = GetString(args, "path");
            string theme = GetString(args, "theme");
            bool isDark = !string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);

            Dictionary<string, object> info = DescribePath(rawPath, null, null);
            bool exists = GetBool(info, "exists");
            bool isDir = GetBool(info, "isDirectory");
            bool isTextCopyable = GetBool(info, "isTextCopyable");

            string action = NativeFileMenu.ShowMenu(isDark, isDir, exists, isTextCopyable);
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
            else return ActionResponse(false, "未知操作：" + action, DictOf("action", action));

            if (result != null && result.ContainsKey("structuredContent"))
            {
                Dictionary<string, object> sc = result["structuredContent"] as Dictionary<string, object>;
                if (sc != null) sc["action"] = action;
            }
            return result;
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

                    Dictionary<string, object> extra = new Dictionary<string, object>();
                    extra["mode"] = "text";
                    return ActionResponse(true, "已复制文件内容到剪贴板", extra);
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

            Dictionary<string, object> fileExtra = new Dictionary<string, object>();
            fileExtra["mode"] = "file";
            return ActionResponse(true, "已复制文件对象，可直接 Ctrl+V 粘贴到微信或文件夹", fileExtra);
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
    }
}
