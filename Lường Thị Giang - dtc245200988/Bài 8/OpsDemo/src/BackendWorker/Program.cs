// ===== Bài 8 - BackendWorker, Bước O2: API nhỏ để WebApi gọi =====
// Chạy: dotnet run --project src/BackendWorker (cổng 5100)
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/", () => $"BackendWorker (Bai 8) {StudentInfo.Tag} dang chay tren may {Environment.MachineName}.");

// Đếm số lần được gọi để thấy mỗi yêu cầu (và sau này: mỗi lần THỬ LẠI) đến Backend
long calls = 0;
app.MapGet("/api/work", (ILogger<Program> log) =>
{
    var n = Interlocked.Increment(ref calls);
    log.LogInformation("{Tag} Nhan GET /api/work lan {Calls}", StudentInfo.Tag, n);
    return Results.Ok(new
    {
        student = StudentInfo.Mssv,
        backend = Environment.MachineName,
        processId = Environment.ProcessId,
        calls = n
    });
});

app.Run();