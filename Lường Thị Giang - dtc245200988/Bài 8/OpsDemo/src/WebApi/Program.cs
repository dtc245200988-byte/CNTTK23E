// ===== Bài 8 - WebApi, Bước O4: Cấu hình phân lớp =====
using System.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

// ---- Cấu hình phân lớp (Mã nguồn 8.2) ----
// Thứ tự nạp sẵn: appsettings.json -> appsettings.{Environment}.json -> biến môi trường -> đối số dòng lệnh.
// Thêm: biến môi trường có tiền tố DEMO_ (DEMO_RunMode=... -> khóa RunMode).
builder.Configuration.AddEnvironmentVariables("DEMO_");
// Nguồn thêm SAU sẽ thắng. Nạp lại đối số dòng lệnh để nó vẫn là nguồn ưu tiên cao nhất.
builder.Configuration.AddCommandLine(args);

var backendUrl = builder.Configuration["BackendUrl"] ?? "http://localhost:5100";
var runMode = builder.Configuration["RunMode"] ?? "(khong co)";

// HttpClient đặt tên "Backend": địa chỉ gốc lấy từ cấu hình BackendUrl
builder.Services.AddHttpClient("Backend", client =>
{
    client.BaseAddress = new Uri(backendUrl);
    client.Timeout = TimeSpan.FromSeconds(5); // tạm thời; Bước O9 thay bằng timeout + retry đúng cách
});

var app = builder.Build();

app.Logger.LogInformation("{Tag} WebApi khoi dong. RunMode={RunMode}, BackendUrl={BackendUrl}, May={Machine}",
    StudentInfo.Tag, runMode, backendUrl, Environment.MachineName);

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

// Hình dạng dữ liệu Backend trả về (trường nào Backend chưa có thì nhận giá trị mặc định 0)
public sealed record BackendWork(string Student, string Backend, int ProcessId, long Calls, int TasksReceived, int TasksProcessed);