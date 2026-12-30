// ===== Bài 8 - WebApi, Bước O3: gọi BackendWorker qua HTTP =====
// Chạy: dotnet run --project src/WebApi (cổng 5000). Chạy BackendWorker (cổng 5100) TRƯỚC.
using System.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

var backendUrl = builder.Configuration["BackendUrl"] ?? "http://localhost:5100";

// HttpClient đặt tên "Backend": địa chỉ gốc lấy từ cấu hình BackendUrl
builder.Services.AddHttpClient("Backend", client =>
{
    client.BaseAddress = new Uri(backendUrl);
    client.Timeout = TimeSpan.FromSeconds(5); // tạm thời; Bước O9 thay bằng timeout + retry đúng cách
});

var app = builder.Build();

app.MapGet("/", () => $"WebApi (Bai 8) {StudentInfo.Tag} dang chay tren may {Environment.MachineName}.");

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

// Hình dạng dữ liệu Backend trả về (trường nào Backend chưa có thì nhận giá trị mặc định 0)
public sealed record BackendWork(string Student, string Backend, int ProcessId, long Calls, int TasksReceived, int TasksProcessed);