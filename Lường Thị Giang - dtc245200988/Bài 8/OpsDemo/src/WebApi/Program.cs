// ===== Bài 8 - WebApi, Bước O5: thêm health check =====
// Chạy: dotnet run --project src/WebApi (cổng 5000). Chạy BackendWorker (cổng 5100) TRƯỚC.
using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Diagnostics.HealthChecks;

// ---- Chế độ "tự khám sức khỏe" cho HEALTHCHECK của Docker (dùng ở Bước O7) ----
// Image aspnet:10.0 KHÔNG có curl. Docker sẽ gọi: dotnet WebApi.dll --health
// -> chương trình tự gọi /health của chính nó rồi thoát với mã 0 (khỏe) hoặc 1 (ốm).
if (args.Contains("--health"))
{
    using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try
    {
        var r = await probe.GetAsync("http://localhost:8080/health");
        return r.IsSuccessStatusCode ? 0 : 1;
    }
    catch
    {
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);

// ---- Cấu hình phân lớp (Mã nguồn 8.2) ----
// Thứ tự nạp sẵn: appsettings.json -> appsettings.{Environment}.json -> biến môi trường -> đối số dòng lệnh.
// Thêm: biến môi trường có tiền tố DEMO_ (DEMO_RunMode=... -> khóa RunMode).
builder.Configuration.AddEnvironmentVariables("DEMO_");
// Nguồn thêm SAU sẽ thắng. Nạp lại đối số dòng lệnh để nó vẫn là nguồn ưu tiên cao nhất.
builder.Configuration.AddCommandLine(args);

var backendUrl = builder.Configuration["BackendUrl"] ?? "http://localhost:5100";
var runMode = builder.Configuration["RunMode"] ?? "(khong co)";

// ---- Health check (Mã nguồn 8.8) ----
// /health       = "tiến trình còn sống không?" (Docker dùng cái này)
// /health/ready = "có làm việc được không?"    (kiểm tra thêm: gọi được Backend)
builder.Services.AddHealthChecks()
    .AddCheck<BackendReachableCheck>("backend", tags: ["ready"]);

// HttpClient đặt tên "Backend": địa chỉ gốc lấy từ cấu hình BackendUrl
builder.Services.AddHttpClient("Backend", client =>
{
    client.BaseAddress = new Uri(backendUrl);
    client.Timeout = TimeSpan.FromSeconds(5); // tạm thời; Bước O9 thay bằng timeout + retry đúng cách
});

// HttpClient riêng cho kiểm tra sức khỏe: hỏi 1 lần, không thử lại
builder.Services.AddHttpClient("BackendNoRetry", c =>
{
    c.BaseAddress = new Uri(backendUrl);
    c.Timeout = TimeSpan.FromSeconds(2);
});

var app = builder.Build();

app.Logger.LogInformation("{Tag} WebApi khoi dong. RunMode={RunMode}, BackendUrl={BackendUrl}, May={Machine}",
    StudentInfo.Tag, runMode, backendUrl, Environment.MachineName);

app.MapHealthChecks("/health", new() { Predicate = _ => false }); // chỉ kiểm tra tiến trình
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") });

app.MapGet("/", () => $"WebApi (Bai 8) {StudentInfo.Tag} dang chay tren may {Environment.MachineName}.");

// Xem cấu hình đang có hiệu lực (để thí nghiệm thứ tự ưu tiên)
app.MapGet("/api/config", () => Results.Ok(new
{
    student = StudentInfo.Mssv,
    runMode,
    backendUrl,
    machine = Environment.MachineName
}));

// GET /api/status: gọi Backend /api/work, đo thời gian
app.MapGet("/api/status", async (IHttpClientFactory factory, CancellationToken ct) =>
{
    var http = factory.CreateClient("Backend");
    var sw = Stopwatch.StartNew();
    try
    {
        var backend = await http.GetFromJsonAsync<BackendWork>("/api/work", ct);
        return Results.Ok(new { student = StudentInfo.Mssv, webapi = Environment.MachineName, elapsedMs = sw.ElapsedMilliseconds, backend });
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        return Results.Problem(
            title: "Backend khong tra loi",
            detail: $"Sau {sw.ElapsedMilliseconds} ms. Loi: {ex.GetType().Name}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();
return 0;

// Hình dạng dữ liệu Backend trả về (trường nào Backend chưa có thì nhận giá trị mặc định 0)
public sealed record BackendWork(string Student, string Backend, int ProcessId, long Calls, int TasksReceived, int TasksProcessed);

// Kiểm tra "sẵn sàng": gọi /health của Backend 1 lần, không retry
public sealed class BackendReachableCheck(IHttpClientFactory factory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            var r = await factory.CreateClient("BackendNoRetry").GetAsync("/health", ct);
            return r.StatusCode == HttpStatusCode.OK
                ? HealthCheckResult.Healthy("Backend tra loi 200")
                : HealthCheckResult.Unhealthy($"Backend tra {(int)r.StatusCode}");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy($"Khong goi duoc Backend: {ex.GetType().Name}");
        }
    }
}