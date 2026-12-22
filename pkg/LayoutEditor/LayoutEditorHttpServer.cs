using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using LevelEditorStub;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class LayoutEditorHttpServer
{
    public const int DefaultPort = 8765;

    /// <summary>当前请求是否已写出响应（防止 catch 分支对同一响应重复写导致
    ///  "Cannot be changed after headers are sent"）。</summary>
    private static bool _responseSent;

    private HttpListener _listener;
    private Thread _listenerThread;
    private volatile bool _running;
    private static int _activeDownloads;
    private static int _activeMcpReads;
    private readonly Queue<Action> _mainThreadQueue = new Queue<Action>();
    private readonly object _queueLock = new object();
    private const int MaxQueueLength = 128;
    private const int MaxActionsPerUpdate = 4;
    private const int MainBudgetMs = 8;
    private const int CaptureTimeoutMs = 12000;
    private bool _pumping;
    private bool _captureQueued;
    private int _captureIO;

    public bool IsRunning
    {
        get { return _running; }
    }

    /// <summary>True when running and the listener thread is alive (false = unexpected interruption).</summary>
    public bool IsHealthy
    {
        get
        {
            return _running
                && _listener != null
                && _listener.IsListening
                && _listenerThread != null
                && _listenerThread.IsAlive;
        }
    }

    public int Port { get; private set; }

    /// <summary>CustomStub web API 解耦钩子：(action, setName) → JSON body。
    /// 由 CustomStubHttpApi（[InitializeOnLoad]）注册；null = CustomStub 未安装
    /// （相关端点返回 501，删除 CustomStub 文件后本类仍可编译）。</summary>
    public static Func<string, string, string> CustomStubApi;

    /// <summary>写回后 CustomStub 守卫钩子：setName → 告警文案（null = 无异常/未用到 stub）。
    /// 由 CustomStubWriteBackGuard（[InitializeOnLoad]）注册；null = CustomStub 未安装
    /// （写回流程不检查 stub，删除 CustomStub 文件后本类仍可编译）。</summary>
    public static Func<string, string> CustomStubWriteBackCheck;

    public static bool HasBundledWebUi()
    {
        return LayoutEditorPaths.IsWebDistReady();
    }

    /// <summary>启动 HTTP 服务。端口被占用（如 domain reload 后残留的旧监听器）时自动重试绑定，绑定成功才返回 true。</summary>
    public bool Start(int port = DefaultPort)
    {
        if (_running)
            return true;

        Port = port;
        bool boundAllInterfaces = false;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            // 优先通配前缀（支持 Mac 开发机经局域网访问虚拟机内的 Unity 服务）；
            // Windows 非管理员无 URLACL 权限时会绑定失败，回退为仅本机绑定。
            var listener = TryStartListener(new[] { "http://*:" + port + "/", "http://127.0.0.1:" + port + "/", "http://localhost:" + port + "/" });
            if (listener != null)
                boundAllInterfaces = true;
            if (listener == null)
            {
                listener = TryStartListener(new[] { "http://127.0.0.1:" + port + "/", "http://localhost:" + port + "/" });
                if (listener != null && attempt == 0)
                    Debug.LogWarning("Layout Editor: 通配前缀缺少权限，仅绑定本机 127.0.0.1:" + port + "（虚拟机/局域网无法直接访问）");
            }
            if (listener != null)
            {
                _listener = listener;
                _running = true;
                break;
            }
            if (attempt >= 4)
            {
                _listener = null;
                Debug.LogError("Layout Editor: 无法绑定端口 " + port + "（可能被其他进程或残留监听器占用）");
                return false;
            }
            Debug.LogWarning("Layout Editor: 端口 " + port + " 暂时不可用，500ms 后重试绑定（" + (attempt + 1) + "/5）…");
            Thread.Sleep(500);
        }

        if (!_running)
            return false;

        if (!LayoutEditorPaths.IsWebDistReady())
        {
            Debug.LogWarning(
                "Layout Editor: 未找到静态前端 layout-editor/web/dist/index.html。" +
                "请使用仓库内已提交的 dist，或由维护者执行 npm run build 后提交。");
        }
        else
        {
            Debug.Log("Layout Editor: 静态前端 " + LayoutEditorPaths.WebUiUrl);
        }

        // Application.dataPath 仅主线程可用：先缓存前端根目录与导出根目录，监听线程 fast-path 只读。
        LayoutEditorPaths.PrecomputeRoots();
        LayoutEditorSetExporter.PrecomputeExportRootPath();
        _listenerThread = new Thread(ListenLoop) { IsBackground = true };
        _listenerThread.Start();

        // 通配绑定失败（Windows 无 URLACL）时，用纯 TCP 中继把 0.0.0.0:port+1
        // 转发到本机端口——TcpListener 不走 HTTP.sys，无需管理员权限。
        if (!boundAllInterfaces)
            LayoutEditorLanRelay.Start(port + 1, port);

        EditorApplication.update -= PumpMainThread;
        EditorApplication.update += PumpMainThread;
        return true;
    }

    /// <summary>尝试按给定前缀绑定监听器；绑定成功返回 listener，失败返回 null（不抛异常）。</summary>
    private static HttpListener TryStartListener(string[] prefixes)
    {
        try
        {
            var listener = new HttpListener();
            foreach (var p in prefixes)
                listener.Prefixes.Add(p);
            listener.Start();
            return listener;
        }
        catch
        {
            return null;
        }
    }

    public void Stop()
    {
        LayoutEditorLanRelay.Stop();
        if (!_running)
            return;

        _running = false;
        try
        {
            if (_listener != null)
            {
                _listener.Stop();
                _listener.Close();
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Layout editor server stop: " + ex.Message);
        }

        lock (_queueLock)
        {
            _listener = null;
            _mainThreadQueue.Clear();
            _captureQueued = false;
        }
        EditorApplication.update -= PumpMainThread;
    }

    private void ListenLoop()
    {
        var listener = _listener;
        while (_running && listener == _listener)
        {
            try
            {
                var captured = listener.GetContext();
                if (captured.Request.Url.AbsolutePath == "/api/level/screenshot-capture" && captured.Request.HttpMethod == "POST")
                {
                    BeginCapture(listener, captured);
                    continue;
                }
                if (captured.Request.Url.AbsolutePath == "/api/mcp" && captured.Request.HttpMethod == "POST")
                {
                    if (Interlocked.Increment(ref _activeMcpReads) > 8)
                    {
                        Interlocked.Decrement(ref _activeMcpReads);
                        WriteListenerJson(captured.Response, 503, "{\"error\":\"MCP busy\"}");
                        continue;
                    }
                    ThreadPool.QueueUserWorkItem(delegate {
                        try
                        {
                            var body = ReadBody(captured.Request, 8 * 1024 * 1024);
                            try
                            {
                                var envelope = McpObjectProperties(body);
                                string method;
                                string rawParams;
                                if (envelope.TryGetValue("method", out method) && method == "\"tools/call\""
                                    && envelope.TryGetValue("params", out rawParams))
                                {
                                    var parameters = McpObjectProperties(rawParams);
                                    string name;
                                    if (parameters.TryGetValue("name", out name) && name == "\"oc2_get_export_status\"")
                                    {
                                        var data = LayoutEditorJson.ToJson(LayoutEditorSetExporter.GetStatus());
                                        WriteListenerJson(captured.Response, 200, McpResult(ExtractJsonProperty(body, "id"),
                                            "{\"content\":[{\"type\":\"text\",\"text\":\"" + EscapeJson(data)
                                            + "\"}],\"structuredContent\":" + data + "}"));
                                        return;
                                    }
                                }
                            }
                            catch (ThreadAbortException) { throw; }
                            catch (Exception)
                            {
                                // The normal RPC handler owns parse/invalid-request responses.
                            }
                            if (!EnqueueMain(listener, delegate { HandleRequest(captured, body); }, false))
                                WriteBusy(captured.Response);
                        }
                        catch (ThreadAbortException) { throw; }
                        catch (Exception ex) { WriteListenerJson(captured.Response, 400, "{\"error\":" + JsonString(ex.Message) + "}"); }
                        finally { Interlocked.Decrement(ref _activeMcpReads); }
                    });
                    continue;
                }
                // 导出状态/下载走监听线程 fast-path：BuildPipeline 阻塞主线程泵期间，
                // 这些请求若排队将永远得不到响应（前端轮询会超时）。
                if (TryServeExportFastPath(captured))
                    continue;
                if (TryServeWebAssetsFastPath(captured))
                    continue;
                if (!EnqueueMain(listener, delegate { HandleRequest(captured); }, false))
                    WriteBusy(captured.Response);
            }
            catch (HttpListenerException)
            {
                if (!_running)
                    break;
            }
            catch (ThreadAbortException)
            {
                // Domain unload owns this abort. Do not ResetAbort.
                return;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (_running)
                    Debug.LogWarning("Layout editor HTTP: " + ex.Message);
            }
        }
    }

    private bool EnqueueMain(HttpListener owner, Action action, bool capture)
    {
        lock (_queueLock)
        {
            if (!_running || owner != _listener || _mainThreadQueue.Count >= MaxQueueLength || (capture && _captureQueued))
                return false;
            if (capture) _captureQueued = true;
            _mainThreadQueue.Enqueue(action);
            return true;
        }
    }

    private static void WriteBusy(HttpListenerResponse response)
    {
        WriteListenerJson(response, 503, "{\"error\":\"Unity 请求队列繁忙，请稍后重试。\"}");
    }

    private void PumpMainThread()
    {
        // 只处理本帧开始时的有限快照。单次操作不能中断，但不会一直追赶新请求，
        // 也不允许 AssetDatabase/场景切换引起的嵌套 update 重入请求处理。
        if (_pumping) return;
        int remaining;
        lock (_queueLock) remaining = Math.Min(_mainThreadQueue.Count, MaxActionsPerUpdate);
        if (remaining == 0) return;
        _pumping = true;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (remaining-- > 0)
            {
                Action action;
                lock (_queueLock)
                {
                    if (_mainThreadQueue.Count == 0) break;
                    action = _mainThreadQueue.Dequeue();
                }
                try { action(); }
                catch (Exception ex) { Debug.LogException(ex); }
                if (clock.ElapsedMilliseconds >= MainBudgetMs) break;
            }
        }
        finally { _pumping = false; }
    }

    // Mono 的 HttpListener 流不一定支持 ReadTimeout/WriteTimeout。只对截图网络读写
    // 设截止时间，不在等待主线程时关连接，也不改变导出、MCP 的超时策略。
    private static Timer CaptureIoTimeout(HttpListenerResponse response)
    {
        return new Timer(delegate { try { response.Abort(); } catch (Exception) { } },
            null, CaptureTimeoutMs, Timeout.Infinite);
    }

    // 慢连接不能在编辑器线程上读请求体或写大图。最多排一帧，过期则不再 Render。
    private void BeginCapture(HttpListener owner, HttpListenerContext context)
    {
        if (Interlocked.Increment(ref _captureIO) > 4)
        {
            Interlocked.Decrement(ref _captureIO);
            WriteBusy(context.Response);
            return;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ThreadPool.QueueUserWorkItem(delegate {
            try
            {
                string body;
                using (CaptureIoTimeout(context.Response)) body = ReadBody(context.Request, 8192);
                if (!EnqueueMain(owner, delegate { CaptureOnMain(context, body, clock); }, true))
                    WriteBusy(context.Response);
            }
            catch (ThreadAbortException) { throw; }
            catch (Exception ex) { WriteListenerJson(context.Response, 400, "{\"error\":" + JsonString(ex.Message) + "}"); }
            finally { Interlocked.Decrement(ref _captureIO); }
        });
    }

    private void CaptureOnMain(HttpListenerContext context, string body, System.Diagnostics.Stopwatch clock)
    {
        int status = 400;
        string json;
        try
        {
            if (clock.ElapsedMilliseconds >= CaptureTimeoutMs)
            {
                status = 504;
                json = "{\"error\":\"预览已超时，请刷新。\"}";
            }
            else
            {
                var dto = JsonUtility.FromJson<ScreenshotCaptureDto>(body);
                string base64 = "";
                int width = 0, height = 0;
                var err = dto == null ? "缺少参数。" : LayoutEditorLevelAdminApi.CaptureScreenshot(
                    dto.assetPath, dto.width, dto.height, dto.quality, out base64, out width, out height);
                if (string.IsNullOrEmpty(err))
                {
                    json = LayoutEditorJson.ToJson(new ScreenshotCaptureResultDto {
                        base64 = base64, width = width, height = height });
                    status = 200;
                }
                else json = LayoutEditorJson.ToJson(new ApiErrorDto { error = err });
            }
        }
        catch (Exception ex) { json = "{\"error\":" + JsonString(ex.Message) + "}"; }
        finally { lock (_queueLock) _captureQueued = false; }
        Interlocked.Increment(ref _captureIO);
        ThreadPool.QueueUserWorkItem(delegate {
            try { using (CaptureIoTimeout(context.Response)) WriteListenerJson(context.Response, status, json); }
            finally { Interlocked.Decrement(ref _captureIO); }
        });
    }

    /// <summary>导出任务的状态查询与 zip 下载在监听线程直答（不进主线程队列）。
    ///  导出期间 BuildPipeline.BuildAssetBundles 会阻塞主线程泵数分钟，排队请求
    ///  全部挂起；这两个端点只读导出器的锁保护状态快照 / 做纯文件 I/O，线程安全。
    ///  命中返回 true（响应已写出），未命中返回 false 走正常主线程分发。</summary>
    private static bool TryServeExportFastPath(HttpListenerContext context)
    {
        try
        {
            var request = context.Request;
            var path = request.Url.AbsolutePath;
            var isStatus = path == "/api/set/export/status";
            var isDownload = path == "/api/set/export/download";
            if ((!isStatus && !isDownload) || request.HttpMethod != "GET")
                return false;

            var response = context.Response;
            response.Headers.Add("Access-Control-Allow-Origin", "*");
            if (isStatus)
            {
                WriteListenerJson(response, 200,
                    LayoutEditorJson.ToJson(LayoutEditorSetExporter.GetStatus()));
            }
            else
            {
                var zipPath = LayoutEditorSetExporter.ResolveDownloadPath(
                    request.QueryString["setName"], request.QueryString["fileName"]);
                if (zipPath == null)
                {
                    WriteListenerJson(response, 404, LayoutEditorJson.ToJson(
                        new ApiErrorDto { error = "未找到导出的 zip（请先完成一次导出）。" }));
                }
                else
                {
                    if (Interlocked.Increment(ref _activeDownloads) > 2)
                    {
                        Interlocked.Decrement(ref _activeDownloads);
                        WriteListenerJson(response, 503, "{\"error\":\"下载繁忙，请稍后重试下载。\"}");
                    }
                    else
                    {
                        ThreadPool.QueueUserWorkItem(delegate {
                            try { WriteListenerFile(response, zipPath, Path.GetFileName(zipPath)); }
                            finally { Interlocked.Decrement(ref _activeDownloads); }
                        });
                    }
                }
            }
        }
        catch (ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            Debug.LogWarning("[LayoutEditor] export fast-path: " + ex.Message);
            // 尽力写一个 500，避免浏览器一直挂着等响应。
            WriteListenerJson(context.Response, 500,
                LayoutEditorJson.ToJson(new ApiErrorDto { error = "导出状态查询失败：" + ex.Message }));
        }
        return true;
    }

    /// <summary>监听线程专用写响应（不碰主线程流程的 _responseSent 标志，避免竞态）。</summary>
    private static void WriteListenerJson(HttpListenerResponse response, int status, string json)
    {
        try
        {
            response.Headers["Access-Control-Allow-Origin"] = "*";
            var bytes = Encoding.UTF8.GetBytes(json ?? "");
            response.StatusCode = status;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = bytes.Length;
            response.OutputStream.Write(bytes, 0, bytes.Length);
            response.OutputStream.Close();
        }
        catch (ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            Debug.LogWarning("[LayoutEditor] listener write skipped: " + ex.Message);
        }
    }

    private static void WriteListenerFile(HttpListenerResponse response, string absPath, string downloadName)
    {
        var timeout = new Timer(delegate { try { response.Close(); } catch (Exception) { } }, null, 300000, Timeout.Infinite);
        try
        {
            response.StatusCode = 200;
            response.ContentType = "application/zip";
            response.AddHeader("Content-Disposition",
                "attachment; filename=\"" + (downloadName ?? "export.zip") + "\"");
            using (var file = File.OpenRead(absPath))
            {
                response.ContentLength64 = file.Length;
                if (response.OutputStream.CanTimeout) response.OutputStream.WriteTimeout = 30000;
                var buffer = new byte[65536];
                int count;
                while ((count = file.Read(buffer, 0, buffer.Length)) > 0)
                    response.OutputStream.Write(buffer, 0, count);
            }
        }
        catch (ThreadAbortException) { throw; }
        catch (Exception ex)
        {
            Debug.LogWarning("[LayoutEditor] listener file write failed: " + ex.Message);
        }
        finally { timeout.Dispose(); try { response.Close(); } catch (Exception) { } }
    }

    /// <summary>Web 前端导出产物（exports/）与导出状态在监听线程直接读文件并响应。
    ///  3000+ 装饰小图若走主线程队列会明显拖慢场景加载/写回；导出期间主线程泵也会被
    ///  构建阻塞。这里纯文件 I/O + 只读状态快照，与 set 导出 fast-path 同口径。</summary>
    private static bool TryServeWebAssetsFastPath(HttpListenerContext context)
    {
        try
        {
            var request = context.Request;
            if (request.HttpMethod != "GET")
                return false;
            var path = request.Url.AbsolutePath;

            if (path == "/api/web-assets/export/status")
            {
                context.Response.Headers.Add("Access-Control-Allow-Origin", "*");
                context.Response.Headers.Add("Cache-Control", "no-store");
                WriteListenerJson(context.Response, 200,
                    LayoutEditorJson.ToJson(LayoutEditorWebAssetExporter.GetStatus()));
                return true;
            }

            string exportsRoot;
            if (!LayoutEditorPaths.TryGetCachedExportsRoot(out exportsRoot))
                return false;

            string rel = null;
            if (path.StartsWith("/api/web-assets/decor/", StringComparison.Ordinal))
                rel = "decor/" + path.Substring("/api/web-assets/decor/".Length);
            else if (path.StartsWith("/api/counter-skins/icons/", StringComparison.Ordinal))
                rel = "counter-skins/icons/" + path.Substring("/api/counter-skins/icons/".Length);
            else if (path.StartsWith("/api/counter-skins/icon/", StringComparison.Ordinal))
                rel = "counter-skins/icons/" + path.Substring("/api/counter-skins/icon/".Length);
            else if (path.StartsWith("/api/counter-skins/3d/", StringComparison.Ordinal))
                rel = "counter-skins/" + path.Substring("/api/counter-skins/3d/".Length);
            else if (path.StartsWith("/api/web-assets/food-icons/", StringComparison.Ordinal))
                rel = "food-icons/" + path.Substring("/api/web-assets/food-icons/".Length);
            if (rel == null || rel.Length == 0)
                return false;

            rel = Uri.UnescapeDataString(rel).Replace('\\', '/');

            // 允许 ../_textures/... 这类相对路径：GetFullPath 归一化后必须仍落在 exports/ 内。
            string abs = Path.GetFullPath(Path.Combine(exportsRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!LayoutEditorPaths.IsPathUnderRoot(abs, exportsRoot))
                return false;

            var response = context.Response;
            response.Headers.Add("Access-Control-Allow-Origin", "*");
            response.Headers.Add("Cache-Control", "no-store");
            if (!File.Exists(abs))
            {
                response.StatusCode = 404;
                response.ContentLength64 = 0;
                response.OutputStream.Close();
                return true;
            }

            byte[] bytes = File.ReadAllBytes(abs);
            bool isJson = abs.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            bool isPng = abs.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            bool isObjOrMtl = abs.EndsWith(".obj", StringComparison.OrdinalIgnoreCase)
                || abs.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase);
            bool isDecorModel = rel.StartsWith("decor/models/", StringComparison.OrdinalIgnoreCase);
            response.StatusCode = 200;
            response.ContentType = isJson ? "application/json; charset=utf-8"
                : (isPng ? "image/png" : (isObjOrMtl ? "text/plain; charset=utf-8" : "application/octet-stream"));
            if (isJson || isDecorModel)
                response.Headers["Cache-Control"] = "no-cache";
            else
                response.Headers["Cache-Control"] = "public, max-age=31536000, immutable";
            response.ContentLength64 = bytes.Length;
            response.OutputStream.Write(bytes, 0, bytes.Length);
            response.OutputStream.Close();
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[LayoutEditor] web assets fast-path: " + ex.Message);
            try
            {
                context.Response.StatusCode = 500;
                context.Response.ContentLength64 = 0;
                context.Response.OutputStream.Close();
            }
            catch { }
            return true;
        }
    }

    private void HandleRequest(HttpListenerContext context, string mcpBody = null)
    {
        _responseSent = false;
        var request = context.Request;
        var response = context.Response;
        response.Headers.Add("Access-Control-Allow-Origin", "*");
        response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
        response.Headers.Add("Access-Control-Allow-Headers", "Content-Type");

        if (request.HttpMethod == "OPTIONS")
        {
            WriteText(response, 204, "");
            return;
        }

        try
        {
            var path = request.Url.AbsolutePath;
            bool readOnly = request.QueryString["readOnly"] == "true";
            if (readOnly && request.HttpMethod == "GET" && (path == "/api/level-recipes" || path == "/api/scene/layout"))
            {
                // 检查不能切场景或读取另一关的 manager，当前关不匹配时让调用方重新确认。
                var requested = (request.QueryString["assetPath"] ?? "").Replace('\\', '/');
                if (string.IsNullOrEmpty(requested) || requested != EditorSceneManager.GetActiveScene().path)
                {
                    WriteJson(response, 409, LayoutEditorJson.ToJson(new ApiErrorDto {
                        error = "只读检查要求目标关卡是 Unity 当前场景，请先打开该关卡。"
                    }));
                    return;
                }
            }
            if (path == "/api/mcp/manifest" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorMcpApi.ManifestJson());
                return;
            }

            if (path == "/api/mcp/tools" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, "{\"tools\":" + LayoutEditorMcpApi.ToolsJson() + "}");
                return;
            }

            if (path == "/api/mcp" && request.HttpMethod == "POST")
            {
                var rpcJson = HandleMcpRpc(mcpBody ?? ReadBody(request, 8 * 1024 * 1024));
                WriteJson(response, 200, rpcJson);
                return;
            }

            if (path == "/api/health")
            {
                var staticReady = LayoutEditorPaths.IsWebDistReady();
                WriteJson(response, 200,
                    "{\"ok\":true,\"port\":" + Port + ",\"static\":" + (staticReady ? "true" : "false") +
                    ",\"recipeApi\":true,\"hordeSmartConfigVersion\":1" +
                    ",\"schemaVersion\":" + LayoutEditorRecipeKnowledge.BridgeSchemaVersion +
                    ",\"knowledgeLoaded\":" + (LayoutEditorRecipeKnowledge.KnowledgeFileLoaded ? "true" : "false") +
                    ",\"dictionaryLoaded\":" + (LayoutEditorManualLookup.DictionaryLoaded ? "true" : "false") +
                    "}");
                return;
            }

            if (path == "/api/level-sets" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(ScanLevelSetScenes()));
                return;
            }

            if (path == "/api/recipes/salad-sauce" && (request.HttpMethod == "GET" || request.HttpMethod == "POST"))
            {
                string operation = request.QueryString["operation"];
                if (operation == "build" && request.HttpMethod == "POST")
                    WriteJson(response, 200, LayoutEditorSaladSauceFactory.StartBundleBuild());
                else if (operation == "status" && request.HttpMethod == "GET")
                    WriteJson(response, 200, LayoutEditorSaladSauceFactory.BundleBuildStatus());
                else if (!string.IsNullOrEmpty(operation))
                    WriteJson(response, 400, "{\"ok\":false,\"error\":\"Unknown salad factory operation/method\"}");
                else
                    WriteJson(response, 200, LayoutEditorSaladSauceFactory.Run(request.HttpMethod == "POST" ? "rebuild" : "validate"));
                return;
            }

            if (path == "/api/env/status" && request.HttpMethod == "GET")
            {
                // 启动环境一次性自检：音频导出、游戏 bundle、dump 清单等
                // 依赖可用性一次返回，前端启动时拉取一次即可（依赖检查/版本徽标共用）。
                WriteJson(response, 200, LayoutEditorJson.ToJson(BuildEnvStatus(Port)));
                return;
            }

            if (path == "/api/grid" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorGridReader.ReadFromActiveScene()));
                return;
            }

            if (path == "/api/catalog/ingredients" && request.HttpMethod == "GET")
            {
                var levelSet = request.QueryString["levelSet"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCatalogApi.ScanIngredients(levelSet, readOnly)));
                return;
            }

            if (path == "/api/catalog/floor-materials" && request.HttpMethod == "GET")
            {
                var levelSet = request.QueryString["levelSet"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorFloorMaterialsApi.Scan(levelSet)));
                return;
            }

            if (path == "/api/catalog/questionmarks" && request.HttpMethod == "GET")
            {
                var dir = "Assets/commonW1/question_mark";
                var list = new List<QuestionMarkStyleDto>();
                if (AssetDatabase.IsValidFolder(dir))
                {
                    foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
                    {
                        var p = AssetDatabase.GUIDToAssetPath(guid);
                        var name = System.IO.Path.GetFileNameWithoutExtension(p);
                        list.Add(new QuestionMarkStyleDto
                        {
                            name = name,
                            guid = guid,
                            isDefault = name == "question_mark_chef_hat"
                        });
                    }
                    list.Sort(delegate(QuestionMarkStyleDto a, QuestionMarkStyleDto b)
                    {
                        return string.CompareOrdinal(a.name, b.name);
                    });
                }
                WriteJson(response, 200, LayoutEditorJson.ToJson(new QuestionMarkStyleListDto { items = list.ToArray() }));
                return;
            }

            if (path == "/api/catalog/questionmarks/icon" && request.HttpMethod == "GET")
            {
                var iconGuid = request.QueryString["guid"];
                var iconPath = string.IsNullOrEmpty(iconGuid) ? null : AssetDatabase.GUIDToAssetPath(iconGuid);
                if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
                {
                    WritePngFile(response, iconPath);
                }
                else
                {
                    WriteJson(response, 404, "{\"error\":\"question mark icon not found\"}");
                }
                return;
            }

            // 空气候卡片图标（Assets/commonW1/random_crate/air_icon.png）：固定路径直读
            // 回源 PNG——不依赖 AssetDatabase 导入，Unity refresh 前即可用；web 侧
            // 404 时回落「∅ 空气」文字占位，图标缺失不阻塞功能。编辑器 UI 专用，
            // 不设 assetBundleName → 不进 commonw1 游戏包。
            if (path == "/api/catalog/crate-air/icon" && request.HttpMethod == "GET")
            {
                var airIconPath = "Assets/commonW1/random_crate/air_icon.png";
                if (File.Exists(airIconPath))
                {
                    WritePngFile(response, airIconPath);
                }
                else
                {
                    WriteJson(response, 404, "{\"error\":\"crate air icon not found\"}");
                }
                return;
            }

            if (path == "/api/recipes" && request.HttpMethod == "GET")
            {
                var levelSet = request.QueryString["levelSet"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCatalogApi.ScanRecipes(levelSet, readOnly)));
                return;
            }

            if (path == "/api/level-recipes" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"];
                if (!readOnly && !string.IsNullOrEmpty(assetPath))
                    OpenSceneIfNeeded(assetPath);
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCatalogApi.GetLevelRecipes(assetPath, readOnly)));
                return;
            }

            // ---- Optional / Matchlist 手动管理（菜谱管理两个 tab）----

            if (path == "/api/level/optional-presets" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCatalogApi.GetOptionalPresets()));
                return;
            }

            if (path == "/api/level/optional-items" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelOptionalItemsUpdateDto>(body);
                LayoutEditorWriteBackHistory.BeginForInfo("optional-items", dto != null ? dto.levelInfoAssetPath : null);
                var err = LayoutEditorCatalogApi.SetOptionalItems(dto);
                if (!string.IsNullOrEmpty(err)) LayoutEditorWriteBackHistory.Abort();
                else LayoutEditorWriteBackHistory.CommitNow();
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/recipes/compute-burger-optionals" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<BurgerOptionalComputeRequestDto>(body);
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCatalogApi.ComputeBurgerOptionalFill(dto)));
                return;
            }

            if (path == "/api/recipes/compute-pizza-optionals" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<BurgerOptionalComputeRequestDto>(body);
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCatalogApi.ComputePizzaOptionalFill(dto)));
                return;
            }

            if (path == "/api/level/burger-optional" && request.HttpMethod == "GET")
            {
                var levelInfo = request.QueryString["levelInfoAssetPath"];
                var def = LayoutEditorBurgerApi.GetLevelBurgerOptionalDefinition(levelInfo);
                if (def == null)
                {
                    WriteJson(response, 404, "{\"error\":\"BurgerOptional not found\"}");
                    return;
                }
                WriteJson(response, 200, LayoutEditorJson.ToJson(def));
                return;
            }

            // 按当前菜谱引用推断需要的 DLC 匹配表（只算不写，供 Matchlist tab 提示 + 一键补全）。
            if (path == "/api/level/matchlists/suggest" && request.HttpMethod == "GET")
            {
                var levelInfo = request.QueryString["levelInfoAssetPath"];
                WriteJson(response, 200, LayoutEditorJson.ToJson(
                    LayoutEditorMatchlistMap.SuggestDto(levelInfo)));
                return;
            }

            if (path == "/api/level/matchlists" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelMatchlistsUpdateDto>(body);
                LayoutEditorWriteBackHistory.BeginForInfo("matchlists", dto != null ? dto.levelInfoAssetPath : null);
                var err = LayoutEditorCatalogApi.SetMatchlists(dto);
                if (!string.IsNullOrEmpty(err)) LayoutEditorWriteBackHistory.Abort();
                else LayoutEditorWriteBackHistory.CommitNow();
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level-recipes" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var update = JsonUtility.FromJson<LevelRecipesUpdateDto>(body);
                LayoutEditorWriteBackHistory.BeginForInfo("level-recipes", update != null ? update.levelInfoAssetPath : null);
                string note;
                var recipeErr = LayoutEditorCatalogApi.SetLevelRecipes(update, out note);
                if (!string.IsNullOrEmpty(recipeErr))
                {
                    LayoutEditorWriteBackHistory.Abort();
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = recipeErr }));
                    return;
                }

                LayoutEditorWriteBackHistory.CommitNow();
                WriteJson(response, 200, LayoutEditorJson.ToJson(new ApiOkDto { ok = true, message = note }));
                return;
            }

            if (path == "/api/scene/layout" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"];
                if (!readOnly && !string.IsNullOrEmpty(assetPath))
                    OpenSceneIfNeeded(assetPath);

                var doc = SceneLayoutExporter.ExportActiveScene();
                // 分 P：合并 part_level~/part_level.json（partLevel + 物件/地板 partId 盖章）。
                LayoutEditorPartLevelStore.MergeIntoExport(doc);
                LogDispenserTrace("GET /api/scene/layout 导出", doc);
                LogExportDiagnostics("GET 导出", doc);
                WriteJson(response, 200, LayoutEditorJson.ToJson(doc));
                return;
            }

            if (path == "/api/scene/layout" && request.HttpMethod == "POST")
            {
                // 写回入口：先看 Play，再解析和校验。Play 中整次拒绝，不进入后续写盘。
                var playBlock = LayoutEditorSafety.PlayModeWriteBlockReason();
                if (!string.IsNullOrEmpty(playBlock))
                {
                    ReadBody(request);
                    LayoutEditorLog.LogWarning("[LayoutEditor] " + playBlock);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = playBlock }));
                    return;
                }

                var body = ReadBody(request);
                var doc = LayoutEditorJson.ParseLayoutDocument(body);
                LogDispenserTrace("POST /api/scene/layout 解析", doc);
                LogExportDiagnostics("POST 解析", doc);

                // 写回强校验（web 侧同款规则的后端兜底，防绕过）：
                // 普通食材箱（含背包）必须配 1 种食材；随机食材箱必须 ≥2 种候选。
                var validationError = ValidateWebBackpackConfigs(doc) ?? ValidateDispenserConfigs(doc) ?? ValidateKettleConfigs(doc) ?? ValidateSpeedControlConfigs(doc);
                if (validationError != null)
                {
                    LayoutEditorLog.LogWarning("[随机箱链路] " + validationError);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = validationError }));
                    return;
                }
                // 传送门方向强校验（web 侧同款规则的后端兜底）：出口必须有效，
                // 「仅作为出口」的门必须被某扇入口门指向——否则写回链会把它降级成装饰件。
                var teleportalError = ValidateTeleportalConfigs(doc);
                if (teleportalError != null)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] " + teleportalError);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = teleportalError }));
                    return;
                }
                // 空气斜坡强校验：坡角 >58° 的命中会被 GroundCast 丢弃（玩家走不上去）。
                var slopeError = ValidateAirSlopeConfigs(doc);
                if (slopeError != null)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] " + slopeError);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = slopeError }));
                    return;
                }
                // 随机触发器强校验（web 侧同款规则的后端兜底）：候选 ≥2、信号名
                // 非空、权重 ≥0、参数模式字段完整、目标不得指向自身节点。
                var rtError = ValidateRandomTriggerConfigs(doc);
                if (rtError != null)
                {
                    LayoutEditorLog.LogWarning("[LayoutEditor] " + rtError);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = rtError }));
                    return;
                }
                // 分 P 不可逆守卫（后端兜底）：已保存的分 P 关卡不允许降级 / parts 清空。
                var partDowngradeError = LayoutEditorPartLevelStore.ValidateNotDowngrade(doc.sceneAssetPath, doc);
                if (partDowngradeError != null)
                {
                    LayoutEditorLog.LogWarning("[PartLevel] " + partDowngradeError);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = partDowngradeError }));
                    return;
                }
                var snap = 0.01f;
                var snapStr = request.QueryString["snap"];
                if (!string.IsNullOrEmpty(snapStr))
                    float.TryParse(snapStr, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out snap);

                bool syncWalkable = request.QueryString["syncWalkable"] == "1";
                // Layer-scoped write-back: only = items | decor | floors (default: full).
                var only = request.QueryString["only"];
                if (string.IsNullOrEmpty(only) && request.QueryString["itemsOnly"] == "1")
                    only = "items";

                ApiApplyResultDto applyResult;
                string applyError;
                applyResult = ApplySceneDocument(doc, snap, syncWalkable, only, out applyError);
                if (!string.IsNullOrEmpty(applyError))
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = applyError }));
                    return;
                }
                // 分 P：写回成功后按写回结果重盖章落盘（part_level~/part_level.json）。
                // 普关且无存档时为 no-op；scoped 写回与旧章合并、场景已删物件自动清章。
                LayoutEditorPartLevelStore.SaveAfterApply(doc.sceneAssetPath, doc);
                WriteJson(response, 200, LayoutEditorJson.ToJson(applyResult));
                return;
            }

            if (path == "/api/scene/camera/repair" && request.HttpMethod == "POST")
            {
                var dto = JsonUtility.FromJson<CameraRepairRequestDto>(ReadBody(request));
                CameraRepairResultDto result;
                var error = LayoutEditorCameraRepair.Repair(dto != null ? dto.sceneAssetPath : null, out result);
                if (error != null)
                    WriteAdminResult(response, error);
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/scene/repair-broken" && request.HttpMethod == "POST")
            {
                var assetPath = request.QueryString["assetPath"];
                if (!string.IsNullOrEmpty(assetPath))
                    OpenSceneIfNeeded(assetPath);
                // 写回历史：修复是立即落盘操作，独立成一条记录（场景语义前后对比）。
                var repairedScenePath = EditorSceneManager.GetActiveScene().path;
                var repairedInfo = LayoutEditorLevelInfoResolver.ResolveForScene(repairedScenePath);
                LayoutEditorWriteBackHistory.Begin("repair", repairedScenePath, repairedInfo);
                LayoutEditorWriteBackHistory.SupplySemanticBefore(repairedScenePath);
                var removed = LayoutEditorSceneRepair.RemoveBrokenPrefabInstances();
                LayoutEditorWriteBackHistory.SupplySemanticAfter(repairedScenePath);
                LayoutEditorWriteBackHistory.CommitNow();
                WriteJson(response, 200, "{\"ok\":true,\"removed\":" + removed + "}");
                return;
            }

            if (path == "/api/catalog/music" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanMusic()));
                return;
            }

            if (path == "/api/catalog/audio-directories" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanAudioDirectories()));
                return;
            }

            if (path == "/api/catalog/ambiences" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanAmbiences()));
                return;
            }

            if (path == "/api/catalog/death-effects" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanDeathEffects()));
                return;
            }

            if (path == "/api/sets" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanSets()));
                return;
            }

            // 写回历史（关卡管理「工具与历史」弹窗）：list = 某关最近记录清单（含 diff 概要计数），
            // detail = 单条完整 meta + diff。
            if (path == "/api/writeback/history" && request.HttpMethod == "GET")
            {
                var set = request.QueryString["set"];
                var level = request.QueryString["level"];
                if (string.IsNullOrEmpty(set) || string.IsNullOrEmpty(level))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "缺少 set / level 参数。" }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorWriteBackHistory.ListRecords(set, level)));
                return;
            }

            if (path == "/api/writeback/history/detail" && request.HttpMethod == "GET")
            {
                var set = request.QueryString["set"];
                var level = request.QueryString["level"];
                var record = request.QueryString["record"];
                if (string.IsNullOrEmpty(set) || string.IsNullOrEmpty(level) || string.IsNullOrEmpty(record))
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "缺少 set / level / record 参数。" }));
                    return;
                }
                var detail = LayoutEditorWriteBackHistory.ReadRecord(set, level, record);
                if (detail == null)
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "未找到该写回历史记录。" }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(detail));
                return;
            }

            // 完整布局文档（恢复到画布用；side = before | after）。
            if (path == "/api/writeback/history/doc" && request.HttpMethod == "GET")
            {
                var set = request.QueryString["set"];
                var level = request.QueryString["level"];
                var record = request.QueryString["record"];
                var side = request.QueryString["side"];
                if (string.IsNullOrEmpty(set) || string.IsNullOrEmpty(level) || string.IsNullOrEmpty(record) || string.IsNullOrEmpty(side))
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "缺少 set / level / record / side 参数。" }));
                    return;
                }
                var docJson = LayoutEditorWriteBackHistory.ReadDocument(set, level, record, side);
                if (docJson == null)
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "该记录没有可恢复的完整快照。" }));
                else
                    WriteJson(response, 200, docJson);
                return;
            }

            if (path.StartsWith("/api/sets/", StringComparison.Ordinal) && path.EndsWith("/levels", StringComparison.Ordinal) && request.HttpMethod == "GET")
            {
                var rest = path.Substring("/api/sets/".Length);
                var setName = Uri.UnescapeDataString(rest.Substring(0, rest.Length - "/levels".Length));
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanLevels(setName)));
                return;
            }

            // 每关依赖资源统计：场景 guid 引用 + LevelInfoSO 菜谱/食材引用，按来源库
            // （common01-04 / commonW1…N / custom）分组去重计数。纯只读，不开场景。
            if (path.StartsWith("/api/sets/", StringComparison.Ordinal) && path.EndsWith("/resource-stats", StringComparison.Ordinal) && request.HttpMethod == "GET")
            {
                var rest = path.Substring("/api/sets/".Length);
                var setName = Uri.UnescapeDataString(rest.Substring(0, rest.Length - "/resource-stats".Length));
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanResourceUsage(setName)));
                return;
            }

            if (path == "/api/set/create" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelSetCreateDto>(body);
                var err = LayoutEditorLevelAdminApi.CreateSet(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/set/info" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelSetInfoUpdateDto>(body);
                var err = LayoutEditorLevelAdminApi.UpdateSetInfo(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/set/delete" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelSetCreateDto>(body);
                var err = LayoutEditorLevelAdminApi.DeleteSet(dto != null ? dto.setName : null);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/set/export" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<SetExportStartDto>(body);
                // setNames（多集合并导出）非空时优先，否则回落单集 setName。
                var setNames = new List<string>();
                if (dto != null && dto.setNames != null && dto.setNames.Count > 0)
                    setNames.AddRange(dto.setNames);
                else if (dto != null && !string.IsNullOrEmpty(dto.setName))
                    setNames.Add(dto.setName);
                var err = LayoutEditorSetExporter.StartExport(
                    setNames,
                    dto != null ? dto.mode : "all",
                    dto != null ? dto.depsVersion : null,
                    dto != null ? dto.selectedLevels : null);
                if (!string.IsNullOrEmpty(err)) WriteAdminResult(response, err);
                else WriteJson(response, 200, "{\"ok\":true,\"exportId\":\"" + LayoutEditorSetExporter.GetStatus().exportId + "\"}");
                return;
            }

            // 依赖包清单（deps 模式导出弹窗展示用）：条目/存在性/大小 + 运行时编译状态 +
            // 上次打包版本。只读文件系统，常规主线程泵分派即可（弹窗打开时无构建阻塞）。
            if (path == "/api/set/export/deps-manifest" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorSetExporter.BuildDepsManifest()));
                return;
            }

            // ---- CustomStub（随机食材箱等关卡代码）web 工具：导出弹窗三按钮 ----
            // 解耦：经 CustomStubApi 钩子软调用（CustomStubHttpApi 注册），未安装时 501。
            // copy/compile 会先应答再 delayCall 触发域重载，前端需容忍连接重置。
            if (path == "/api/set/stub/status" && request.HttpMethod == "GET")
            {
                if (CustomStubApi == null)
                {
                    WriteJson(response, 501, "{\"ok\":false,\"error\":\"CustomStub 未安装\"}");
                    return;
                }
                WriteJson(response, 200, CustomStubApi("status", request.QueryString["set"] ?? ""));
                return;
            }
            if ((path == "/api/set/stub/copy" || path == "/api/set/stub/compile") && request.HttpMethod == "POST")
            {
                if (CustomStubApi == null)
                {
                    WriteJson(response, 501, "{\"ok\":false,\"error\":\"CustomStub 未安装\"}");
                    return;
                }
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<SetExportStartDto>(body);
                var action = path.EndsWith("/compile", StringComparison.Ordinal) ? "compile" : "copy";
                WriteJson(response, 200, CustomStubApi(action, dto != null ? dto.setName : null));
                return;
            }

            if (path == "/api/level" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"];
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.GetLevel(assetPath)));
                return;
            }

            if (path == "/api/level/bundles" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"];
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.AnalyzeBundles(assetPath)));
                return;
            }

            if (path == "/api/level/delete-preview" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"];
                var levelId = request.QueryString["levelId"];
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.PreviewDeleteLevel(setName, levelId)));
                return;
            }

            if (path == "/api/level/delete-preview-batch" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelDeleteBatchDto>(body);
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.PreviewDeleteLevels(dto)));
                return;
            }

            if (path == "/api/level/create" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelCreateDto>(body);
                var err = LayoutEditorLevelAdminApi.CreateLevel(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/rename" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelRenameDto>(body);
                var err = LayoutEditorLevelAdminApi.RenameLevel(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/info" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelInfoUpdateDto>(body);
                // 写回历史：立即落盘的 info 变更，独立成一条记录。
                LayoutEditorWriteBackHistory.BeginForInfo("level-info", dto != null ? dto.assetPath : null);
                var err = LayoutEditorLevelAdminApi.UpdateLevelInfo(dto);
                if (!string.IsNullOrEmpty(err)) LayoutEditorWriteBackHistory.Abort();
                else LayoutEditorWriteBackHistory.CommitNow();
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/config" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelConfigUpdateDto>(body);
                LayoutEditorWriteBackHistory.BeginForInfo("level-config", dto != null ? dto.assetPath : null);
                var err = LayoutEditorLevelAdminApi.UpdateLevelConfig(dto);
                if (!string.IsNullOrEmpty(err)) LayoutEditorWriteBackHistory.Abort();
                else LayoutEditorWriteBackHistory.CommitNow();
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/mode-config" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"];
                WriteJson(response, 200, LayoutEditorLevelModeStore.ToJson(
                    LayoutEditorLevelAdminApi.GetLevelModeConfig(assetPath)));
                return;
            }

            if (path == "/api/level/horde-smart-preview" && request.HttpMethod == "POST")
            {
                try
                {
                    var preview = ParseHordeSmartPreview(ReadBody(request, LayoutEditorLevelModeStore.MaxJsonBytes));
                    WriteJson(response, 200, LayoutEditorHordeSmartConfig.ToPreviewJson(LayoutEditorHordeSmartConfig.Preview(preview)));
                }
                catch (ArgumentException ex) { WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = ex.Message })); }
                catch (InvalidDataException ex) { WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = ex.Message })); }
                catch (InvalidOperationException ex) { WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = ex.Message })); }
                return;
            }

            if (path == "/api/level/mode-config" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request, LayoutEditorLevelModeStore.MaxJsonBytes);
                ValidateMcpModeJson(body, typeof(LevelModeConfigDto));
                var dto = LayoutEditorLevelModeStore.ParseJson(body);
                var assetPath = dto != null ? dto.assetPath : null;
                LayoutEditorWriteBackHistory.BeginForInfo("level-mode-config", assetPath);
                var err = LayoutEditorLevelAdminApi.UpdateLevelModeConfig(assetPath, dto);
                if (!string.IsNullOrEmpty(err)) LayoutEditorWriteBackHistory.Abort();
                else LayoutEditorWriteBackHistory.CommitNow();
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/mode" && request.HttpMethod == "POST")
            {
                var dto = JsonUtility.FromJson<LevelModeChangeDto>(ReadBody(request, 16384));
                WriteAdminResult(response, LayoutEditorLevelAdminApi.ChangeLevelMode(dto));
                return;
            }

            if (path == "/api/level/audio" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelAudioUpdateDto>(body);
                var audioScene = dto != null ? dto.sceneAssetPath : null;
                var audioInfo = string.IsNullOrEmpty(audioScene)
                    ? null
                    : LayoutEditorLevelInfoResolver.ResolveForScene(audioScene);
                LayoutEditorWriteBackHistory.Begin("level-audio", audioScene, audioInfo);
                var err = LayoutEditorLevelAdminApi.UpdateLevelAudio(dto);
                if (!string.IsNullOrEmpty(err)) LayoutEditorWriteBackHistory.Abort();
                else LayoutEditorWriteBackHistory.CommitNow();
                WriteAdminResult(response, err);
                return;
            }

            // ---------- Custom level BGM (data/bgm/) ----------
            if (path == "/api/level/music/custom" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["set"] ?? "";
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ListCustomMusic(setName)));
                return;
            }

            if (path == "/api/level/music/custom/upload" && request.HttpMethod == "POST")
            {
                var setName = request.QueryString["set"] ?? "";
                var rawFile = request.QueryString["file"] ?? "";
                byte[] data;
                try { data = ReadBodyBytes(request, LayoutEditorLevelAdminApi.CustomBgmMaxBytes); }
                catch (System.Exception ex)
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "读取上传内容失败：" + ex.Message }));
                    return;
                }
                if (data == null)
                {
                    WriteJson(response, 413, LayoutEditorJson.ToJson(new ApiErrorDto { error = "上传内容超过上限 20MB。" }));
                    return;
                }
                CustomMusicUploadResultDto result;
                var err = LayoutEditorLevelAdminApi.SaveCustomMusic(setName, rawFile, data, out result);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/music/custom/delete" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomMusicDeleteDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.DeleteCustomMusic(dto.setName, dto.fileName);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/delete" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelDeleteDto>(body);
                var err = LayoutEditorLevelAdminApi.DeleteLevel(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/delete-batch" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelDeleteBatchDto>(body);
                var err = LayoutEditorLevelAdminApi.DeleteLevels(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/reorder" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelReorderDto>(body);
                var err = LayoutEditorLevelAdminApi.ReorderLevels(dto);
                WriteAdminResult(response, err);
                return;
            }

            // ---------- 关卡分组（关卡 data 目录 group~/group.json，4.0.0.19（原 4.8.0）；仅展示覆盖层） ----------

            if (path == "/api/level/group" && request.HttpMethod == "GET")
            {
                LevelGroupResultDto result;
                var err = LayoutEditorLevelAdminApi.ReadLevelGroup(request.QueryString["assetPath"], out result);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/group-save" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelGroupSaveDto>(body);
                var err = LayoutEditorLevelAdminApi.SaveLevelGroups(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/reload" && request.HttpMethod == "POST")
            {
                LayoutEditorLevelAdminApi.Reload();
                WriteJson(response, 200, "{\"ok\":true}");
                return;
            }

            // 触发 AssetDatabase.Refresh：导入外部修改的脚本/资源并重编译。
            // 若有脚本变动，编译引发的 domain reload 会中断本请求（客户端收到
            // 连接重置或空回复属预期），服务由看门狗在 reload 后自动拉起。
            if (path == "/api/compile" && request.HttpMethod == "POST")
            {
                WriteJson(response, 200, "{\"ok\":true,\"reloading\":true}");
                AssetDatabase.Refresh();
                return;
            }

            if (path == "/api/scene/death" && request.HttpMethod == "POST")
            {
                var playBlock = LayoutEditorSafety.PlayModeWriteBlockReason();
                if (!string.IsNullOrEmpty(playBlock))
                {
                    ReadBody(request);
                    LayoutEditorLog.LogWarning("[LayoutEditor] " + playBlock);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = playBlock }));
                    return;
                }
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<DeathThemeDto>(body);
                // 写回历史：归并进同一次逻辑写回的进行中记录（心跳 + endpoints 登记）。
                LayoutEditorWriteBackHistory.Touch("death", dto != null ? dto.sceneAssetPath : null);
                var err = LayoutEditorLevelAdminApi.SetDeathTheme(dto != null ? dto.sceneAssetPath : null, dto != null ? dto.theme : null);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/scene/killplane" && request.HttpMethod == "POST")
            {
                var playBlock = LayoutEditorSafety.PlayModeWriteBlockReason();
                if (!string.IsNullOrEmpty(playBlock))
                {
                    ReadBody(request);
                    LayoutEditorLog.LogWarning("[LayoutEditor] " + playBlock);
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = playBlock }));
                    return;
                }
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<KillPlaneBoundsDto>(body);
                LayoutEditorWriteBackHistory.Touch("killplane", dto != null ? dto.sceneAssetPath : null);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.SetKillPlaneBounds(dto.sceneAssetPath, dto.cx, dto.cz, dto.sx, dto.sz);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/level/image-upload" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<ImageUploadDto>(body);
                string texturePath;
                var err = LayoutEditorLevelAdminApi.UploadImageFloor(
                    dto != null ? dto.setName : null,
                    dto != null ? dto.fileName : null,
                    dto != null ? dto.base64 : null,
                    out texturePath);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new ImageUploadResultDto { texturePath = texturePath }));
                return;
            }

            if (path == "/api/level/screenshot-upload" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<ScreenshotUploadDto>(body);
                LayoutEditorWriteBackHistory.BeginForInfo("screenshot", dto != null ? dto.assetPath : null);
                string texturePath;
                var err = LayoutEditorLevelAdminApi.UploadScreenshot(
                    dto != null ? dto.assetPath : null,
                    dto != null ? dto.fileName : null,
                    dto != null ? dto.base64 : null,
                    out texturePath);
                if (!string.IsNullOrEmpty(err))
                {
                    LayoutEditorWriteBackHistory.Abort();
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                }
                else
                {
                    LayoutEditorWriteBackHistory.CommitNow();
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new ScreenshotUploadResultDto { texturePath = texturePath }));
                }
                return;
            }

            // 汇总页导出背景图：写进关卡 data 目录的 summary_bg~（Unity 忽略的目录，
            // 不进 AssetBundle）；读取复用下面的 /api/level/data-file。
            if (path == "/api/level/summary-bg-upload" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<SummaryBgUploadDto>(body);
                string bgPath;
                float bgDim;
                string err;
                if (dto == null)
                {
                    err = "缺少参数。";
                    bgPath = "";
                    bgDim = 0f;
                }
                else if (string.IsNullOrEmpty(dto.fileName) || string.IsNullOrEmpty(dto.base64))
                {
                    // 只调遮罩浓度
                    err = LayoutEditorLevelAdminApi.SetSummaryBgDim(dto.assetPath, dto.dim, out bgPath, out bgDim);
                }
                else
                {
                    err = LayoutEditorLevelAdminApi.UploadSummaryBg(dto.assetPath, dto.fileName, dto.base64, dto.dim, out bgPath, out bgDim);
                }
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new SummaryBgResultDto { path = bgPath, dim = bgDim }));
                return;
            }

            if (path == "/api/level/summary-bg-clear" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<SummaryBgUploadDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.ClearSummaryBg(dto.assetPath);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new SummaryBgResultDto { path = "", dim = LayoutEditorLevelAdminApi.SummaryBgDefaultDim }));
                return;
            }

            // ---------- 菜谱分工配置（关卡 data 目录 assignment~/assignment.json） ----------

            if (path == "/api/level/assignment" && request.HttpMethod == "GET")
            {
                AssignmentResultDto result;
                var err = LayoutEditorLevelAdminApi.ReadLevelAssignment(request.QueryString["assetPath"], out result);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/assignment-save" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<AssignmentSaveDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.SaveLevelAssignment(dto.assetPath, dto.json);
                if (!string.IsNullOrEmpty(err))
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                    return;
                }
                AssignmentResultDto result;
                LayoutEditorLevelAdminApi.ReadLevelAssignment(dto.assetPath, out result);
                WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/assignment-clear" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelAssetPathDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.ClearLevelAssignment(dto.assetPath);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new AssignmentResultDto { exists = false, json = "" }));
                return;
            }

            // ---------- 订单顺序（关卡 data 目录 order_seq~/order_seq.json，4.0.0.18（原 4.7.0）；
            //              场景载体由写回/导出时 LayoutEditorOrderSequenceBake 烘焙） ----------

            if (path == "/api/level/order-sequence" && request.HttpMethod == "GET")
            {
                OrderSequenceResultDto result;
                var err = LayoutEditorLevelAdminApi.ReadLevelOrderSequence(request.QueryString["assetPath"], out result);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/order-sequence-save" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<OrderSequenceSaveDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.SaveLevelOrderSequence(dto.assetPath, dto.json);
                if (!string.IsNullOrEmpty(err))
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                    return;
                }
                OrderSequenceResultDto result;
                LayoutEditorLevelAdminApi.ReadLevelOrderSequence(dto.assetPath, out result);
                WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/order-sequence-clear" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelAssetPathDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.ClearLevelOrderSequence(dto.assetPath);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new OrderSequenceResultDto { exists = false, json = "" }));
                return;
            }

            // ---------- 工作量推测（关卡 data 目录 workload~/workload.json） ----------

            if (path == "/api/level/workload" && request.HttpMethod == "GET")
            {
                WorkloadResultDto result;
                var err = LayoutEditorLevelAdminApi.ReadLevelWorkload(request.QueryString["assetPath"], out result);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/workload-save" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<WorkloadSaveDto>(body);
                var err = dto == null ? "缺少参数。" : LayoutEditorLevelAdminApi.SaveLevelWorkload(dto.assetPath, dto.json);
                if (!string.IsNullOrEmpty(err))
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                    return;
                }
                WorkloadResultDto result;
                LayoutEditorLevelAdminApi.ReadLevelWorkload(dto.assetPath, out result);
                WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/workload-clear" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelAssetPathDto>(body);
                var err = dto == null ? "缺少参数。" : LayoutEditorLevelAdminApi.ClearLevelWorkload(dto.assetPath);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new WorkloadResultDto { exists = false, json = "" }));
                return;
            }

            // ---------- 汇总页 readme 说明（关卡 data 目录 readme~/readme.json） ----------

            if (path == "/api/level/readme" && request.HttpMethod == "GET")
            {
                ReadmeResultDto result;
                var err = LayoutEditorLevelAdminApi.ReadLevelReadme(request.QueryString["assetPath"], out result);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/readme-save" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<ReadmeSaveDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.SaveLevelReadme(dto.assetPath, dto.html);
                if (!string.IsNullOrEmpty(err))
                {
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                    return;
                }
                ReadmeResultDto result;
                LayoutEditorLevelAdminApi.ReadLevelReadme(dto.assetPath, out result);
                WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/level/readme-clear" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LevelAssetPathDto>(body);
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorLevelAdminApi.ClearLevelReadme(dto.assetPath);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new ReadmeResultDto { exists = false, html = "" }));
                return;
            }

            if (path == "/api/level/data-file" && request.HttpMethod == "GET")
            {
                // Serve a raw file from the project (used to preview image-floor
                // textures stored in a level set's data dir).
                var rel = request.QueryString["path"];
                string abs;
                string contentType;
                var err = LayoutEditorLevelAdminApi.ResolveProjectFile(rel, out abs, out contentType);
                if (!string.IsNullOrEmpty(err) || !File.Exists(abs))
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = err ?? "文件不存在。" }));
                    return;
                }
                var bytes = File.ReadAllBytes(abs);
                _responseSent = true;
                response.ContentType = contentType;
                response.StatusCode = 200;
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
                response.OutputStream.Close();
                return;
            }

            // ---------- Custom recipe model files (3D 在线预览) ----------

            // 内置模板网格列表（模板网格模式：零建模做夹心模型）。
            if (path == "/api/custom-recipes/model-templates" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(
                    LayoutEditorLevelAdminApi.ListTemplateMeshes()));
                return;
            }

            // 菜谱可预览网格来源（兼容「上传约定目录」与「model 引用共享 prefab」两种形态）。
            if (path == "/api/custom-recipes/model-source" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(
                    LayoutEditorLevelAdminApi.ResolveRecipeModelSource(assetPath)));
                return;
            }

            // 列出菜谱 models 目录内的模型/贴图文件。
            if (path == "/api/custom-recipes/model-files" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? string.Empty;
                var files = LayoutEditorLevelAdminApi.ListCustomRecipeModelFiles(assetPath);
                WriteJson(response, 200, LayoutEditorJson.ToJson(new CustomRecipeModelFileListDto { files = files }));
                return;
            }

            // path-style 文件服务：/api/custom-recipes/model-files/<b64模型目录>/<文件名>
            // （<文件名> 可含子目录，如 Textures/foo.png，供 FBX 内嵌贴图相对路径解析）。
            if (path.StartsWith("/api/custom-recipes/model-files/", StringComparison.Ordinal) && request.HttpMethod == "GET")
            {
                var rest = path.Substring("/api/custom-recipes/model-files/".Length);
                var slash = rest.IndexOf('/');
                if (slash <= 0 || slash >= rest.Length - 1)
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "资源不存在。" }));
                    return;
                }
                var dirAssetPath = "";
                try
                {
                    var b64 = rest.Substring(0, slash).Replace('-', '+').Replace('_', '/');
                    var pad = b64.Length % 4;
                    if (pad > 0)
                        b64 += new string('=', 4 - pad);
                    dirAssetPath = System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(b64));
                }
                catch { }
                var relFile = rest.Substring(slash + 1);
                if (string.IsNullOrEmpty(dirAssetPath) ||
                    !dirAssetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                    dirAssetPath.Contains("..") || relFile.Contains(".."))
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "资源不存在。" }));
                    return;
                }
                var rootAbs = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var fullAbs = Path.GetFullPath(Path.Combine(
                    Path.Combine(rootAbs, dirAssetPath.Replace('/', Path.DirectorySeparatorChar)),
                    relFile.Replace('/', Path.DirectorySeparatorChar)));
                if (!fullAbs.StartsWith(rootAbs, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullAbs))
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "资源不存在。" }));
                    return;
                }
                var ext = Path.GetExtension(fullAbs).ToLowerInvariant();
                var ct = "application/octet-stream";
                switch (ext)
                {
                    case ".fbx":
                    case ".obj": ct = "application/octet-stream"; break;
                    case ".mtl": ct = "text/plain"; break;
                    case ".png": ct = "image/png"; break;
                    case ".jpg":
                    case ".jpeg": ct = "image/jpeg"; break;
                    case ".tga": ct = "image/x-tga"; break;
                }
                var bytes = File.ReadAllBytes(fullAbs);
                _responseSent = true;
                response.ContentType = ct;
                response.StatusCode = 200;
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
                response.OutputStream.Close();
                return;
            }

            // ---------- Web assets export (audio / counter skins / decor) ----------
            if (path == "/api/web-assets/manifest" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(BuildWebAssetsManifest()));
                return;
            }

            if (path == "/api/web-assets/export" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<WebAssetExportStartDto>(body);
                var err = LayoutEditorWebAssetExporter.StartExport(
                    dto != null && dto.force,
                    dto != null ? dto.categories : null);
                if (!string.IsNullOrEmpty(err))
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = err }));
                else
                    WriteJson(response, 200, "{\"ok\":true}");
                return;
            }

            // ---------- Audio stream ----------
            if (path == "/api/audio/exports" && request.HttpMethod == "GET")
            {
                try { ServeAudioExports(response); }
                catch (System.Exception ex) { Debug.LogWarning("Layout Editor audio exports: " + ex.Message); }
                return;
            }

            if (path == "/api/audio/stream" && request.HttpMethod == "GET")
            {
                try { ServeAudioStream(request, response); }
                catch (System.Exception ex) { Debug.LogWarning("Layout Editor audio stream: " + ex.Message); }
                return;
            }

            // ---------- Counter skin 3D assets (exports/counter-skins/, Unity 菜单导出) ----------
            if (path.StartsWith("/api/counter-skins/3d/", System.StringComparison.OrdinalIgnoreCase) && request.HttpMethod == "GET")
            {
                try { ServeCounterSkin3dFile(path, response); }
                catch (System.Exception ex) { Debug.LogWarning("Layout Editor counter-skins/3d: " + ex.Message); }
                return;
            }

            if (path == "/api/level/music/custom/stream" && request.HttpMethod == "GET")
            {
                try { ServeCustomMusicStream(request, response); }
                catch (System.Exception ex) { Debug.LogWarning("Layout Editor custom music stream: " + ex.Message); }
                return;
            }

            // ---------- Icon status ----------

            if (path == "/api/icons/status" && request.HttpMethod == "GET")
            {
                try { ServeIconsStatus(response); }
                catch (System.Exception ex) { Debug.LogWarning("Layout Editor icons status: " + ex.Message); }
                return;
            }

            // ---------- Web 内置菜谱管理 ----------

            if (path == "/api/web-recipes" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanWebRecipeLibrary(setName)));
                return;
            }

            if (path == "/api/web-recipes/install" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<WebRecipeInstallDto>(body);
                var err = dto == null ? "缺少参数。" : LayoutEditorCustomIngredients.InstallRecipes(dto.setName, dto.ids);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/web-recipes/uninstall" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<WebRecipeUninstallDto>(body);
                var result = dto == null
                    ? new WebRecipeUninstallResultDto { ok = false, error = "缺少参数。" }
                    : LayoutEditorCustomIngredients.UninstallRecipes(dto.setName, dto.ids);
                WriteJson(response, result.ok ? 200 : 400, LayoutEditorJson.ToJson(result));
                return;
            }

            // ---------- Custom Content Management（食材/锅具/工作台/水槽/托盘/备餐/分料机） ----------

            if (path == "/api/custom-content/templates" && request.HttpMethod == "GET")
            {
                var kind = request.QueryString["kind"] ?? "";
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCustomContentApi.GetTemplates(kind)));
                return;
            }

            if (path == "/api/custom-content/meta" && request.HttpMethod == "GET")
            {
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCustomContentApi.GetMeta()));
                return;
            }

            if (path == "/api/custom-content/list" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? "";
                var kind = request.QueryString["kind"] ?? "";
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCustomContentApi.List(setName, kind)));
                return;
            }

            if (path == "/api/custom-content/options" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? "";
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCustomContentApi.GetOptions(setName)));
                return;
            }

            if (path == "/api/custom-content/hierarchy" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? "";
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCustomContentApi.GetHierarchy(assetPath)));
                return;
            }

            if (path == "/api/custom-content/catalog" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? "";
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCustomContentApi.GetCatalog(setName)));
                return;
            }

            if (path == "/api/custom-content/icon" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? "";
                string abs;
                string contentType;
                var err = LayoutEditorCustomContentApi.ResolveIconFile(assetPath, out abs, out contentType);
                if (!string.IsNullOrEmpty(err) || !File.Exists(abs))
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = err ?? "图标文件不存在。" }));
                    return;
                }
                var bytes = File.ReadAllBytes(abs);
                _responseSent = true;
                response.ContentType = contentType;
                response.StatusCode = 200;
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
                response.OutputStream.Close();
                return;
            }

            if (path == "/api/custom-content/model-source" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? "";
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorCustomContentApi.GetModelSource(assetPath)));
                return;
            }

            if (path == "/api/custom-content/model-file" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? "";
                var fileName = request.QueryString["file"] ?? "";
                string abs;
                string contentType;
                var err = LayoutEditorCustomContentApi.ResolveModelFile(assetPath, fileName, out abs, out contentType);
                if (!string.IsNullOrEmpty(err) || !File.Exists(abs))
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = err ?? "模型文件不存在。" }));
                    return;
                }
                var bytes = File.ReadAllBytes(abs);
                _responseSent = true;
                response.ContentType = contentType;
                response.StatusCode = 200;
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
                response.OutputStream.Close();
                return;
            }

            if (path == "/api/custom-content/create" && request.HttpMethod == "POST")
            {
                var dto = JsonUtility.FromJson<CustomContentEditDto>(ReadBody(request));
                var err = LayoutEditorCustomContentApi.Create(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/custom-content/update" && request.HttpMethod == "POST")
            {
                var dto = JsonUtility.FromJson<CustomContentEditDto>(ReadBody(request));
                var err = LayoutEditorCustomContentApi.Update(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/custom-content/delete" && request.HttpMethod == "POST")
            {
                var dto = JsonUtility.FromJson<CustomContentEditDto>(ReadBody(request));
                var err = dto == null
                    ? "缺少参数。"
                    : LayoutEditorCustomContentApi.Delete(dto.setName, dto.kind, dto.id);
                WriteAdminResult(response, err);
                return;
            }

            // ---------- Custom Recipe Management ----------

            if (path == "/api/custom-recipes/config" && request.HttpMethod == "GET")
            {
                var libraryId = request.QueryString["libraryId"] ?? string.Empty;
                if (!string.IsNullOrEmpty(libraryId))
                {
                    WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.GetLibraryCustomRecipeConfig(libraryId)));
                    return;
                }
                var setName = request.QueryString["setName"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.GetOrCreateCustomRecipeConfig(setName)));
                return;
            }

            if (path == "/api/custom-recipes/reference-model" && request.HttpMethod == "GET")
            {
                var prefabPath = request.QueryString["path"] ?? string.Empty;
                string abs;
                string contentType;
                var err = LayoutEditorLevelAdminApi.ResolvePrefabMeshFile(prefabPath, out abs, out contentType);
                if (!string.IsNullOrEmpty(err) || !File.Exists(abs))
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = err ?? "参考模型文件不存在。" }));
                    return;
                }
                var bytes = File.ReadAllBytes(abs);
                _responseSent = true;
                response.ContentType = contentType;
                response.StatusCode = 200;
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
                response.OutputStream.Close();
                return;
            }

            if (path == "/api/custom-recipes/icon" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? string.Empty;
                string abs;
                string contentType;
                var err = LayoutEditorLevelAdminApi.ResolveRecipeIconFile(assetPath, out abs, out contentType);
                if (!string.IsNullOrEmpty(err) || !File.Exists(abs))
                {
                    WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = err ?? "图标文件不存在。" }));
                    return;
                }
                var bytes = File.ReadAllBytes(abs);
                _responseSent = true;
                response.ContentType = contentType;
                response.StatusCode = 200;
                response.ContentLength64 = bytes.Length;
                response.OutputStream.Write(bytes, 0, bytes.Length);
                response.OutputStream.Close();
                return;
            }

            if (path == "/api/custom-recipes" && request.HttpMethod == "GET")
            {
                var libraryId = request.QueryString["libraryId"] ?? string.Empty;
                if (!string.IsNullOrEmpty(libraryId))
                {
                    WriteJson(response, 200, LayoutEditorJson.ToJson(new CustomRecipeListDto { recipes = LayoutEditorLevelAdminApi.ScanLibraryCustomRecipes(libraryId) }));
                    return;
                }
                var setName = request.QueryString["setName"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(new CustomRecipeListDto { recipes = LayoutEditorLevelAdminApi.ScanCustomRecipes(setName) }));
                return;
            }

            if (path == "/api/custom-recipes/debug-scan" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? string.Empty;
                var diag = new CustomRecipeScanDiagDto
                {
                    setName = setName,
                    recipesDir = "Assets/LevelSets/" + setName + "/custom_recipes",
                };
                diag.dirExists = LayoutEditorLevelAdminApi.AssetFolderExists(diag.recipesDir);
                var scanned = LayoutEditorLevelAdminApi.ScanCustomRecipeAssets(diag.recipesDir);
                diag.scannedCount = scanned.Count;
                var fileList = new List<string>();
                var full = Path.GetFullPath(Path.Combine(Application.dataPath, "..")) +
                    Path.DirectorySeparatorChar + diag.recipesDir.Replace('/', Path.DirectorySeparatorChar);
                if (Directory.Exists(full))
                {
                    foreach (var f in Directory.GetFiles(full, "*.asset", SearchOption.AllDirectories))
                    {
                        var name = Path.GetFileName(f);
                        // 排除配置文件（CustomRecipeConfig）与 models 目录下的辅助 SO（IconSO/ModelSO）
                        if (name == "CustomRecipeConfig.asset" || name.EndsWith("IconSO.asset", StringComparison.Ordinal) || name.EndsWith("ModelSO.asset", StringComparison.Ordinal))
                            continue;
                        var n = f.Replace('\\', '/');
                        fileList.Add(n.Substring(n.IndexOf("/custom_recipes/", StringComparison.Ordinal)));
                    }
                }
                diag.fsAssets = fileList.ToArray();
                var loaded = 0;
                foreach (var a in scanned)
                {
                    if (AssetDatabase.LoadAssetAtPath<CustomRecipeSO>(a.assetPath) != null)
                        loaded++;
                }
                diag.loadedCount = loaded;
                WriteJson(response, 200, LayoutEditorJson.ToJson(diag));
                return;
            }

            if (path == "/api/custom-recipes/references" && request.HttpMethod == "GET")
            {
                var libraryId = request.QueryString["libraryId"] ?? string.Empty;
                if (!string.IsNullOrEmpty(libraryId))
                {
                    WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.GetLibraryCustomRecipeReferences(libraryId)));
                    return;
                }
                var setName = request.QueryString["setName"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.GetCustomRecipeReferences(setName)));
                return;
            }

            if (path == "/api/custom-recipes/diagnose" && request.HttpMethod == "GET")
            {
                var assetPath = request.QueryString["assetPath"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.DiagnoseCustomRecipe(assetPath)));
                return;
            }

            if (path == "/api/custom-recipes/create" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeEditDto>(body);
                var err = LayoutEditorLevelAdminApi.CreateCustomRecipe(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/custom-recipes/update" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeEditDto>(body);
                var err = LayoutEditorLevelAdminApi.UpdateCustomRecipe(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/custom-recipes/delete" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeEditDto>(body);
                var err = LayoutEditorLevelAdminApi.DeleteCustomRecipe(dto != null ? dto.assetPath : null);
                WriteAdminResult(response, err);
                return;
            }

            // ---- 一键统一面包皮（自定义菜谱页 🍞）----
            // 只改本关卡集 custom_recipes 内的面包层；路径闸门在 LayoutEditorBunSwapApi 里，
            // commonW2 共享库与官方库一律拒绝。
            if (path == "/api/custom-recipes/bun-usage" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(LayoutEditorBunSwapApi.GetUsage(setName)));
                return;
            }

            if (path == "/api/custom-recipes/replace-bun" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LayoutEditorBunSwapApi.BunReplaceRequestDto>(body);
                var result = LayoutEditorBunSwapApi.Replace(dto);
                WriteJson(response, string.IsNullOrEmpty(result.error) ? 200 : 400,
                    LayoutEditorJson.ToJson(result));
                return;
            }

            // ---- 自定义菜谱资产瘦身（自定义菜谱页 📦）----
            // 只改本关卡集 custom_recipes/** 的导入参数（.meta）：贴图 maxTextureSize、
            // 模型 meshCompression/isReadable/optimizeMesh。commonW2 共享库不会被碰
            // （Optimize 只枚举关卡集自己的 custom_recipes 目录，不接收任意 assetPath）。
            if (path == "/api/custom-recipes/optimize-usage" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? string.Empty;
                WriteJson(response, 200, LayoutEditorJson.ToJson(
                    LayoutEditorCustomRecipeOptimizeApi.GetUsage(setName)));
                return;
            }

            if (path == "/api/custom-recipes/optimize" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LayoutEditorCustomRecipeOptimizeApi.OptimizeRequestDto>(body);
                var result = LayoutEditorCustomRecipeOptimizeApi.Optimize(dto);
                WriteJson(response, string.IsNullOrEmpty(result.error) ? 200 : 400,
                    LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/custom-recipes/upload-icon" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeUploadDto>(body);
                var err = LayoutEditorLevelAdminApi.UploadCustomRecipeIcon(dto);
                WriteAdminResult(response, err);
                return;
            }

            // ---- Burger大全 组装工作台（#/burger-maker）----
            if (path == "/api/burger/definitions" && request.HttpMethod == "GET")
            {
                var setName = request.QueryString["setName"] ?? string.Empty;
                var includeModelless = request.QueryString["includeModelless"] == "1";
                WriteJson(response, 200, LayoutEditorJson.ToJson(
                    LayoutEditorBurgerApi.GetDefinitions(setName, includeModelless)));
                return;
            }

            if (path == "/api/burger/create" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LayoutEditorBurgerApi.BurgerCreateDto>(body);
                LayoutEditorBurgerApi.BurgerCreateResultDto result;
                var err = LayoutEditorBurgerApi.CreateBurger(dto, out result);
                if (err != null)
                {
                    result.error = err;
                    WriteJson(response, 400, LayoutEditorJson.ToJson(result));
                }
                else
                {
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                }
                return;
            }

            if (path == "/api/burger/definition/update" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<LayoutEditorBurgerApi.BurgerDefinitionUpdateDto>(body);
                var err = LayoutEditorBurgerApi.UpdateDefinition(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/custom-recipes/upload-model" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeUploadDto>(body);
                var result = LayoutEditorLevelAdminApi.UploadCustomRecipeModel(dto);
                if (!result.ok)
                    WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = result.error }));
                else
                    WriteJson(response, 200, LayoutEditorJson.ToJson(result));
                return;
            }

            if (path == "/api/custom-recipes/category/add" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeCategoryCreateDto>(body);
                var err = LayoutEditorLevelAdminApi.AddCustomRecipeCategory(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/custom-recipes/category/rename" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeCategoryRenameDto>(body);
                var err = LayoutEditorLevelAdminApi.RenameCustomRecipeCategory(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (path == "/api/custom-recipes/category/delete" && request.HttpMethod == "POST")
            {
                var body = ReadBody(request);
                var dto = JsonUtility.FromJson<CustomRecipeCategoryDeleteDto>(body);
                var err = LayoutEditorLevelAdminApi.DeleteCustomRecipeCategory(dto);
                WriteAdminResult(response, err);
                return;
            }

            if (TryServeStatic(path, request.Url.Query, response))
                return;

            WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "Not found: " + path }));
        }
        catch (Exception ex)
        {
            // 响应已写出时不再覆盖（否则 "Cannot be changed after headers are sent"）；
            // 直接写流（非 WriteText）的路径可能未置 _responseSent，用 try/catch 兜底。
            if (_responseSent)
                return;
            try
            {
                WriteJson(response, 500, LayoutEditorJson.ToJson(new ApiErrorDto { error = ex.Message }));
            }
            catch
            {
                // 响应已部分写出，无法再写 500
            }
        }
    }

    private static void OpenSceneIfNeeded(string assetPath)
    {
        assetPath = assetPath.Replace('\\', '/');
        var active = EditorSceneManager.GetActiveScene();
        if (active.path == assetPath)
            return;

        if (File.Exists(assetPath))
            EditorSceneManager.OpenScene(assetPath);
    }

    private static ApiApplyResultDto ApplySceneDocument(LayoutDocumentDto doc, float snap,
        bool syncWalkable, string only, out string error)
    {
        error = null;
        if (doc == null)
        {
            error = "缺少场景文档。";
            return null;
        }

        var playBlock = LayoutEditorSafety.PlayModeWriteBlockReason();
        if (!string.IsNullOrEmpty(playBlock))
        {
            error = playBlock;
            return null;
        }

        var levelInfo = LayoutEditorLevelInfoResolver.ResolveForScene(doc.sceneAssetPath);
        string levelSet = null;
        if (levelInfo != null)
        {
            var p = (doc.sceneAssetPath ?? "").Replace('\\', '/').Split('/');
            if (p.Length > 2 && p[1] == "LevelSets")
                levelSet = p[2];
        }

        LayoutEditorWriteBackHistory.Begin("layout", doc.sceneAssetPath, levelInfo);
        if (levelSet != null)
        {
            LayoutEditorCustomIngredients.SyncAllWebContent(levelSet);
            LayoutEditorCustomIngredients.EnsureDocCopies(levelSet, doc);
        }
        if (levelSet != null && levelInfo != null)
            LayoutEditorCustomIngredients.SyncLevelInfo(levelSet, levelInfo);

        try
        {
            error = SceneLayoutApplier.Apply(doc, snap, syncWalkable, only, delegate
            {
                CompleteSceneWriteBack(doc, levelSet, levelInfo);
            });
        }
        catch
        {
            LayoutEditorLayoutMigrations.DiscardPending();
            LayoutEditorWriteBackHistory.Abort();
            LayoutEditorPseudoReload.TryRestoreWritePreview();
            throw;
        }
        if (!string.IsNullOrEmpty(error))
        {
            LayoutEditorWriteBackHistory.Abort();
            return null;
        }

        if (levelSet != null && CustomStubWriteBackCheck != null)
        {
            var stubWarn = CustomStubWriteBackCheck(levelSet);
            if (!string.IsNullOrEmpty(stubWarn))
                LayoutEditorLog.RecordApplyWarning(stubWarn);
        }

        return new ApiApplyResultDto
        {
            ok = true,
            warnings = LayoutEditorLog.DrainApplyWarnings(),
        };
    }

    private static void CompleteSceneWriteBack(LayoutDocumentDto doc, string levelSet, LevelInfoSO levelInfo)
    {
        if (levelSet != null && levelInfo != null)
        {
            LayoutEditorAllIngredientsFill.AutoFillIngredients(levelInfo);
            LayoutEditorAllIngredientsFill.FillAllAudioDirectorySOs(levelInfo);
            LayoutEditorCatalogApi.SyncCookingStepsFromSelectedRecipes(levelInfo);
            LayoutEditorCatalogApi.SyncWebBackpackOptionalItems(levelInfo, doc);
            // 火锅大锅：按当前菜谱重建 allowedIngredientSOs（叶食材 + 生/熟 permutations）。
            // 必须在 Apply 之后：ApplyStub 会用前端 DTO 覆盖该数组；改的是场景对象，
            // 由 Applier 在全部补全完成后统一 Prepare / Save / Reload。
            LayoutEditorHotPotFill.EnsureHotPotIngredients(levelInfo);
            LayoutEditorCustomIngredients.EnsureWebDependencies(levelSet, levelInfo, true);
            // commonW6 去本地化：EnsureWebDependencies 只加 commonW6 本体；这里再补
            // wrapper/ SO 指向的游戏 bundle（bundle163/167/428…）。
            var activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.IsValid()
                && string.Equals(activeScene.path, doc.sceneAssetPath,
                    StringComparison.OrdinalIgnoreCase))
                LayoutEditorCommonW6Dependencies.SyncForScene(activeScene, levelInfo);
            LayoutEditorLevelAdminApi.MergeAudioDependencies(levelInfo);
            EditorUtility.SetDirty(levelInfo);
        }

    }

    private static string HandleMcpRpc(string body)
    {
        var id = ExtractJsonProperty(body, "id");
        McpRpcRequestDto request;
        try
        {
            if (body != null && Encoding.UTF8.GetByteCount(body) > 8 * 1024 * 1024)
                throw new InvalidDataException("MCP 请求体超过 8 MiB 上限。");
            // Validate raw arguments before JsonUtility can coerce or discard fields.
            var envelope = McpObjectProperties(body ?? "{}");
            string parameters;
            var rpcParams = envelope.TryGetValue("params", out parameters) && parameters.StartsWith("{")
                ? McpObjectProperties(parameters) : new Dictionary<string, string>();
            string rawName;
            var toolName = rpcParams.TryGetValue("name", out rawName)
                ? JsonUtility.FromJson<McpRpcParamsDto>("{\"name\":" + rawName + "}").name : null;
            string rawMethod;
            if (envelope.TryGetValue("method", out rawMethod) && rawMethod == "\"tools/call\""
                && (toolName == "oc2_save_level_respawn_bounds" || toolName == "oc2_save_native_scripted_recipes"))
            {
                try
                {
                    var data = HandleMcpSettingsTool(toolName, rpcParams.ContainsKey("arguments") ? rpcParams["arguments"] : "{}");
                    return McpResult(id, "{\"content\":[{\"type\":\"text\",\"text\":" + JsonString(data) + "}],\"structuredContent\":" + data + "}");
                }
                catch (McpModeToolException ex) { return McpModeErrorResult(id, toolName, ex.Code, ex.WriteOutcome, ex.Message); }
                catch (Exception ex) { return McpModeErrorResult(id, toolName, "INVALID_ARGUMENT", "not_started", ex.Message); }
            }
            if (rawMethod == "\"tools/call\"" && toolName == "oc2_preview_horde_smart_config")
            {
                try
                {
                    var preview = ParseHordeSmartPreview(rpcParams.ContainsKey("arguments") ? rpcParams["arguments"] : "{}");
                    var data = LayoutEditorHordeSmartConfig.ToPreviewJson(LayoutEditorHordeSmartConfig.Preview(preview));
                    return McpResult(id, "{\"content\":[{\"type\":\"text\",\"text\":" + JsonString(data) + "}],\"structuredContent\":" + data + "}");
                }
                catch (Exception ex) { return McpModeErrorResult(id, toolName, "INVALID_ARGUMENT", "not_started", ex.Message); }
            }
            if (rawMethod == "\"tools/call\"" && (toolName == "oc2_save_level_mode_config" || toolName == "oc2_get_level_mode_config"
                || toolName == "oc2_change_level_mode" || toolName == "oc2_create_level"))
            {
                try
                {
                    var properties = McpObjectProperties(rpcParams["arguments"]);
                    var allowed = toolName == "oc2_save_level_mode_config" ? new[] { "config", "confirm" }
                        : toolName == "oc2_create_level" ? new[] { "setName", "levelId", "levelName", "levelNameZH", "gameMode", "confirm" }
                        : toolName == "oc2_change_level_mode" ? new[] { "assetPath", "gameMode", "convertHordeObjects", "confirm" } : new[] { "assetPath" };
                    foreach (var property in properties)
                    {
                        if (Array.IndexOf(allowed, property.Key) < 0) throw new ArgumentException("未知参数：" + property.Key);
                        if (property.Key == "config") continue;
                        if (property.Key == "confirm" ? property.Value != "true"
                            : property.Key == "convertHordeObjects" ? property.Value != "true" && property.Value != "false"
                            : !property.Value.StartsWith("\"") || !property.Value.EndsWith("\""))
                            throw new ArgumentException("参数类型无效：" + property.Key);
                    }
                    string config;
                    if (toolName == "oc2_save_level_mode_config" && !properties.ContainsKey("config"))
                        throw new ArgumentException("缺少 config。");
                    if (properties.TryGetValue("config", out config))
                    {
                        if (Encoding.UTF8.GetByteCount(config) > LayoutEditorLevelModeStore.MaxJsonBytes)
                            throw new InvalidDataException("模式 JSON 超过 2 MiB 上限。");
                        ValidateMcpModeJson(config, typeof(LevelModeConfigDto));
                        // Dispatch the raw config separately: deserializing the envelope can
                        // materialize a missing/null inline hordeSuper object in Unity.
                        var modeArgs = JsonUtility.FromJson<McpArgumentsDto>(rpcParams["arguments"]);
                        modeArgs.config = LayoutEditorLevelModeStore.ParseJson(config);
                        var data = HandleMcpTool(toolName, modeArgs);
                        return McpResult(id, "{\"content\":[{\"type\":\"text\",\"text\":" + JsonString(data) + "}],\"structuredContent\":" + data + "}");
                    }
                }
                catch (McpModeToolException ex)
                {
                    return McpModeErrorResult(id, toolName, ex.Code, ex.WriteOutcome, ex.Message);
                }
                catch (Exception ex)
                {
                    return McpModeErrorResult(id, toolName, "INVALID_ARGUMENT", "not_started", ex.Message);
                }
            }
            request = JsonUtility.FromJson<McpRpcRequestDto>(body ?? "{}");
        }
        catch
        {
            return McpError(id, -32700, "Parse error");
        }
        if (request == null || string.IsNullOrEmpty(request.method))
            return McpError(id, -32600, "Invalid Request");

        try
        {
            if (request.method == "initialize")
            {
                return McpResult(id, "{\"protocolVersion\":\"" + LayoutEditorMcpApi.ProtocolVersion +
                    "\",\"capabilities\":{\"tools\":{\"listChanged\":false}},\"serverInfo\":{\"name\":\"" +
                    LayoutEditorMcpApi.ServerName + "\",\"version\":\"" + LayoutEditorMcpApi.ServerVersion + "\"}}");
            }
            if (request.method == "notifications/initialized")
                return "{}";
            if (request.method == "tools/list")
                return McpResult(id, "{\"tools\":" + LayoutEditorMcpApi.ToolsJson() + "}");
            if (request.method != "tools/call" || request.@params == null || string.IsNullOrEmpty(request.@params.name))
                return McpError(id, -32601, "Unsupported MCP method");

            var name = request.@params.name;
            var args = request.@params.arguments;
            var data = HandleMcpTool(name, args);
            return McpResult(id, "{\"content\":[{\"type\":\"text\",\"text\":\"" +
                EscapeJson(data) + "\"}],\"structuredContent\":" + data + "}");
        }
        catch (McpModeToolException ex)
        {
            return McpModeErrorResult(id, request.@params.name, ex.Code, ex.WriteOutcome, ex.Message);
        }
        catch (Exception ex)
        {
            return McpResult(id, "{\"isError\":true,\"content\":[{\"type\":\"text\",\"text\":\"" +
                EscapeJson(ex.Message) + "\"}]}" );
        }
    }

    private static string HandleMcpTool(string name, McpArgumentsDto args)
    {
        if (args == null)
            args = new McpArgumentsDto();

        if (name == "oc2_editor_health")
            return "{\"ok\":true,\"mcp\":true}";
        if (name == "oc2_list_level_sets")
            return LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanSets());
        if (name == "oc2_list_levels")
            return LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanLevels(args.setName));
        if (name == "oc2_get_level_detail")
            return LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.GetLevel(args.assetPath));
        if (name == "oc2_get_level_mode_config" || name == "oc2_save_level_mode_config"
            || name == "oc2_change_level_mode" || name == "oc2_create_level")
            return HandleMcpModeTool(name, args);
        if (name == "oc2_get_scene_layout")
        {
            OpenSceneIfNeeded(args.assetPath);
            return LayoutEditorJson.ToJson(SceneLayoutExporter.ExportActiveScene());
        }
        if (name == "oc2_repair_scene_camera")
        {
            if (!args.confirm || string.IsNullOrEmpty(args.assetPath))
                throw new InvalidOperationException("相机修复需要场景 assetPath 和 confirm=true。");
            CameraRepairResultDto result;
            var error = LayoutEditorCameraRepair.Repair(args.assetPath, out result);
            if (error != null)
                throw new InvalidOperationException(error);
            return LayoutEditorJson.ToJson(result);
        }
        if (name == "oc2_get_grid")
            return LayoutEditorJson.ToJson(LayoutEditorGridReader.ReadFromActiveScene());
        if (name == "oc2_get_level_recipe_context")
        {
            var recipes = LayoutEditorCatalogApi.GetLevelRecipes(args.assetPath);
            var catalog = LayoutEditorCatalogApi.ScanRecipes(args.levelSet ?? string.Empty);
            return "{\"levelRecipes\":" + LayoutEditorJson.ToJson(recipes) +
                ",\"catalog\":" + LayoutEditorJson.ToJson(catalog) + "}";
        }
        if (name == "oc2_analyze_level_dependencies")
            return LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.AnalyzeBundles(args.assetPath));
        if (name == "oc2_list_level_resource_usage")
            return LayoutEditorJson.ToJson(LayoutEditorLevelAdminApi.ScanResourceUsage(args.setName));
        if (name == "oc2_validate_scene")
        {
            OpenSceneIfNeeded(args.assetPath);
            var document = SceneLayoutExporter.ExportActiveScene();
            var error = ValidateWebBackpackConfigs(document) ?? ValidateDispenserConfigs(document) ?? ValidateKettleConfigs(document) ?? ValidateTeleportalConfigs(document) ?? ValidateAirSlopeConfigs(document) ?? ValidateRandomTriggerConfigs(document) ?? ValidateSpeedControlConfigs(document);
            return "{\"valid\":" + (error == null ? "true" : "false") +
                ",\"error\":" + (error == null ? "null" : JsonString(error)) + "}";
        }
        if (name == "oc2_commit_scene")
        {
            var playBlock = LayoutEditorSafety.PlayModeWriteBlockReason();
            if (!string.IsNullOrEmpty(playBlock))
                throw new InvalidOperationException(playBlock);
            if (!args.confirm)
                throw new InvalidOperationException("写回场景必须传 confirm=true");
            if (args.document == null)
                throw new InvalidOperationException("缺少 document");
            var validationError = ValidateWebBackpackConfigs(args.document) ?? ValidateDispenserConfigs(args.document) ?? ValidateKettleConfigs(args.document) ?? ValidateTeleportalConfigs(args.document) ?? ValidateAirSlopeConfigs(args.document) ?? ValidateRandomTriggerConfigs(args.document) ?? ValidateSpeedControlConfigs(args.document);
            if (validationError != null)
                throw new InvalidOperationException(validationError);
            OpenSceneIfNeeded(args.document.sceneAssetPath);
            string err;
            var result = ApplySceneDocument(args.document, args.snap > 0 ? args.snap : 0.01f,
                args.syncWalkable, args.only, out err);
            if (!string.IsNullOrEmpty(err))
                throw new InvalidOperationException(err);
            return LayoutEditorJson.ToJson(result);
        }
        if (name == "oc2_salad_sauce_bundles")
        {
            if (args.operation == "status") return LayoutEditorSaladSauceFactory.BundleBuildStatus();
            if (args.operation != "build" || !args.confirm)
                throw new InvalidOperationException("operation=build requires confirm=true, or use operation=status");
            return LayoutEditorSaladSauceFactory.StartBundleBuild();
        }
        if (name == "oc2_start_export")
        {
            if (!args.confirm)
                throw new InvalidOperationException("启动导出必须传 confirm=true");
            var setNames = args.setNames;
            if (setNames == null || setNames.Count == 0)
            {
                setNames = new List<string>();
                if (!string.IsNullOrEmpty(args.setName))
                    setNames.Add(args.setName);
            }
            var error = LayoutEditorSetExporter.StartExport(setNames, string.IsNullOrEmpty(args.mode) ? "all" : args.mode,
                args.depsVersion, args.selectedLevels);
            if (!string.IsNullOrEmpty(error))
                throw new InvalidOperationException(error);
            return "{\"accepted\":true,\"exportId\":\"" + LayoutEditorSetExporter.GetStatus().exportId + "\",\"pollAfterMs\":2000,\"deadlineMs\":1800000}";
        }
        if (name == "oc2_get_export_status")
            return LayoutEditorJson.ToJson(LayoutEditorSetExporter.GetStatus());
        throw new InvalidOperationException("未知工具 " + name);
    }

    private sealed class McpModeToolException : Exception
    {
        public readonly string Code;
        public readonly string WriteOutcome;
        public McpModeToolException(string code, string outcome, string message) : base(message)
        {
            Code = code;
            WriteOutcome = outcome;
        }
    }

    private static string McpModeErrorResult(string id, string name, string code, string outcome, string message)
    {
        var sideEffect = name == "oc2_get_level_mode_config" ? "read"
            : name == "oc2_save_level_mode_config" || name == "oc2_save_level_respawn_bounds"
                || name == "oc2_save_native_scripted_recipes" ? "write_asset" : "write_scene";
        var data = "{\"ok\":false,\"error\":{\"code\":" + JsonString(code) + ",\"message\":" + JsonString(message)
            + ",\"retryable\":false},\"data\":{\"writeOutcome\":" + JsonString(outcome)
            + "},\"operation\":{\"name\":" + JsonString(name) + ",\"kind\":" + JsonString(sideEffect)
            + ",\"sideEffect\":" + JsonString(sideEffect) + "}}";
        return McpResult(id, "{\"isError\":true,\"content\":[{\"type\":\"text\",\"text\":" + JsonString(data)
            + "}],\"structuredContent\":" + data + "}");
    }

    private static void RequireMcpModePath(string path)
    {
        if (path == null || path.Length > 1024 || !System.Text.RegularExpressions.Regex.IsMatch(path,
            @"\AAssets/LevelSets/[^/\\]+/data/[^/\\]+/[^/\\]+\.asset\z"))
            throw new ArgumentException("assetPath 必须为后端返回的本关 LevelInfoSO 路径。");
    }

    [Serializable]
    private sealed class McpSettingsArguments
    {
        public string assetPath;
        public bool enableRespawnBounds;
        public string[] scriptedRecipes;
    }

    private static LevelDetailDto ReadMcpLevelDetail(string path)
    {
        var detail = LayoutEditorLevelAdminApi.GetLevel(path);
        if (detail == null || detail.levelInfoAssetPath != path || (detail.gameMode != "Campaign"
            && detail.gameMode != "Dynamic" && detail.gameMode != "Horde"))
            throw new InvalidDataException("详情读取路径或模式无效。");
        return detail;
    }

    private static string HandleMcpSettingsTool(string name, string json)
    {
        var respawn = name == "oc2_save_level_respawn_bounds";
        var properties = McpObjectProperties(json);
        var allowed = respawn ? new[] { "assetPath", "enableRespawnBounds", "confirm" }
            : new[] { "assetPath", "playerCount", "scriptedRecipes", "confirm" };
        foreach (var key in properties.Keys)
            if (Array.IndexOf(allowed, key) < 0) throw new ArgumentException("未知参数：" + key);
        foreach (var key in allowed)
            if (!properties.ContainsKey(key)) throw new ArgumentException("缺少参数：" + key);
        if (properties["confirm"] != "true") throw new ArgumentException("保存必须传 confirm=true。");
        if (!properties["assetPath"].StartsWith("\"") || !properties["assetPath"].EndsWith("\""))
            throw new ArgumentException("assetPath 必须为字符串。");
        var player = 0;
        if (respawn)
        {
            if (properties["enableRespawnBounds"] != "true" && properties["enableRespawnBounds"] != "false")
                throw new ArgumentException("enableRespawnBounds 必须为布尔值。");
        }
        else
        {
            double count;
            if (!double.TryParse(properties["playerCount"], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out count) || double.IsNaN(count)
                || count < 1 || count > 4 || count != Math.Truncate(count))
                throw new ArgumentException("playerCount 必须为 1 到 4 的整数。");
            player = (int)count;
            if (!System.Text.RegularExpressions.Regex.IsMatch(properties["scriptedRecipes"],
                "\\A\\[\\s*(?:\"[0-9a-fA-F]{32}\"\\s*(?:,\\s*\"[0-9a-fA-F]{32}\"\\s*)*)?\\]\\z"))
                throw new ArgumentException("scriptedRecipes 必须为 GUID 数组；[] 清空，缺省/null 不可保存。");
        }
        var args = JsonUtility.FromJson<McpSettingsArguments>(json);
        RequireMcpModePath(args.assetPath);
        LevelInfoUpdateDto info = null;
        LevelConfigUpdateDto config = null;
        try
        {
            var detail = ReadMcpLevelDetail(args.assetPath);
            if (respawn)
            {
                // Copy the complete legacy scalar payload; /info is not a PATCH endpoint.
                info = JsonUtility.FromJson<LevelInfoUpdateDto>(JsonUtility.ToJson(detail));
                info.assetPath = args.assetPath;
                info.updateEnableRespawnBounds = true;
                info.enableRespawnBounds = args.enableRespawnBounds;
            }
            else
            {
                if (detail.gameMode != "Campaign") throw new ArgumentException("仅 Campaign 可修改 scriptedRecipes（包括清空）。");
                if (detail.configs == null || detail.configs.Length < player || detail.configs[player - 1] == null
                    || !detail.configs[player - 1].exists) throw new ArgumentException("缺少指定人数配置。");
                var selected = detail.configs[player - 1];
                selected.scriptedRecipes = args.scriptedRecipes;
                selected.scriptedRecipeErrors = null;
                config = new LevelConfigUpdateDto { assetPath = args.assetPath };
                typeof(LevelConfigUpdateDto).GetField("config_" + player + "p").SetValue(config, selected);
            }
        }
        catch (ArgumentException ex) { throw new McpModeToolException("INVALID_ARGUMENT", "not_started", ex.Message); }
        catch (Exception ex) { throw new McpModeToolException("BRIDGE_ERROR", "not_started", "保存前详情读取失败。" + ex.Message); }

        // One save only. Aborting history does not roll back an already saved asset.
        try
        {
            LayoutEditorWriteBackHistory.BeginForInfo(respawn ? "level-info" : "level-config", args.assetPath);
            var error = respawn ? LayoutEditorLevelAdminApi.UpdateLevelInfo(info) : LayoutEditorLevelAdminApi.UpdateLevelConfig(config);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            LayoutEditorWriteBackHistory.CommitNow();
        }
        catch (Exception ex)
        {
            LayoutEditorWriteBackHistory.Abort();
            throw new McpModeToolException("WRITE_UNCONFIRMED", "unknown", "写结果未确认；先读取详情，禁止自动重试。" + ex.Message);
        }
        try
        {
            var readback = ReadMcpLevelDetail(args.assetPath);
            if (respawn)
            {
                if (readback.enableRespawnBounds != args.enableRespawnBounds) throw new InvalidDataException("重生边界读回不一致。");
            }
            else
            {
                if (readback.gameMode != "Campaign" || readback.configs == null || readback.configs.Length < player)
                    throw new InvalidDataException("原生序列人数或模式读回不一致。");
                var selected = readback.configs[player - 1];
                if (selected == null || !selected.exists || selected.scriptedRecipes == null
                    || selected.scriptedRecipes.Length != args.scriptedRecipes.Length
                    || selected.scriptedRecipeErrors == null || selected.scriptedRecipeErrors.Length != 0)
                    throw new InvalidDataException("原生序列长度或引用诊断读回不一致。");
                for (int i = 0; i < args.scriptedRecipes.Length; i++)
                    if (!string.Equals(selected.scriptedRecipes[i], args.scriptedRecipes[i], StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("原生序列顺序或重复读回不一致。");
            }
            return "{\"saved\":{\"ok\":true},\"readback\":" + LayoutEditorJson.ToJson(readback) + ",\"verified\":true}";
        }
        catch (Exception ex)
        {
            throw new McpModeToolException("READBACK_FAILED", "acknowledged", "保存已确认但读回失败；只读取详情核对，禁止再次写入。" + ex.Message);
        }
    }

    private static LevelModeConfigDto ReadMcpModeConfig(string path)
    {
        var config = LayoutEditorLevelAdminApi.GetLevelModeConfig(path);
        if (config == null || config.assetPath != path || (config.gameMode != "Campaign"
            && config.gameMode != "Dynamic" && config.gameMode != "Horde"))
            throw new InvalidDataException("模式读取未返回匹配的 LevelModeConfigDto。");
        if (config.gameMode != "Campaign")
        {
            // Check raw readback before ParseJson can recompile inconsistent native arrays.
            ValidateMcpModeJson(LayoutEditorLevelModeStore.ToJson(config), typeof(LevelModeConfigDto));
            var error = LayoutEditorLevelModeStore.Validate(config, true);
            if (error != null) throw new InvalidDataException(error);
        }
        return config;
    }

    private static string WritableMcpModeJson(LevelModeConfigDto config)
    {
        var copy = LayoutEditorLevelModeStore.ParseAuthoringJson(LayoutEditorLevelModeStore.ToJson(config));
        copy.enemies = null;
        if (copy.gameMode == "Dynamic") copy.hordeConfigs = null;
        if (copy.gameMode == "Horde") copy.phases = null;
        if (copy.hordeConfigs != null)
            foreach (var player in copy.hordeConfigs)
                if (player != null)
                {
                    if (player.superDoorRules == null) player.superDoorRules = new HordeSuperDoorRuleDto[0];
                    Array.Sort(player.superDoorRules, delegate(HordeSuperDoorRuleDto a, HordeSuperDoorRuleDto b) {
                        return StringComparer.Ordinal.Compare(a.doorPath, b.doorPath);
                    });
                }
        return LayoutEditorLevelModeStore.ToJson(copy);
    }

    private static string HandleMcpModeTool(string name, McpArgumentsDto args)
    {
        var read = name == "oc2_get_level_mode_config";
        var save = name == "oc2_save_level_mode_config";
        var create = name == "oc2_create_level";
        var path = save && args.config != null ? args.config.assetPath : args.assetPath;
        var mode = save && args.config != null ? args.config.gameMode : args.gameMode;
        string expected = null;
        try
        {
            if (!read && !args.confirm) throw new ArgumentException("模式写操作必须传 confirm=true。");
            if (!create) RequireMcpModePath(path);
            if (read)
            {
                try { return LayoutEditorLevelModeStore.ToJson(ReadMcpModeConfig(path)); }
                catch (Exception ex) { throw new McpModeToolException("BRIDGE_ERROR", "not_started", ex.Message); }
            }
            if (create && mode == null) mode = "Campaign";
            if (mode != "Campaign" && mode != "Dynamic" && mode != "Horde")
                throw new ArgumentException("gameMode 必须为 Campaign/Dynamic/Horde。");
            if (create && (args.setName == null || args.levelId == null
                || !System.Text.RegularExpressions.Regex.IsMatch(args.setName, @"\A[a-z0-9_]+\z")
                || !System.Text.RegularExpressions.Regex.IsMatch(args.levelId, @"\A[a-z0-9_]+\z")))
                throw new ArgumentException("setName/levelId 只允许小写字母、数字和下划线。");
            if (save)
            {
                if (args.config == null || mode == "Campaign")
                    throw new ArgumentException("config 必须为完整 Dynamic/Horde LevelModeConfigDto。");
                LevelModeConfigDto compiled;
                var error = LayoutEditorLevelModeStore.CompileDoorQueues(args.config, out compiled);
                if (error != null) throw new ArgumentException(error);
                ValidateMcpModeJson(LayoutEditorLevelModeStore.ToJson(compiled), typeof(LevelModeConfigDto));
                compiled.enemies = null;
                error = LayoutEditorLevelModeStore.Validate(compiled);
                if (error == null) error = LayoutEditorLevelModeStore.ValidateHordeWaveOpeners(compiled);
                if (error != null) throw new ArgumentException(error);
                args.config = LayoutEditorLevelModeStore.ParseJson(WritableMcpModeJson(compiled));
                expected = WritableMcpModeJson(args.config);
            }
        }
        catch (McpModeToolException) { throw; }
        catch (Exception ex)
        {
            throw new McpModeToolException("INVALID_ARGUMENT", "not_started", ex.Message);
        }

        // No retries: an exception may follow a successful Unity save.
        try
        {
            string error;
            if (save)
            {
                try
                {
                    LayoutEditorWriteBackHistory.BeginForInfo("level-mode-config", path);
                    error = LayoutEditorLevelAdminApi.UpdateLevelModeConfig(path, args.config);
                    if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
                    LayoutEditorWriteBackHistory.CommitNow();
                }
                catch
                {
                    LayoutEditorWriteBackHistory.Abort();
                    throw;
                }
            }
            else
            {
                error = create ? LayoutEditorLevelAdminApi.CreateLevel(new LevelCreateDto {
                    setName = args.setName, levelId = args.levelId, levelName = args.levelName,
                    levelNameZH = args.levelNameZH, gameMode = mode })
                    : LayoutEditorLevelAdminApi.ChangeLevelMode(new LevelModeChangeDto {
                        assetPath = path, gameMode = mode, convertHordeObjects = args.convertHordeObjects });
                if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
            }
        }
        catch (Exception ex)
        {
            throw new McpModeToolException("WRITE_UNCONFIRMED", "unknown",
                "写操作失败或结果未确认；先读取模式/详情（创建先查列表），不要自动重试。" + ex.Message);
        }

        try
        {
            if (create)
            {
                var levels = LayoutEditorLevelAdminApi.ScanLevels(args.setName);
                LevelSummaryDto found = null;
                if (levels != null && levels.levels != null)
                    foreach (var level in levels.levels)
                        if (level != null && level.sceneName == args.levelId)
                        {
                            if (found != null) throw new InvalidDataException("创建后列表存在多个匹配关卡。");
                            found = level;
                        }
                if (found == null) throw new InvalidDataException("创建后未能从列表唯一解析新关卡。");
                path = found.assetPath;
                RequireMcpModePath(path);
            }
            var readback = ReadMcpModeConfig(path);
            if (readback.gameMode != mode) throw new InvalidDataException("模式读回与写入目标不一致。");
            if (save)
            {
                var actual = LayoutEditorLevelModeStore.ParseAuthoringJson(WritableMcpModeJson(readback));
                foreach (var field in new[] { "targetRepairSpeed", "targetRepairThreshold" })
                {
                    var info = typeof(LevelModeConfigDto).GetField(field);
                    var wanted = (float)info.GetValue(args.config);
                    var value = (float)info.GetValue(actual);
                    if (float.IsNaN(value) || float.IsInfinity(value)
                        || Math.Abs((double)value - wanted) > Math.Max((double)float.Epsilon, Math.Abs((double)wanted) * 1e-6))
                        throw new InvalidDataException(field + " 读回不一致。");
                    info.SetValue(actual, wanted);
                }
                if (args.config.hordeSuper != null && actual.hordeSuper != null)
                    foreach (var field in new[] { "scale", "targetDamage", "kitchenDamage" })
                    {
                        var info = typeof(HordeSuperConfigDto).GetField(field);
                        var wanted = (float)info.GetValue(args.config.hordeSuper);
                        var value = (float)info.GetValue(actual.hordeSuper);
                        if (float.IsNaN(value) || float.IsInfinity(value)
                            || Math.Abs((double)value - wanted) > Math.Max((double)float.Epsilon, Math.Abs((double)wanted) * 1e-6))
                            throw new InvalidDataException("hordeSuper." + field + " 读回不一致。");
                        info.SetValue(actual.hordeSuper, wanted);
                    }
                if (WritableMcpModeJson(actual) != expected)
                    throw new InvalidDataException("模式配置可写字段读回与写入不一致。");
                return "{\"saved\":{\"ok\":true},\"readback\":" + LayoutEditorLevelModeStore.ToJson(readback) + ",\"verified\":true}";
            }
            var detail = LayoutEditorLevelAdminApi.GetLevel(path);
            if (detail == null || detail.levelInfoAssetPath != path || detail.gameMode != mode)
                throw new InvalidDataException("详情读回路径或原生模式不一致。");
            return "{\"saved\":{\"ok\":true},\"readback\":" + LayoutEditorLevelModeStore.ToJson(readback)
                + ",\"detail\":" + LayoutEditorJson.ToJson(detail) + ",\"verified\":true}";
        }
        catch (Exception ex)
        {
            throw new McpModeToolException("READBACK_FAILED", "acknowledged",
                "写入已获确认，但读回验证失败；先读取模式/详情（创建先查列表），不要再次写入。" + ex.Message);
        }
    }

    // Read raw member values without deserializing nested DTOs (notably large documents/configs).
    private static Dictionary<string, string> McpObjectProperties(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var i = 0;
        while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
        if (i == json.Length || json[i++] != '{') throw new InvalidDataException("需要 JSON object。");
        while (true)
        {
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i < json.Length && json[i] == '}') break;
            if (i == json.Length || json[i++] != '"') throw new InvalidDataException("无效 JSON 字段。");
            var start = i;
            while (i < json.Length && json[i] != '"')
            {
                // Contract field names are ASCII; escaped aliases must not bypass duplicate/unknown checks.
                if (json[i] == '\\' || char.IsControl(json[i])) throw new InvalidDataException("JSON 字段名不能转义。");
                i++;
            }
            if (i == json.Length) throw new InvalidDataException("未闭合 JSON 字段。");
            var key = json.Substring(start, i++ - start);
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i == json.Length || json[i++] != ':') throw new InvalidDataException("JSON 缺少冒号。");
            start = i;
            var depth = 0;
            var quoted = false;
            for (; i < json.Length; i++)
            {
                var c = json[i];
                if (quoted && c == '\\') { i++; continue; }
                if (c == '"') { quoted = !quoted; continue; }
                if (quoted) continue;
                if (c == '{' || c == '[') depth++;
                if (c == '}' || c == ']') { if (depth == 0) break; depth--; }
                if (c == ',' && depth == 0) break;
            }
            if (i == json.Length || quoted || depth != 0 || result.ContainsKey(key))
                throw new InvalidDataException("无效或重复 JSON 字段。");
            result.Add(key, json.Substring(start, i - start).Trim());
            if (json[i] == '}') break;
            i++;
            var next = i;
            while (next < json.Length && char.IsWhiteSpace(json[next])) next++;
            if (next == json.Length || json[next] == '}') throw new InvalidDataException("JSON 字段不能为空。");
        }
        i++;
        while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
        if (i != json.Length) throw new InvalidDataException("JSON object 后有多余内容。");
        return result;
    }

    private static HordeSmartPreviewRequestDto ParseHordeSmartPreview(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > LayoutEditorLevelModeStore.MaxJsonBytes)
            throw new InvalidDataException("智能预览请求超过 2 MiB 上限。");
        var properties = McpObjectProperties(json);
        foreach (var key in properties.Keys)
            if (Array.IndexOf(new[] { "config", "settings", "scope", "playerIndex", "waveId", "recipeGuids", "expectedSourceHash" }, key) < 0)
                throw new ArgumentException("智能预览包含未知字段：" + key);
        if (!properties.ContainsKey("config") || !properties.ContainsKey("settings") || !properties.ContainsKey("scope"))
            throw new ArgumentException("智能预览需要 config、settings 和 scope。");
        ValidateMcpModeJson(properties["config"], typeof(LevelModeConfigDto));
        ValidateMcpModeJson(properties["settings"], typeof(HordeSmartConfigDto));
        foreach (var key in new[] { "scope", "waveId", "expectedSourceHash" })
        {
            string value;
            if (properties.TryGetValue(key, out value) && !(key != "scope" && value == "null")
                && !System.Text.RegularExpressions.Regex.IsMatch(value, @"\A""(?:[^""\\\x00-\x1f]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""\z"))
                throw new ArgumentException(key + " 必须为字符串。");
        }
        string player;
        if (properties.TryGetValue("playerIndex", out player)) ValidateMcpModeNumber(player, true, 0, 3);
        string rawRecipes;
        if (properties.TryGetValue("recipeGuids", out rawRecipes) && rawRecipes != "null"
            && !System.Text.RegularExpressions.Regex.IsMatch(rawRecipes, @"\A\[\s*(?:""[0-9a-fA-F]{32}""(?:\s*,\s*""[0-9a-fA-F]{32}"")*)?\s*\]\z"))
            throw new ArgumentException("recipeGuids 必须为 GUID 数组或 null。");
        var request = JsonUtility.FromJson<HordeSmartPreviewRequestDto>(json);
        // Normalize the nested config separately; Unity may materialize opt-in references.
        request.config = LayoutEditorLevelModeStore.ParseAuthoringJson(properties["config"]);
        request.settings = JsonUtility.FromJson<HordeSmartConfigDto>(properties["settings"]);
        if (request.settings == null) throw new ArgumentException("settings 必须是完整智能参数对象。");
        if (request.recipeGuids != null && request.recipeGuids.Length > 256) throw new ArgumentException("recipeGuids 最多256项。");
        if (!string.IsNullOrEmpty(request.expectedSourceHash) && !System.Text.RegularExpressions.Regex.IsMatch(request.expectedSourceHash, "\\A[0-9a-f]{64}\\z"))
            throw new ArgumentException("expectedSourceHash 必须为空或64位小写hex。");
        if (request.scope != "all" && request.scope != "player" && request.scope != "wave" && request.scope != "inspect")
            throw new ArgumentException("scope 必须为 all、player、wave 或 inspect。");
        if (request.scope != "all" && request.scope != "inspect" && !properties.ContainsKey("playerIndex")) throw new ArgumentException("局部生成需要 playerIndex。");
        if (request.scope == "wave" && string.IsNullOrEmpty(request.waveId)) throw new ArgumentException("单波生成需要 waveId。");
        return request;
    }

    private static void ValidateMcpModeJson(string json, Type type, bool dormantRule = false)
    {
        if (type == typeof(HordeSmartConfigDto) && LayoutEditorLevelModeStore.IsEmptySmartConfigJson(json)) return;
        var properties = McpObjectProperties(json);
        var queueOnlyPlayer = false;
        if (type == typeof(HordePlayerConfigDto))
        {
            HordePlayerConfigDto player;
            try { player = JsonUtility.FromJson<HordePlayerConfigDto>(json); }
            catch (Exception ex) { throw new ArgumentException("人数配置 JSON 类型无效。", ex); }
            queueOnlyPlayer = player.waves != null && player.waves.Length > 0;
            if (player.waves != null)
                foreach (var wave in player.waves)
                    if (!LayoutEditorLevelModeStore.HasDoorQueues(wave)) queueOnlyPlayer = false;
        }
        string rawQueues;
        var queueWave = type == typeof(HordeWaveDto) && properties.TryGetValue("doorQueues", out rawQueues)
            && rawQueues.StartsWith("[") && rawQueues.EndsWith("]")
            && rawQueues.Substring(1, rawQueues.Length - 2).Trim().Length > 0;
        foreach (var key in properties.Keys)
            if (type.GetField(key) == null) throw new ArgumentException("config 包含未知字段：" + key);
        foreach (var field in type.GetFields())
        {
            if (field.Name == "enemies") continue;
            string value;
            if (!properties.TryGetValue(field.Name, out value))
            {
                if (field.Name == "phases" || field.Name == "hordeConfigs" || field.Name == "hordeSuper"
                    || field.Name == "superDoorRules" || field.Name == "superEnemyCount" || field.Name == "doorQueues"
                    || field.Name == "spawnAfterIntro" || field.Name == "hordeSmartConfig"
                    || type == typeof(HordeSmartWaveOverrideDto) && field.Name != "waveId"
                    || (queueWave && (field.Name == "enemyGuids" || field.Name == "spawnTimes"))) continue;
                throw new ArgumentException("config 缺少字段：" + field.Name);
            }
            if (field.FieldType == typeof(string))
            {
                if (type == typeof(HordeSmartWaveOverrideDto) && value == "null" && (field.Name == "authoringHash" || field.Name == "sourceHash")) continue;
                if (!System.Text.RegularExpressions.Regex.IsMatch(value, @"\A""(?:[^""\\\x00-\x1f]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""\z"))
                    throw new ArgumentException(field.Name + " 必须为字符串。");
            }
            else if (field.FieldType == typeof(bool))
            {
                if (value != "true" && value != "false") throw new ArgumentException(field.Name + " 必须为布尔值。");
            }
            else if (field.FieldType.IsArray)
            {
                if ((field.Name == "phases" || field.Name == "hordeConfigs" || field.Name == "superDoorRules" || field.Name == "doorQueues") && value == "null") continue;
                if (!value.StartsWith("[") || !value.EndsWith("]")) throw new ArgumentException(field.Name + " 必须为数组。");
                // Wrap array entries as object values so the same nesting/string scanner is reused.
                var contents = value.Substring(1, value.Length - 2);
                var index = 0;
                var wrapped = new StringBuilder("{");
                var depth = 0;
                var quoted = false;
                wrapped.Append("\"0\":");
                for (int i = 0; i < contents.Length; i++)
                {
                    var c = contents[i];
                    wrapped.Append(c);
                    if (quoted && c == '\\' && i + 1 < contents.Length) { wrapped.Append(contents[++i]); continue; }
                    if (c == '"') quoted = !quoted;
                    if (quoted) continue;
                    if (c == '{' || c == '[') depth++;
                    if (c == '}' || c == ']') depth--;
                    if (c == ',' && depth == 0) wrapped.Append("\"").Append(++index).Append("\":");
                }
                wrapped.Append('}');
                if (contents.Trim().Length == 0) continue;
                if ((field.Name == "enemyGuids" || field.Name == "spawnTimes") && index >= 256)
                    throw new ArgumentException(field.Name + " 不能超过256项；队列只接受格式有效的旧数组。");
                foreach (var entry in McpObjectProperties(wrapped.ToString()).Values)
                {
                    var element = field.FieldType.GetElementType();
                    if (element == typeof(string))
                    {
                        if (!System.Text.RegularExpressions.Regex.IsMatch(entry, "\\A\"[0-9a-fA-F]{32}\"\\z"))
                            throw new ArgumentException(field.Name + " 必须为 GUID 数组。");
                    }
                    else if (element == typeof(int))
                    {
                        ValidateMcpModeNumber(entry, true);
                        if (field.Name == "spawnTimes" && double.Parse(entry, System.Globalization.CultureInfo.InvariantCulture) > 86400)
                            throw new ArgumentException("spawnTimes 须在0到86400；队列只接受格式有效的旧数组。");
                    }
                    else
                    {
                        ValidateMcpModeJson(entry, element, queueOnlyPlayer && field.Name == "superDoorRules");
                        if (element == typeof(HordeDoorQueueDto))
                        {
                            var row = JsonUtility.FromJson<HordeDoorQueueDto>(entry);
                            var count = row.normalCount + row.level2Count + row.superCount;
                            if (row.normalCount > 256 || row.level2Count > 256 || row.superCount > 256 || count > 256
                                || row.startTimeSeconds > 86400 || row.intervalSeconds > 86400
                                || (count > 0 && (long)row.startTimeSeconds + (long)(count - 1) * row.intervalSeconds > 86400))
                                throw new ArgumentException("doorQueues 单门可为零，整波须1到256，起始/间隔及非零行最后时间须在0到86400。");
                        }
                    }
                }
            }
            else if (field.FieldType == typeof(HordeSuperConfigDto) || field.FieldType == typeof(HordeSmartConfigDto))
            {
                if (value != "null") ValidateMcpModeJson(value, field.FieldType);
            }
            else
            {
                ValidateMcpModeNumber(value, field.FieldType == typeof(int), dormantRule ? int.MinValue : field.Name == "difficultyOffset" ? -25 : field.Name == "superEnemyCount" ? -1 : 0, dormantRule ? int.MaxValue : 1000000);
                if (field.Name == "superEnemyCount" && double.Parse(value, System.Globalization.CultureInfo.InvariantCulture) > 256)
                    throw new ArgumentException("superEnemyCount 必须在 -1 到 256 之间。");
            }
        }
    }

    private static void ValidateMcpModeNumber(string value, bool integer, int minimum = 0, int maximum = 1000000)
    {
        double number;
        if (!System.Text.RegularExpressions.Regex.IsMatch(value, @"\A-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\z")
            || !double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number)
            || double.IsNaN(number) || double.IsInfinity(number) || number < minimum || number > maximum
            || (integer && (number != Math.Truncate(number)
                || number < int.MinValue || number > int.MaxValue)))
            throw new ArgumentException("config 数字类型无效。");
    }

    private static string McpResult(string id, string result)
    {
        return "{\"jsonrpc\":\"2.0\",\"id\":" + (id ?? "null") + ",\"result\":" + result + "}";
    }

    private static string McpError(string id, int code, string message)
    {
        return "{\"jsonrpc\":\"2.0\",\"id\":" + (id ?? "null") +
            ",\"error\":{\"code\":" + code + ",\"message\":" + JsonString(message) + "}}";
    }

    private static string JsonString(string value)
    {
        return "\"" + EscapeJson(value) + "\"";
    }

    private static string EscapeJson(string value)
    {
        if (value == null)
            return "";
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
    }

    private static string ExtractJsonProperty(string json, string property)
    {
        if (string.IsNullOrEmpty(json))
            return null;
        var marker = "\"" + property + "\"";
        var start = json.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
            return null;
        start = json.IndexOf(':', start + marker.Length);
        if (start < 0)
            return null;
        start++;
        while (start < json.Length && char.IsWhiteSpace(json[start]))
            start++;
        if (start >= json.Length)
            return null;
        if (json[start] == '"')
        {
            var end = start + 1;
            while (end < json.Length)
            {
                if (json[end] == '"' && json[end - 1] != '\\')
                    return json.Substring(start, end - start + 1);
                end++;
            }
            return null;
        }
        var scalarEnd = start;
        while (scalarEnd < json.Length && ",}".IndexOf(json[scalarEnd]) < 0)
            scalarEnd++;
        return json.Substring(start, scalarEnd - start).Trim();
    }

    private static LevelSetSceneListDto ScanLevelSetScenes()
    {
        var root = Path.Combine(Application.dataPath, "LevelSets");
        var scenes = new List<LevelSetSceneDto>();
        if (!Directory.Exists(root))
            return new LevelSetSceneListDto { scenes = scenes.ToArray() };

        foreach (var file in Directory.GetFiles(root, "*.unity", SearchOption.AllDirectories))
        {
            if (!file.Replace('\\', '/').Contains("/scenes/"))
                continue;

            var assetPath = "Assets" + file.Replace(Application.dataPath, "").Replace('\\', '/');
            var parts = assetPath.Split('/');
            string levelSet = parts.Length > 2 ? parts[2] : "";
            scenes.Add(new LevelSetSceneDto
            {
                assetPath = assetPath,
                levelSet = levelSet,
                sceneName = Path.GetFileNameWithoutExtension(file)
            });
        }

        // 编辑器顶栏下拉与关卡管理列表对齐：按 LevelSetInfoSO.levelInfos 的游戏内顺序，
        // 而不是场景路径字母序（s_ 前缀会把第 1 关排到后面）。
        // 未登记进 levelInfos 的游离场景排在该集末尾，再按场景名。
        var orderBySet = new Dictionary<string, Dictionary<string, int>>();
        for (int i = 0; i < scenes.Count; i++)
        {
            var setName = scenes[i].levelSet;
            if (string.IsNullOrEmpty(setName) || orderBySet.ContainsKey(setName))
                continue;
            orderBySet[setName] = LayoutEditorLevelAdminApi.SceneNameOrder(setName);
        }

        scenes.Sort((a, b) =>
        {
            int setCmp = string.Compare(a.levelSet ?? "", b.levelSet ?? "", StringComparison.Ordinal);
            if (setCmp != 0)
                return setCmp;
            int ia = SceneOrderIndex(orderBySet, a);
            int ib = SceneOrderIndex(orderBySet, b);
            if (ia != ib)
                return ia.CompareTo(ib);
            return string.Compare(a.sceneName ?? "", b.sceneName ?? "", StringComparison.Ordinal);
        });
        return new LevelSetSceneListDto { scenes = scenes.ToArray() };
    }

    private static int SceneOrderIndex(
        Dictionary<string, Dictionary<string, int>> orderBySet,
        LevelSetSceneDto scene)
    {
        if (scene == null || string.IsNullOrEmpty(scene.levelSet) || string.IsNullOrEmpty(scene.sceneName))
            return int.MaxValue;
        Dictionary<string, int> map;
        if (!orderBySet.TryGetValue(scene.levelSet, out map) || map == null)
            return int.MaxValue;
        int idx;
        if (!map.TryGetValue(scene.sceneName, out idx))
            return int.MaxValue;
        return idx;
    }

    private static bool TryServeStatic(string path, string query, HttpListenerResponse response)
    {
        if (path.StartsWith("/api/", StringComparison.Ordinal))
            return false;

        if (path == "/index.html")
        {
            WriteRedirect(response, "/" + (query ?? ""));
            return true;
        }

        if (path == "/")
            path = "/index.html";

        // 菜谱清单列表：clean URL（/recipes 与 /recipes/ 均指向 dist/recipes.html）
        if (path == "/recipes" || path == "/recipes/")
            path = "/recipes.html";

        // SPA 子路由（/layout、/guide/:id、/custom-recipes/burger-maker 等）→ index.html
        var webRoot = LayoutEditorPaths.WebDistRoot;
        if (!Directory.Exists(webRoot))
            return false;

        var filePath = Path.GetFullPath(Path.Combine(webRoot, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        if (!LayoutEditorPaths.IsPathUnderRoot(filePath, webRoot))
            return false;

        if (!File.Exists(filePath))
        {
            if (path == "/index.html" || (!path.Contains(".") && !path.StartsWith("/api/", StringComparison.Ordinal)))
            {
                filePath = Path.Combine(webRoot, "index.html");
                if (!File.Exists(filePath))
                    return false;
            }
            else
            {
                return false;
            }
        }

        var bytes = File.ReadAllBytes(filePath);
        _responseSent = true;
        response.ContentType = GetContentType(filePath);
        if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            response.Headers["Cache-Control"] = "no-cache";
        response.StatusCode = 200;
        response.ContentLength64 = bytes.Length;
        response.OutputStream.Write(bytes, 0, bytes.Length);
        response.OutputStream.Close();
        return true;
    }

    private static void WriteRedirect(HttpListenerResponse response, string location)
    {
        _responseSent = true;
        response.StatusCode = 302;
        response.RedirectLocation = location;
        response.ContentLength64 = 0;
        response.OutputStream.Close();
    }

    private static string GetContentType(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        switch (ext)
        {
            case ".html": return "text/html; charset=utf-8";
            case ".js": return "application/javascript; charset=utf-8";
            case ".css": return "text/css; charset=utf-8";
            case ".json": return "application/json; charset=utf-8";
            case ".svg": return "image/svg+xml";
            case ".png": return "image/png";
            default: return "application/octet-stream";
        }
    }

    /// <summary>写回强校验：空气斜坡。坡角 >58° 会被 GroundCast 丢弃（c_maxGroundAngle，
    /// 玩家走不上去）；>45° 给出原版坡度范围提醒但不阻断。返回 null=通过。</summary>
    private static string ValidateAirSlopeConfigs(LayoutDocumentDto doc)
    {
        if (doc == null || doc.items == null)
            return null;
        var problems = new List<string>();
        foreach (var it in doc.items)
        {
            if (it == null || !it.airSlope)
                continue;
            if (it.slope == null)
            {
                problems.Add((it.displayName ?? "AirSlope") + "：空气斜坡缺少坡参数");
                continue;
            }
            if (it.slope.angleDeg > 58f + 0.01f || it.slope.angleDeg < 0.5f)
                problems.Add((it.displayName ?? "AirSlope") + "：坡角必须在 0.5°~58°（GroundCast 上限 58°，超过玩家无法走上）");
            else if (it.slope.angleDeg > 45f)
                LayoutEditorLog.LogWarning("[LayoutEditor] " + (it.displayName ?? "AirSlope")
                    + "：坡角 " + it.slope.angleDeg.ToString("0.#") + "° 偏陡（原版斜坡 40~46.5°），可能出现上坡卡顿");
            if (it.slope.lengthCells < 0.5f)
                problems.Add((it.displayName ?? "AirSlope") + "：坡道长度至少 0.5 格");
            if (it.slope.widthCells < 0.5f)
                problems.Add((it.displayName ?? "AirSlope") + "：坡道宽度至少 0.5 格");
        }
        if (problems.Count == 0)
            return null;
        return "写回被阻断（" + problems.Count + " 处），请修复后再试：" + string.Join("；", problems.ToArray());
    }

    /// <summary>Web 储物背包：capacity 枚举；initialFill ≤ capacity。
    /// （3.8.10 起取出恒 FIFO：pickMode 一律归一，不再校验/阻断）</summary>
    private static string ValidateWebBackpackConfigs(LayoutDocumentDto doc)
    {
        if (doc == null || doc.items == null)
            return null;
        var validCaps = new HashSet<int> { 1, 2, 4, 6, 9, 12, 16, 20, 25, 30 };
        var problems = new List<string>();
        foreach (var it in doc.items)
        {
            if (it == null || it.stubKind != "WebBackpack" || it.webBackpack == null)
                continue;
            var cap = it.webBackpack.capacity;
            if (!validCaps.Contains(cap))
            {
                if (cap > 30)
                    it.webBackpack.capacity = 30; // 历史兼容：曾支持 36（线上 >31 截断，3.8.17 收回）→ 归一
                else
                    problems.Add((it.displayName ?? "Web背包") + "：容量必须为 1/2/4/6/9/12/16/20/25/30");
            }
            it.webBackpack.pickMode = "fifo"; // 取出恒 FIFO（历史 random 值归一）
            var fill = it.webBackpack.initialFillGuids != null ? it.webBackpack.initialFillGuids.Length : 0;
            if (fill > cap)
                problems.Add((it.displayName ?? "Web背包") + "：初始填充不能超过容量（" + fill + ">" + cap + "）");
        }
        if (problems.Count == 0)
            return null;
        return "写回被阻断（" + problems.Count + " 处），请修复后再试：" + string.Join("；", problems.ToArray());
    }

    /// <summary>写回强校验：按钮控速档位 ≥2 且全非 0；生成器批次参数归一
    /// （batchCount 1~50、triggerTime>0、buttonCooldown≥0）。返回 null=通过。</summary>
    private static string ValidateSpeedControlConfigs(LayoutDocumentDto doc)
    {
        if (doc == null || doc.items == null)
            return null;
        var problems = new List<string>();
        foreach (var it in doc.items)
        {
            if (it == null)
                continue;
            if (it.stubKind != "Travelator" && it.travelator != null)
                it.travelator.speedControl = null;
            if (it.stubKind != "Conveyor" && it.conveyor != null)
                it.conveyor.speedControl = null;
            LayoutSpeedControlDto sc = null;
            string label = null;
            if (it.stubKind == "Travelator" && it.travelator != null &&
                it.travelator.speedControl != null)
            {
                sc = it.travelator.speedControl;
                label = "步带";
            }
            else if (it.stubKind == "Conveyor" && it.conveyor != null &&
                     it.conveyor.speedControl != null)
            {
                sc = it.conveyor.speedControl;
                label = "传送带";
            }
            if (sc != null && sc.enabled)
            {
                if (sc.levels == null || sc.levels.Length == 0)
                {
                    sc.enabled = false;
                }
                else if (sc.levels.Length < 2)
                {
                    problems.Add(label + "「按钮控速」至少需要 2 个速度档位");
                }
                else
                {
                    for (int i = 0; i < sc.levels.Length; i++)
                    {
                        if (Mathf.Approximately(sc.levels[i], 0f))
                        {
                            problems.Add(label + "「按钮控速」第 " + (i + 1) + " 档速度为 0（无意义），请删除或修改");
                            break;
                        }
                    }
                    // 档位上限 8（规格 §1 列表 2~8 档；前端同款截断）
                    if (sc.levels.Length > 8)
                    {
                        var trimmed = new float[8];
                        System.Array.Copy(sc.levels, trimmed, 8);
                        sc.levels = trimmed;
                    }
                }
            }
            if (it.foodSpawner != null && it.foodSpawner.startByButton)
            {
                var fs = it.foodSpawner;
                fs.batchCount = Mathf.Clamp(fs.batchCount <= 0 ? 1 : fs.batchCount, 1, 50);
                if (fs.triggerTime <= 0f)
                    fs.triggerTime = 5f;
                if (fs.buttonCooldown < 0f)
                    fs.buttonCooldown = 0f;
                // 互斥归一：按钮模式下开局不再自动送出（MCP 直传畸形文档兜底）
                fs.triggerAtStart = false;
            }
        }
        return problems.Count > 0
            ? "写回被阻断（" + problems.Count + " 处），请修复后再试：" + string.Join("；", problems.ToArray())
            : null;
    }

    /// <summary>写回强校验：普通食材箱（含背包，不含饮料/酱料机）必须配 1 种食材；
    /// 随机食材箱（RandomDispenser 或携带随机配置）必须 ≥2 种候选。返回 null=通过。</summary>
    /// <summary>热水器配置校验：每台热水器须有开关联动（switchLinks 目标为本机，
    /// 触发名默认 Switch），否则无法烧水。多开关指向同一台仅提示。</summary>
    private static string ValidateKettleConfigs(LayoutDocumentDto doc)
    {
        if (doc == null || doc.items == null)
            return null;
        var problems = new List<string>();
        var linkedTargets = new HashSet<string>();
        if (doc.switchLinks != null)
        {
            foreach (var l in doc.switchLinks)
            {
                if (l != null && !string.IsNullOrEmpty(l.targetId))
                    linkedTargets.Add(l.targetId);
            }
        }
        foreach (var it in doc.items)
        {
            if (it == null || it.stubKind != "Kettle")
                continue;
            var pid = System.IO.Path.GetFileNameWithoutExtension(it.prefabAssetPath ?? "");
            // 场景实例 id 形如 u:<instanceID>；文档联动按同键匹配
            var iid = it.instanceId ?? "";
            if (!linkedTargets.Contains(iid))
                problems.Add((it.displayName ?? pid) + "：热水器未联动开关（在物品上右键「触发源」或用开关拉线到热水器），无法烧水");
        }
        return problems.Count > 0 ? string.Join("；", problems.ToArray()) : null;
    }

    private static string ValidateDispenserConfigs(LayoutDocumentDto doc)
    {
        if (doc == null || doc.items == null)
            return null;
        var problems = new List<string>();
        foreach (var it in doc.items)
        {
            if (it == null || it.stubKind != "Dispenser" || it.dispenser == null)
                continue;
            var pid = System.IO.Path.GetFileNameWithoutExtension(it.prefabAssetPath ?? "");
            if (LayoutEditorStubIO.IsSpecialDispenserPrefabId(pid))
                continue;
            var rndCount = it.dispenser.randomItemGuids != null ? it.dispenser.randomItemGuids.Length : 0;
            var airOn = it.dispenser.airWeight >= 1f;
            var isRandom = pid == "RandomDispenser" || rndCount > 0 || airOn;
            if (isRandom)
            {
                // 空气规则（与 web sceneIO 同款）：真实食材 ≥1（纯空气箱无意义），
                // 总候选（真实+空气）≥2；1 真实 + 空气 = 合法。
                if (rndCount < 1)
                    problems.Add((it.displayName ?? pid) + "：随机食材箱至少需要 1 种真实食材（空气不算）");
                else if (rndCount + (airOn ? 1 : 0) < 2)
                    problems.Add((it.displayName ?? pid) + "：随机食材箱候选（含空气）至少 2 种");
            }
            else if (string.IsNullOrEmpty(it.dispenser.spawnerItemPrefabGuid))
            {
                problems.Add((it.displayName ?? pid) + "：普通食材箱未设置食材");
            }
        }
        if (problems.Count == 0)
            return null;
        return "写回被阻断（" + problems.Count + " 处），请修复后再试：" + string.Join("；", problems.ToArray());
    }

    /// <summary>写回强校验：随机触发器（web 侧同款规则的后端兜底）。
    ///  候选 ≥2、信号名非空、权重 ≥0、参数模式字段完整（候选模式 ≥1 个非空值、
    ///  区间模式 min≠max）、目标引用不得指向自身节点（自环）、rt: 目标必须是
    ///  文档内存在的其它节点。返回 null=通过。</summary>
    private static string ValidateRandomTriggerConfigs(LayoutDocumentDto doc)
    {
        if (doc == null || doc.randomTriggers == null || doc.randomTriggers.links == null)
            return null;
        var problems = new List<string>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        // 全部节点 id 集合（先收集再校验：rt: 目标可引用任意顺序声明的节点）。
        var linkIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pre in doc.randomTriggers.links)
        {
            if (pre != null && !string.IsNullOrEmpty(pre.id))
                linkIds.Add(pre.id);
        }
        foreach (var link in doc.randomTriggers.links)
        {
            if (link == null)
                continue;
            if (string.IsNullOrEmpty(link.id))
            {
                problems.Add("随机触发器：存在缺少 id 的节点");
                continue;
            }
            if (!seenIds.Add(link.id))
            {
                problems.Add("随机触发器：「" + link.id + "」id 重复");
                continue;
            }
            if (link.cooldownSeconds < 0f)
                link.cooldownSeconds = 0f; // 负冷却无意义，归一
            var entries = link.entries != null ? link.entries : new LayoutRandomTriggerEntryDto[0];
            int valid = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry == null)
                    continue;
                var label = "随机触发器「" + link.id + "」候选 #" + (i + 1);
                if (string.IsNullOrEmpty((entry.trigger ?? "").Trim()))
                {
                    problems.Add(label + "：信号名为空");
                    continue;
                }
                if (entry.weight < 0f)
                {
                    problems.Add(label + "：权重不能为负（" + entry.weight + "）");
                    continue;
                }
                if (!string.IsNullOrEmpty(entry.targetRef) &&
                    entry.targetRef.StartsWith("rt:", StringComparison.Ordinal))
                {
                    if (entry.targetRef == "rt:" + link.id)
                    {
                        problems.Add(label + "：目标不能指向自身节点（无限自环）");
                        continue;
                    }
                    if (!linkIds.Contains(entry.targetRef.Substring(3)))
                    {
                        problems.Add(label + "：目标随机触发器节点不存在（已删？）" + entry.targetRef);
                        continue;
                    }
                }
                var perr = ValidateRandomTriggerParam(entry.param, label);
                if (perr != null)
                {
                    problems.Add(perr);
                    continue;
                }
                valid++;
            }
            if (valid < 2)
                problems.Add("随机触发器「" + link.id + "」：有效候选不足 2 个（" + valid + "）");
        }
        if (problems.Count == 0)
            return null;
        return "写回被阻断（" + problems.Count + " 处），请修复后再试：" + string.Join("；", problems.ToArray());
    }

    private static string ValidateRandomTriggerParam(LayoutRandomTriggerParamDto p, string label)
    {
        if (p == null || p.mode == 0)
            return null;
        if (p.mode < 1 || p.mode > 5)
            return label + "：未知参数模式 " + p.mode;
        if (p.mode == 1 && string.IsNullOrEmpty((p.fixedValue ?? "").Trim()))
            return label + "：固定参数值为空";
        if (p.mode == 2)
        {
            var count = 0;
            if (p.candidates != null)
            {
                for (int i = 0; i < p.candidates.Length; i++)
                    if (!string.IsNullOrEmpty((p.candidates[i] ?? "").Trim()))
                        count++;
            }
            if (count < 1)
                return label + "：候选列表为空（至少 1 个非空候选）";
        }
        if (p.mode == 3)
        {
            if (p.stringLength < 1 || p.stringLength > 64)
                return label + "：随机字符串长度须在 1~64（当前 " + p.stringLength + "）";
            if (!string.IsNullOrEmpty(p.charset) && p.charset.Length < 2)
                return label + "：自定义字符集至少 2 个字符";
        }
        if (p.mode == 4 && (p.digits < 1 || p.digits > 9))
            return label + "：随机数值位数须在 1~9（当前 " + p.digits + "）";
        if (p.mode == 5)
        {
            if (Mathf.Approximately(p.minValue, p.maxValue))
                return label + "：数值区间最小值与最大值相等";
            if (p.decimals < 0 || p.decimals > 6)
                return label + "：小数位须在 0~6（当前 " + p.decimals + "）";
        }
        return null;
    }

    /// <summary>写回强校验：传送门方向。
    ///  ① 每扇传送门都必须有出口绑定——游戏侧「出口为空」= 只收不发，但编辑器无法
    ///     直接表达（宿主/mod 的 LateSetup 对 null exitPortal 无判空即 NRE），写回链
    ///     会把它降级成装饰件；单向一律用「仅作为出口」标记 + 回指占位表达。
    ///  ② 出口指向必须是场景里存在的另一扇传送门（不能指向自己）。
    ///  ③ exitOnly=true 的门必须被至少一扇【非 exitOnly】的门指向，否则没有任何
    ///     入口能把东西送进来（配置无意义，多半是删了入口门的残留）。
    ///  返回 null=通过。</summary>
    private static string ValidateTeleportalConfigs(LayoutDocumentDto doc)
    {
        if (doc == null || doc.items == null)
            return null;
        var portals = new List<LayoutItemDto>();
        foreach (var it in doc.items)
        {
            if (it != null && it.stubKind == "Teleportal")
                portals.Add(it);
        }
        if (portals.Count == 0)
            return null;

        var byId = new Dictionary<string, LayoutItemDto>(StringComparer.Ordinal);
        foreach (var p in portals)
        {
            if (!string.IsNullOrEmpty(p.instanceId) && !byId.ContainsKey(p.instanceId))
                byId.Add(p.instanceId, p);
        }
        // 被哪些「非仅出口」的门指向（= 真正的入口来源）
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in portals)
        {
            if (p.teleportal == null || p.teleportal.exitOnly)
                continue;
            var exit = p.teleportal.exitPortalInstanceId;
            if (!string.IsNullOrEmpty(exit))
                referenced.Add(exit);
        }

        var problems = new List<string>();
        foreach (var p in portals)
        {
            var label = !string.IsNullOrEmpty(p.displayName) ? p.displayName : "传送门";
            var tp = p.teleportal;
            var exit = tp != null ? tp.exitPortalInstanceId : null;
            if (tp == null || string.IsNullOrEmpty(exit))
            {
                problems.Add(label + "：未设置出口（单向请在入口门上取消「双向传送」，"
                    + "出口门会自动回指入口）");
                continue;
            }
            if (exit == p.instanceId)
            {
                problems.Add(label + "：出口不能指向自己");
                continue;
            }
            if (!byId.ContainsKey(exit))
            {
                problems.Add(label + "：出口指向的对象不是当前场景里的传送门");
                continue;
            }
            if (tp.exitOnly && !referenced.Contains(p.instanceId))
                problems.Add(label + "：标记为「仅作为出口」但没有任何入口门指向它"
                    + "（入口门可能已被删除）");
        }
        if (problems.Count == 0)
            return null;
        return "写回被阻断（" + problems.Count + " 处传送门配置问题），请修复后再试："
            + string.Join("；", problems.ToArray());
    }

    /// <summary>导出/写回诊断（2026-09-03 大炮 ×16 事故排查）：物品总数 + 重复 guid
    /// 分组明细（prefabId、层级路径、坐标、instanceId）。GET 侧 = Unity 导出实况，
    /// POST 侧 = web 发来的文档——两侧对照即可定位重复产生在哪一端。常规场景无重复
    /// 时只打一行总数。</summary>
    private static void LogExportDiagnostics(string phase, LayoutDocumentDto doc)
    {
        try
        {
            if (doc == null || doc.items == null)
                return;
            var total = 0;
            var byGuid = new Dictionary<string, List<LayoutItemDto>>();
            foreach (var it in doc.items)
            {
                if (it == null)
                    continue;
                total++;
                var key = !string.IsNullOrEmpty(it.prefabGuid) ? it.prefabGuid : (it.prefabAssetPath ?? "?");
                List<LayoutItemDto> lst;
                if (!byGuid.TryGetValue(key, out lst))
                {
                    lst = new List<LayoutItemDto>();
                    byGuid[key] = lst;
                }
                lst.Add(it);
            }
            var dupGroups = 0;
            var dupItems = 0;
            var warned = 0;
            foreach (var kv in byGuid)
            {
                if (kv.Value.Count <= 1)
                    continue;
                dupGroups++;
                dupItems += kv.Value.Count;
                var first = kv.Value[0];
                var pid = !string.IsNullOrEmpty(first.prefabAssetPath)
                    ? Path.GetFileNameWithoutExtension(first.prefabAssetPath)
                    : kv.Key;
                // Player ×N 是合法多出生点，不告警（只计入总数行）
                if (pid == "Player" || string.Equals(first.parentPath, "Chefs", StringComparison.Ordinal))
                    continue;
                warned++;
                var sb = new StringBuilder();
                for (int i = 0; i < kv.Value.Count && i < 20; i++)
                {
                    var it = kv.Value[i];
                    if (i > 0)
                        sb.Append(" | ");
                    sb.Append(it.hierarchyPath ?? "?")
                        .Append(" @(")
                        .Append(it.worldPosition != null ? it.worldPosition.x.ToString("0.##") : "?")
                        .Append(",")
                        .Append(it.worldPosition != null ? it.worldPosition.z.ToString("0.##") : "?")
                        .Append(") id=")
                        .Append(it.instanceId);
                }
                if (kv.Value.Count > 20)
                    sb.Append(" | …共 ").Append(kv.Value.Count).Append(" 条");
                LayoutEditorLog.LogWarning("[导出诊断] " + phase + "：重复条目 " + pid + " ×" + kv.Value.Count +
                    "（guid " + kv.Key + "）：" + sb);
            }
            LayoutEditorLog.Log("[导出诊断] " + phase + "：物品总数 " + total +
                (warned > 0
                    ? "（重复 guid 组 " + dupGroups + "，涉及 " + dupItems + " 条，异常 " + warned + " 组见上方明细）"
                    : dupGroups > 0
                        ? "（重复 guid 组 " + dupGroups + " 均为 Player 多出生点，正常）"
                        : "，无重复 guid"));
        }
        catch (Exception e)
        {
            LayoutEditorLog.LogWarning("[导出诊断] " + phase + " 失败: " + e.Message);
        }
    }

    /// <summary>随机食材箱链路追踪（定位 web↔Unity 数据丢失环节）：统计 doc 中
    /// Dispenser 项的随机配置。POST 解析 vs GET 导出两处日志对比即可锁定丢失环节；
    /// 若写回后本日志完全不出现，说明编辑器仍在运行旧程序集（未重编译）。</summary>
    private static void LogDispenserTrace(string phase, LayoutDocumentDto doc)
    {
        try
        {
            if (doc == null || doc.items == null)
            {
                LayoutEditorLog.Log("[随机箱链路] " + phase + ": doc/items 为空");
                return;
            }
            var dispensers = 0;
            var withRandom = 0;
            var sb = new StringBuilder();
            foreach (var it in doc.items)
            {
                if (it == null || it.stubKind != "Dispenser" || it.dispenser == null)
                    continue;
                dispensers++;
                var n = it.dispenser.randomItemGuids != null ? it.dispenser.randomItemGuids.Length : 0;
                if (n <= 0)
                    continue;
                withRandom++;
                if (sb.Length > 0)
                    sb.Append("; ");
                sb.Append(it.displayName ?? it.instanceId ?? "?").Append(" 随机 ").Append(n).Append(" 种 [")
                    .Append(string.Join(",", it.dispenser.randomItemGuids)).Append("] 权重 [")
                    .Append(it.dispenser.randomWeights != null
                        ? string.Join(",", System.Array.ConvertAll(it.dispenser.randomWeights,
                            delegate(float w) { return w.ToString("0.##"); }))
                        : "").Append("]")
                    .Append(it.dispenser.airWeight >= 1f
                        ? " 空气×" + it.dispenser.airWeight.ToString("0.##")
                        : "");
            }
            LayoutEditorLog.Log("[随机箱链路] " + phase + ": Dispenser " + dispensers + " 个，含随机配置 "
                + withRandom + " 个" + (withRandom > 0 ? " → " + sb : ""));
        }
        catch (Exception ex)
        {
            LayoutEditorLog.LogWarning("[随机箱链路] " + phase + " 日志异常: " + ex.Message);
        }
    }

    /// <summary>回源 PNG（web 图标缩略图直接读 Assets/commonW1/question_mark 源文件）。</summary>
    private static void WritePngFile(HttpListenerResponse response, string absPath)
    {
        try
        {
            var bytes = File.ReadAllBytes(absPath);
            response.StatusCode = 200;
            response.ContentType = "image/png";
            response.ContentLength64 = bytes.Length;
            response.OutputStream.Write(bytes, 0, bytes.Length);
            response.OutputStream.Close();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[LayoutEditor] question mark icon write failed: " + ex.Message);
        }
    }

    private static string ReadBody(HttpListenerRequest request)
    {
        if (!request.HasEntityBody)
            return "";

        using (var reader = new StreamReader(request.InputStream, new UTF8Encoding(false)))
            return reader.ReadToEnd();
    }

    private static string ReadBody(HttpListenerRequest request, int maximumBytes)
    {
        if (request.ContentLength64 > maximumBytes)
            throw new InvalidDataException("请求体超过大小上限。");
        using (var stream = new MemoryStream())
        {
            var buffer = new byte[8192];
            int count;
            while ((count = request.InputStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (stream.Length + count > maximumBytes)
                    throw new InvalidDataException("请求体超过大小上限。");
                stream.Write(buffer, 0, count);
            }
            return new UTF8Encoding(false, true).GetString(stream.ToArray());
        }
    }

    private static void WriteJson(HttpListenerResponse response, int status, string json)
    {
        WriteText(response, status, json, "application/json; charset=utf-8");
    }

    private static void WriteText(HttpListenerResponse response, int status, string text, string contentType = "text/plain; charset=utf-8")
    {
        if (_responseSent)
            return; // 响应已写出，避免重复写抛异常
        try
        {
            _responseSent = true;
            var bytes = Encoding.UTF8.GetBytes(text ?? "");
            response.StatusCode = status;
            response.ContentType = contentType;
            response.ContentLength64 = bytes.Length;
            response.OutputStream.Write(bytes, 0, bytes.Length);
            response.OutputStream.Close();
        }
        catch (Exception ex)
        {
            // 响应头可能已被其它路径送出（"Cannot be changed after headers are sent"），
            // 此时无法再写任何内容，仅记录，避免异常传播到主线程泵导致刷屏。
            _responseSent = true;
            Debug.LogWarning("[LayoutEditor] write response skipped: " + ex.Message);
        }
    }

    private static void WriteAdminResult(HttpListenerResponse response, string error)
    {
        if (!string.IsNullOrEmpty(error))
            WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = error }));
        else
            WriteJson(response, 200, "{\"ok\":true}");
    }

    /// <summary>/api/web-assets/manifest：聚合 audio / counter-skins / decor / food-icons 导出可用性与数量。
    ///  只读 exports/ 文件系统；给编辑器 Web 与外部 Web 前端统一的发现入口。</summary>
    private static WebAssetsManifestDto BuildWebAssetsManifest()
    {
        string root = LayoutEditorPaths.ExportsRoot;
        var dto = new WebAssetsManifestDto();
        long versionTicks = 0;

        string audioManifest = Path.Combine(root, "audio/audio-exports.json");
        dto.audio = new WebAssetCategoryDto();
        dto.audio.available = File.Exists(audioManifest);
        dto.audio.manifest = "/api/audio/exports";
        dto.audio.baseUrl = "/api/audio/stream";
        if (dto.audio.available)
        {
            dto.audio.version = File.GetLastWriteTimeUtc(audioManifest).Ticks.ToString("x");
            versionTicks = Math.Max(versionTicks, File.GetLastWriteTimeUtc(audioManifest).Ticks);
            try
            {
                string audioRoot = Path.GetDirectoryName(audioManifest);
                dto.audio.count = Directory.GetFiles(audioRoot, "*.ogg", SearchOption.AllDirectories).Length
                    + Directory.GetFiles(audioRoot, "*.wav", SearchOption.AllDirectories).Length;
            }
            catch { }
        }

        string counterRoot = Path.Combine(root, "counter-skins");
        string counterManifest = Path.Combine(counterRoot, "manifest.json");
        string iconManifest = Path.Combine(counterRoot, "icons/manifest.json");
        dto.counterSkins = new WebAssetCategoryDto();
        dto.counterSkins.available = File.Exists(counterManifest);
        dto.counterSkins.manifest = "/api/counter-skins/3d/manifest.json";
        dto.counterSkins.baseUrl = "/api/counter-skins/3d/";
        if (dto.counterSkins.available)
        {
            dto.counterSkins.version = File.GetLastWriteTimeUtc(counterManifest).Ticks.ToString("x");
            versionTicks = Math.Max(versionTicks, File.GetLastWriteTimeUtc(counterManifest).Ticks);
            try { dto.counterSkins.count = Directory.GetFiles(counterRoot, "*.obj").Length; }
            catch { }
        }
        if (File.Exists(iconManifest))
        {
            dto.counterSkins.available = true;
            versionTicks = Math.Max(versionTicks, File.GetLastWriteTimeUtc(iconManifest).Ticks);
            try
            {
                dto.counterSkins.iconCount = Directory.GetFiles(Path.Combine(counterRoot, "icons"), "*.png").Length;
            }
            catch { }
        }

        string decorRoot = Path.Combine(root, "decor");
        string decorManifest = Path.Combine(decorRoot, "manifest.json");
        dto.decor = new WebAssetCategoryDto();
        dto.decor.available = File.Exists(decorManifest);
        dto.decor.manifest = "/api/web-assets/decor/manifest.json";
        dto.decor.baseUrl = "/api/web-assets/decor/";
        if (dto.decor.available)
        {
            dto.decor.version = File.GetLastWriteTimeUtc(decorManifest).Ticks.ToString("x");
            versionTicks = Math.Max(versionTicks, File.GetLastWriteTimeUtc(decorManifest).Ticks);
            try
            {
                if (Directory.Exists(Path.Combine(decorRoot, "front")))
                    dto.decor.count = Directory.GetFiles(Path.Combine(decorRoot, "front"), "*.png").Length;
                if (Directory.Exists(Path.Combine(decorRoot, "back")))
                    dto.decor.backCount = Directory.GetFiles(Path.Combine(decorRoot, "back"), "*.png").Length;
            }
            catch { }
        }

        string foodRoot = Path.Combine(root, "food-icons");
        string foodManifest = Path.Combine(foodRoot, "manifest.json");
        dto.foodIcons = new WebAssetCategoryDto();
        dto.foodIcons.manifest = "/api/web-assets/food-icons/manifest.json";
        dto.foodIcons.baseUrl = "/api/web-assets/food-icons/";
        dto.foodIcons.available = File.Exists(foodManifest);
        if (dto.foodIcons.available)
        {
            dto.foodIcons.version = File.GetLastWriteTimeUtc(foodManifest).Ticks.ToString("x");
            versionTicks = Math.Max(versionTicks, File.GetLastWriteTimeUtc(foodManifest).Ticks);
            try
            {
                string recDir = Path.Combine(foodRoot, "recipes");
                string ingDir = Path.Combine(foodRoot, "ingredients");
                if (Directory.Exists(recDir))
                    dto.foodIcons.count = Directory.GetFiles(recDir, "*.png").Length;
                if (Directory.Exists(ingDir))
                    dto.foodIcons.iconCount = Directory.GetFiles(ingDir, "*.png").Length;
            }
            catch { }
        }

        dto.version = versionTicks.ToString("x");
        dto.generatedAt = DateTime.UtcNow.ToString("o");
        return dto;
    }

    /// <summary>/api/env/status：启动环境一次性自检（依赖文件/目录可用性聚合）。</summary>
    private static EnvStatusDto BuildEnvStatus(int port)
    {
        var dto = new EnvStatusDto
        {
            ok = true,
            port = port,
            staticDist = LayoutEditorPaths.IsWebDistReady(),
            schemaVersion = LayoutEditorRecipeKnowledge.BridgeSchemaVersion,
            knowledgeLoaded = LayoutEditorRecipeKnowledge.KnowledgeFileLoaded,
            dictionaryLoaded = LayoutEditorManualLookup.DictionaryLoaded
        };

        // 音频导出（exports/audio/）
        var audioManifest = Path.GetFullPath(Path.Combine(LayoutEditorPaths.ExportsRoot, "audio/audio-exports.json"));
        dto.audioExports = File.Exists(audioManifest);
        if (dto.audioExports)
        {
            try
            {
                string audioRoot = Path.GetDirectoryName(audioManifest);
                dto.audioExportClips = Directory.GetFiles(audioRoot, "*.ogg", SearchOption.AllDirectories).Length
                    + Directory.GetFiles(audioRoot, "*.wav", SearchOption.AllDirectories).Length;
            }
            catch { }
        }

        // 装饰双视图 / 桌台导出（exports/，Unity 一键导出产物）
        try
        {
            string decorRoot = Path.GetFullPath(Path.Combine(LayoutEditorPaths.ExportsRoot, "decor"));
            string decorManifest = Path.Combine(decorRoot, "manifest.json");
            dto.decorExports = File.Exists(decorManifest);
            if (dto.decorExports)
            {
                string frontDir = Path.Combine(decorRoot, "front");
                string backDir = Path.Combine(decorRoot, "back");
                if (Directory.Exists(frontDir))
                    dto.decorExportFront = Directory.GetFiles(frontDir, "*.png").Length;
                if (Directory.Exists(backDir))
                    dto.decorExportBack = Directory.GetFiles(backDir, "*.png").Length;
            }

            string counterRoot = Path.GetFullPath(Path.Combine(LayoutEditorPaths.ExportsRoot, "counter-skins"));
            dto.counterSkin3d = File.Exists(Path.Combine(counterRoot, "manifest.json"));
            if (dto.counterSkin3d)
                dto.counterSkin3dCount = Directory.GetFiles(counterRoot, "*.obj").Length;
            dto.counterSkinIcons = File.Exists(Path.Combine(counterRoot, "icons/manifest.json"));
            if (dto.counterSkinIcons && Directory.Exists(Path.Combine(counterRoot, "icons")))
                dto.counterSkinIconCount = Directory.GetFiles(Path.Combine(counterRoot, "icons"), "*.png").Length;
        }
        catch { }

        // 游戏 bundle（StreamingAssets/Windows，不计 .meta）
        var bundlesDir = Path.GetFullPath(Path.Combine(Application.dataPath, "StreamingAssets/Windows"));
        dto.gameBundles = Directory.Exists(bundlesDir);
        if (dto.gameBundles)
        {
            try
            {
                var files = Directory.GetFiles(bundlesDir);
                int count = 0;
                foreach (var f in files)
                {
                    if (!f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        count++;
                }
                dto.gameBundleCount = count;
            }
            catch { }
        }

        // dump_bundle/manifest.json（bundle 分析/依赖图）
        dto.dumpManifest = File.Exists(
            Path.GetFullPath(Path.Combine(Application.dataPath, "../dump_bundle/manifest.json")));

        return dto;
    }

    private static void ServeAudioExports(HttpListenerResponse response)
    {
        var manifestPath = Path.GetFullPath(Path.Combine(LayoutEditorPaths.ExportsRoot, "audio/audio-exports.json"));

        AudioExportManifestDto manifest = null;
        if (File.Exists(manifestPath))
        {
            try { manifest = JsonUtility.FromJson<AudioExportManifestDto>(File.ReadAllText(manifestPath)); }
            catch { manifest = null; }
        }
        if (manifest == null)
            manifest = new AudioExportManifestDto();
        if (manifest.bgm == null) manifest.bgm = new AudioExportBgmDto[0];
        if (manifest.sfx == null) manifest.sfx = new AudioExportSfxDirDto[0];
        if (manifest.ambiences == null) manifest.ambiences = new AudioExportAmbienceDto[0];

        // commonW5 本地曲目（OC1/AYCE）：源 .ogg 直出，不依赖 Unity「导出音频」菜单。
        // filename 使用 "project:Assets/commonW5/audio/..." 前缀，由 /api/audio/stream 解析。
        var bgm = new List<AudioExportBgmDto>(manifest.bgm);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < bgm.Count; i++)
        {
            var b = bgm[i];
            if (b != null && !string.IsNullOrEmpty(b.guid))
                seen.Add(b.guid);
        }
        var w5SoGuids = AssetDatabase.FindAssets("t:PseudoPrefabSO",
            new[] { "Assets/commonW5/pseudo_prefab_so/audio/music" });
        for (int i = 0; i < w5SoGuids.Length; i++)
        {
            var soGuid = w5SoGuids[i];
            if (!seen.Add(soGuid))
                continue;
            var soPath = AssetDatabase.GUIDToAssetPath(soGuid);
            var so = AssetDatabase.LoadAssetAtPath<PseudoPrefabSO>(soPath);
            var id = Path.GetFileNameWithoutExtension(soPath);
            string clipPath = null;
            if (so != null && so.asset != null)
                clipPath = AssetDatabase.GetAssetPath(so.asset);
            if (string.IsNullOrEmpty(clipPath))
                clipPath = FindCommonW5MusicClip(id);
            if (string.IsNullOrEmpty(clipPath) || !clipPath.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
                continue;
            string nameZh;
            string nameEn;
            LayoutEditorManualLookup.TryGet(id, out nameZh, out nameEn);
            if (string.IsNullOrEmpty(nameZh))
                nameZh = so != null ? so.prefabName : id;
            bgm.Add(new AudioExportBgmDto
            {
                guid = soGuid,
                id = id,
                nameZh = nameZh,
                filename = "project:" + clipPath
            });
        }
        manifest.bgm = bgm.ToArray();

        var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(manifest, true));
        _responseSent = true;
        response.ContentType = "application/json; charset=utf-8";
        response.StatusCode = 200;
        response.ContentLength64 = bytes.Length;
        response.OutputStream.Write(bytes, 0, bytes.Length);
        response.OutputStream.Close();
    }

    /// <summary>按 id 在 Assets/commonW5/audio 中查找同名 .ogg（so.asset 尚未补全时兜底）。</summary>
    private static string FindCommonW5MusicClip(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        var guids = AssetDatabase.FindAssets(id + " t:AudioClip", new[] { "Assets/commonW5/audio" });
        for (int i = 0; i < guids.Length; i++)
        {
            var p = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.Equals(Path.GetFileNameWithoutExtension(p), id, StringComparison.Ordinal))
                return p;
        }
        return null;
    }

    /// <summary>桌台皮肤 3D 资产只读路由：/api/counter-skins/3d/&lt;name&gt;。
    ///  数据源 exports/counter-skins/（Unity 菜单「素材导出 (Asset Export) → 导出桌台皮肤 3D 模型与俯视图」产物）。
    ///  文件名白名单（字母数字_-，obj/mtl/png/json）+ GetFullPath 防穿越。</summary>
    private static void ServeCounterSkin3dFile(string path, HttpListenerResponse response)
    {
        string prefix = "/api/counter-skins/3d/";
        string name = path.Substring(prefix.Length);
        if (name.Length == 0 || name.Contains("/") || name.Contains("\\") || name.Contains(".."))
        {
            WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "非法文件名。" }));
            return;
        }
        bool validName = true;
        foreach (char c in name)
        {
            if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.')) { validName = false; break; }
        }
        string ext = name.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".mtl", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                     ? name.Substring(name.LastIndexOf('.')) : "";
        if (!validName || ext.Length == 0 || name.Split('.').Length != 2)
        {
            WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "非法文件名。" }));
            return;
        }

        var root = Path.GetFullPath(Path.Combine(LayoutEditorPaths.ExportsRoot, "counter-skins"));
        var absPath = Path.GetFullPath(Path.Combine(root, name));
        if (!absPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(absPath))
        {
            WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "文件不存在（先在 Unity 菜单「素材导出 (Asset Export) → 导出桌台皮肤 3D 模型与俯视图」运行导出）。" }));
            return;
        }

        string contentType = ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "application/octet-stream";
        byte[] bytes = File.ReadAllBytes(absPath);
        response.StatusCode = 200;
        response.ContentType = contentType;
        response.Headers["Access-Control-Allow-Origin"] = "*";
        // obj URL 不带版本参数（openModelPreview 按 resourceBase+name 拼接）→ no-cache 保证重导出后即时生效
        response.Headers["Cache-Control"] = "no-cache";
        response.ContentLength64 = bytes.Length;
        try
        {
            response.OutputStream.Write(bytes, 0, bytes.Length);
        }
        finally
        {
            // 项目惯例：写满后必须 Close，否则 Mono HttpListener 缓冲不 flush、大文件（OBJ）响应不终结
            response.OutputStream.Close();
        }
    }

    private static void ServeAudioStream(HttpListenerRequest request, HttpListenerResponse response)
    {
        var rel = request.QueryString["path"];
        if (string.IsNullOrEmpty(rel))
        {
            WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "缺少参数 path。" }));
            return;
        }

        // commonW5 本地曲目："project:Assets/commonW5/audio/..."（源文件直出）。
        if (rel.StartsWith("project:", StringComparison.Ordinal))
        {
            var projectRel = rel.Substring("project:".Length).Replace("\\", "/");
            var w5AudioRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "../Assets/commonW5/audio"));
            if (!projectRel.StartsWith("Assets/commonW5/audio/", StringComparison.Ordinal))
            {
                WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "音频文件不存在。" }));
                return;
            }
            var projAbs = Path.GetFullPath(Path.Combine(Path.Combine(Application.dataPath, ".."), projectRel));
            if (!projAbs.StartsWith(w5AudioRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(projAbs))
            {
                WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "音频文件不存在。" }));
                return;
            }
            ServeAudioFile(request, response, projAbs);
            return;
        }

        var audioRoot = Path.GetFullPath(Path.Combine(LayoutEditorPaths.ExportsRoot, "audio"));
        var absPath = Path.GetFullPath(Path.Combine(audioRoot, rel));

        if (!absPath.StartsWith(audioRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(absPath))
        {
            WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "音频文件不存在。" }));
            return;
        }

        ServeAudioFile(request, response, absPath);
    }

    /// <summary>自定义 BGM 试听流：读取 Assets/LevelSets/&lt;set&gt;/data/bgm/&lt;file&gt;。
    ///  set/file 均做路径穿越防护（GetFullPath 必须仍落在 bgm 目录内）。</summary>
    private static void ServeCustomMusicStream(HttpListenerRequest request, HttpListenerResponse response)
    {
        var setName = request.QueryString["set"] ?? "";
        var file = request.QueryString["file"] ?? "";
        if (string.IsNullOrEmpty(setName) || string.IsNullOrEmpty(file))
        {
            WriteJson(response, 400, LayoutEditorJson.ToJson(new ApiErrorDto { error = "缺少参数 set / file。" }));
            return;
        }

        var absPath = LayoutEditorLevelAdminApi.CustomMusicAbsPath(setName, file);
        var bgmRoot = Path.GetFullPath(Path.GetDirectoryName(absPath));
        if (!Directory.Exists(bgmRoot))
        {
            WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "该关卡集尚无自定义 BGM 目录。" }));
            return;
        }
        absPath = Path.GetFullPath(absPath);
        if (!absPath.StartsWith(bgmRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(absPath))
        {
            WriteJson(response, 404, LayoutEditorJson.ToJson(new ApiErrorDto { error = "音频文件不存在。" }));
            return;
        }

        ServeAudioFile(request, response, absPath);
    }

    /// <summary>音频文件直出（含 Range 分支），两个试听端点共用。</summary>
    private static void ServeAudioFile(HttpListenerRequest request, HttpListenerResponse response, string absPath)
    {
        // 以下直接写流（Range 分支/普通分支），不再走 WriteText。
        _responseSent = true;
        var ext = Path.GetExtension(absPath).ToLowerInvariant();
        if (ext == ".wav")
            response.ContentType = "audio/wav";
        else if (ext == ".mp3")
            response.ContentType = "audio/mpeg";
        else if (ext == ".ogg")
            response.ContentType = "audio/ogg";
        else
            response.ContentType = "application/octet-stream";

        response.Headers.Add("Accept-Ranges", "bytes");

        var fileInfo = new FileInfo(absPath);
        long total = fileInfo.Length;

        var rangeHeader = request.Headers["Range"];
        if (!string.IsNullOrEmpty(rangeHeader) && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            var range = rangeHeader.Substring("bytes=".Length).Split('-');
            long start = 0;
            long end = total - 1;
            if (!string.IsNullOrEmpty(range[0]))
                long.TryParse(range[0], out start);
            if (range.Length > 1 && !string.IsNullOrEmpty(range[1]))
                long.TryParse(range[1], out end);

            if (start < 0) start = 0;
            if (end >= total) end = total - 1;
            if (start > end)
            {
                response.StatusCode = 416;
                response.Headers.Add("Content-Range", "bytes */" + total);
                response.OutputStream.Close();
                return;
            }

            long length = end - start + 1;
            response.StatusCode = 206;
            response.Headers.Add("Content-Range", "bytes " + start + "-" + end + "/" + total);
            response.ContentLength64 = length;

            using (var fs = File.OpenRead(absPath))
            {
                fs.Seek(start, SeekOrigin.Begin);
                var buf = new byte[Math.Min(length, 65536)];
                long remaining = length;
                while (remaining > 0)
                {
                    int read = fs.Read(buf, 0, (int)Math.Min(remaining, buf.Length));
                    if (read == 0) break;
                    response.OutputStream.Write(buf, 0, read);
                    remaining -= read;
                }
            }
        }
        else
        {
            response.StatusCode = 200;
            response.ContentLength64 = total;
            var bytes = File.ReadAllBytes(absPath);
            response.OutputStream.Write(bytes, 0, bytes.Length);
        }

        response.OutputStream.Close();
    }

    /// <summary>读取原始字节请求体（自定义 BGM 上传等）。超过 maxBytes 返回 null（413）。</summary>
    private static byte[] ReadBodyBytes(HttpListenerRequest request, long maxBytes)
    {
        if (!request.HasEntityBody)
            return new byte[0];
        using (var ms = new MemoryStream())
        {
            var buf = new byte[65536];
            int read;
            while ((read = request.InputStream.Read(buf, 0, buf.Length)) > 0)
            {
                if (ms.Length + read > maxBytes)
                    return null;
                ms.Write(buf, 0, read);
            }
            return ms.ToArray();
        }
    }

    // ---------- Internal DTOs for icon status JSON parsing (not shared!) ----------

    [Serializable]
    private class IconRecipeEntry
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public bool icon;
        public string group;
        public string type;
        public bool intermediate;
    }

    [Serializable]
    private class IconRecipeCatalog
    {
        public IconRecipeEntry[] recipes;
    }

    [Serializable]
    private class IconIngredientEntry
    {
        public string id;
        public string nameZh;
        public string nameEn;
        public bool icon;
        public string group;
    }

    [Serializable]
    private class IconIngredientCatalog
    {
        public IconIngredientEntry[] ingredients;
    }

    private static void ServeIconsStatus(HttpListenerResponse response)
    {
        var result = new IconStatusListDto();
        var webRoot = LayoutEditorPaths.WebDistRoot;

        // recipes.json 已切分为 recipes/<group>.json 分组文件，此处聚合统计图标覆盖。
        var recipesDir = Path.Combine(webRoot, "recipes");
        var allRecipes = new List<IconRecipeEntry>();
        if (Directory.Exists(recipesDir))
        {
            try
            {
                foreach (var file in Directory.GetFiles(recipesDir, "*.json"))
                {
                    var json = File.ReadAllText(file);
                    var catalog = JsonUtility.FromJson<IconRecipeCatalog>(json);
                    if (catalog != null && catalog.recipes != null)
                        allRecipes.AddRange(catalog.recipes);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Failed to read recipes/*.json for icon status: " + ex.Message);
            }
        }
        if (allRecipes.Count > 0)
        {
            var missing = new List<IconStatusItemDto>();
            int withIcon = 0;
            foreach (var r in allRecipes)
            {
                if (r.icon) withIcon++;
                else if (!r.intermediate)
                {
                    missing.Add(new IconStatusItemDto
                    {
                        id = r.id,
                        nameZh = r.nameZh,
                        nameEn = r.nameEn,
                        hasIcon = false,
                        group = r.group,
                        type = r.type
                    });
                }
            }
            result.totalRecipes = allRecipes.Count;
            result.recipesWithIcon = withIcon;
            result.missingRecipes = missing.ToArray();
        }

        var ingredientsPath = Path.Combine(webRoot, "ingredients.json");
        if (File.Exists(ingredientsPath))
        {
            try
            {
                var json = File.ReadAllText(ingredientsPath);
                var catalog = JsonUtility.FromJson<IconIngredientCatalog>(json);
                if (catalog != null && catalog.ingredients != null)
                {
                    var missing = new List<IconStatusItemDto>();
                    int withIcon = 0;
                    foreach (var ing in catalog.ingredients)
                    {
                        if (ing.icon) withIcon++;
                        else
                        {
                            missing.Add(new IconStatusItemDto
                            {
                                id = ing.id,
                                nameZh = ing.nameZh,
                                nameEn = ing.nameEn,
                                hasIcon = false,
                                group = "",
                                type = ing.group ?? ""
                            });
                        }
                    }
                    result.totalIngredients = catalog.ingredients.Length;
                    result.ingredientsWithIcon = withIcon;
                    result.missingIngredients = missing.ToArray();
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Failed to read ingredients.json for icon status: " + ex.Message);
            }
        }

        WriteJson(response, 200, LayoutEditorJson.ToJson(result));
    }
}
