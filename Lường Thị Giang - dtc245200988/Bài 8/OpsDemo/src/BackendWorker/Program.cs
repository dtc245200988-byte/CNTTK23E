// ===== Bài 8 - PI 8.2: BackendWorker - dịch vụ nền xử lý task định kỳ + API nhỏ để WebApi gọi =====
// Mã nguồn 8.9 (structured logging), 8.11 (graceful shutdown) + "công tắc lỗi" để mô phỏng 3 dạng lỗi:
//   fail       : trả 503 mà KHÔNG xử lý          (giống máy chủ quá tải / bỏ sót khi nhận)
//   slow       : chờ lâu rồi mới trả lời         (lỗi thời gian - timing failure)
//   lose-reply : xử lý XONG rồi mới trả 500      (bỏ sót khi gửi - send-omission: việc đã làm, phản hồi mất)
// Chạy thường: dotnet run --project src/BackendWorker  (cổng 5100)
using System.Collections.Concurrent;

if (args.Contains("--health"))   // HEALTHCHECK của Docker (xem WebApi/Program.cs vùng 0)
{
    using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try { return (await probe.GetAsync("http://localhost:8080/health")).IsSuccessStatusCode ? 0 : 1; }
    catch { return 1; }
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<TaskStore>();
builder.Services.AddSingleton<FaultSwitch>();
builder.Services.AddHostedService<DemoWorkerService>();
// Docker gửi SIGTERM rồi chờ 10 s (mặc định của docker stop) trước khi SIGKILL; .NET chờ dịch vụ nền tối đa 30 s.
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(8));

var app = builder.Build();
app.MapHealthChecks("/health");

app.MapGet("/", () => $"BackendWorker (Bai 8) {StudentInfo.Tag} dang chay tren may {Environment.MachineName}.");

// --- Vùng 1: API nghiệp vụ, đi qua "công tắc lỗi" ---
long calls = 0;
app.MapGet("/api/work", async (TaskStore store, FaultSwitch fault, ILogger<Program> log) =>
{
    var n = Interlocked.Increment(ref calls);
    var f = fault.Take();
    log.LogInformation("{Tag} Nhan GET /api/work lan {Calls} (loi gia lap: {Fault})", StudentInfo.Tag, n, f.Mode);
    if (f.Mode == "fail") return Results.StatusCode(503);
    if (f.Mode == "slow") await Task.Delay(f.DelayMs);
    return Results.Ok(new
    {
        student = StudentInfo.Mssv,
        backend = Environment.MachineName,
        processId = Environment.ProcessId,
        calls = n,
        tasksReceived = store.Count,
        tasksProcessed = store.Processed
    });
});

app.MapPost("/api/tasks", async (BackendTask task, HttpRequest req, TaskStore store, FaultSwitch fault, ILogger<Program> log) =>
{
    var key = req.Headers["Idempotency-Key"].ToString();
    var f = fault.Take();
    if (f.Mode == "fail") return Results.StatusCode(503);
    if (f.Mode == "slow") await Task.Delay(f.DelayMs);

    // Lũy đẳng: cùng Idempotency-Key -> trả lại kết quả cũ, KHÔNG tạo task mới
    var (result, replay) = store.Add(task, key);
    log.LogInformation("{Tag} Nhan POST /api/tasks job={JobId} key={Key} -> task #{TaskNo}{Replay}",
        StudentInfo.Tag, task.JobId, string.IsNullOrEmpty(key) ? "(khong co)" : key, result.TaskNo,
        replay ? " (TRUNG KHOA - tra lai ket qua cu)" : "");

    if (f.Mode == "lose-reply")
    {
        log.LogWarning("{Tag} Da xu ly task #{TaskNo} nhung GIA LAP MAT PHAN HOI (tra 500)", StudentInfo.Tag, result.TaskNo);
        return Results.StatusCode(500);
    }
    return replay ? Results.Ok(result) : Results.Created($"/api/tasks/{result.TaskNo}", result);
});

app.MapGet("/api/tasks", (TaskStore store) => Results.Ok(new { student = StudentInfo.Mssv, count = store.Count, tasks = store.All() }));

// --- Vùng 2: bật/tắt lỗi giả lập (chỉ để học) ---
// POST /admin/fault { "mode": "fail" | "slow" | "lose-reply", "count": 2, "delayMs": 3000 }
app.MapPost("/admin/fault", (FaultRequest r, FaultSwitch fault, ILogger<Program> log) =>
{
    fault.Set(r.Mode, r.Count, r.DelayMs);
    log.LogWarning("{Tag} BAT loi gia lap: {Mode} x {Count} lan (delay {DelayMs} ms)", StudentInfo.Tag, r.Mode, r.Count, r.DelayMs);
    return Results.Ok(new { student = StudentInfo.Mssv, fault = r });
});
app.MapDelete("/admin/fault", (FaultSwitch fault) => { fault.Set("none", 0, 0); return Results.NoContent(); });

app.Run();
return 0;

// ===== Mã nguồn 8.9 + 8.11: dịch vụ nền, log có cấu trúc, dừng êm =====
public sealed class DemoWorkerService(TaskStore store, IConfiguration config, ILogger<DemoWorkerService> logger)
    : BackgroundService
{
    private int _taskCount;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var interval = TimeSpan.FromSeconds(config.GetValue("TaskIntervalSeconds", 5));
        // Structured log: {PID}, {Machine} là CẶP KHÓA-GIÁ TRỊ, không phải chuỗi nối
        logger.LogInformation("{Tag} Worker bat dau. PID={PID}, May={Machine}",
            StudentInfo.Tag, Environment.ProcessId, Environment.MachineName);

        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(interval, ct); }
            catch (OperationCanceledException) { break; }

            var done = store.ProcessPending();
            _taskCount += done;
            if (done > 0)
                logger.LogInformation("{Tag} Xu ly {Done} task, tong {TaskCount} luc {Time:HH:mm:ss}",
                    StudentInfo.Tag, done, _taskCount, DateTime.Now);
        }
    }

    // Docker stop -> SIGTERM -> .NET gọi StopAsync: còn kịp làm nốt việc và ghi log trước khi thoát
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        var last = store.ProcessPending();
        _taskCount += last;
        logger.LogInformation("{Tag} Worker dang dung (SIGTERM)... xu ly not {Last} task, da xu ly {TaskCount} task. Tam biet!",
            StudentInfo.Tag, last, _taskCount);
        await base.StopAsync(cancellationToken);
    }
}

public sealed record BackendTask(int JobId, string Title);
public sealed record BackendTaskResult(int TaskNo, int JobId, string Title, string Backend, bool Replay);
public sealed record FaultRequest(string Mode, int Count = 1, int DelayMs = 3000);

public sealed class TaskStore
{
    private readonly ConcurrentDictionary<string, BackendTaskResult> _byKey = new();
    private readonly List<(BackendTaskResult Result, bool Done)> _tasks = [];
    private readonly Lock _lock = new();

    public int Count { get { lock (_lock) return _tasks.Count; } }
    public int Processed { get { lock (_lock) return _tasks.Count(t => t.Done); } }

    public (BackendTaskResult, bool) Add(BackendTask task, string key)
    {
        lock (_lock)
        {
            if (!string.IsNullOrEmpty(key) && _byKey.TryGetValue(key, out var old))
                return (old with { Replay = true }, true);

            var result = new BackendTaskResult(_tasks.Count + 1, task.JobId, task.Title, Environment.MachineName, false);
            _tasks.Add((result, false));
            if (!string.IsNullOrEmpty(key)) _byKey[key] = result;
            return (result, false);
        }
    }

    public int ProcessPending()
    {
        lock (_lock)
        {
            var n = 0;
            for (var i = 0; i < _tasks.Count; i++)
                if (!_tasks[i].Done) { _tasks[i] = (_tasks[i].Result, true); n++; }
            return n;
        }
    }

    public object[] All()
    {
        lock (_lock) return _tasks.Select(t => (object)new { t.Result.TaskNo, t.Result.JobId, t.Result.Title, t.Done }).ToArray();
    }
}

public sealed class FaultSwitch
{
    private readonly Lock _lock = new();
    private string _mode = "none";
    private int _left;
    private int _delayMs;

    public void Set(string mode, int count, int delayMs)
    {
        lock (_lock) { _mode = mode; _left = count; _delayMs = delayMs; }
    }

    // Lấy 1 "lượt lỗi": còn lượt thì trả về mode, hết lượt thì "none"
    public (string Mode, int DelayMs) Take()
    {
        lock (_lock)
        {
            if (_left <= 0 || _mode == "none") return ("none", 0);
            _left--;
            return (_mode, _delayMs);
        }
    }
}