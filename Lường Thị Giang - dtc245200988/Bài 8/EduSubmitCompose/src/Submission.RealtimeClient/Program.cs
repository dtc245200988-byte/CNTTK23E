using System.Net;
using System.Net.Http.Json;
using EduSubmit.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

var submissionApiUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
var notificationApiUrl = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5300";

using var submissionHttp = new HttpClient { BaseAddress = new Uri(submissionApiUrl) };

// Bước 1: mở kết nối SignalR tới Notification.Api (KHÔNG phải tới Submission.Api)
await using var connection = new HubConnectionBuilder()
    .WithUrl($"{notificationApiUrl}/hubs/submissions")
    .WithAutomaticReconnect()
    .Build();

// Bước 2: đăng ký hàm xử lý TRƯỚC khi có thông báo
var gradedNotification = new TaskCompletionSource();
connection.On<SubmissionNotification>("SubmissionGraded", notification =>
{
    Console.WriteLine(
        $"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] SignalR: submission {notification.SubmissionId} da cham xong, score={notification.Score}");
    gradedNotification.TrySetResult();
});

await connection.StartAsync();
Console.WriteLine($"{StudentInfo.Tag} Da ket noi SignalR: {notificationApiUrl}/hubs/submissions");

// Bước 3: nộp bài qua REST -> 202 + mã bài nộp
var request = new SubmitAssignmentRequest(
    AssignmentId: 1,
    StudentId: StudentInfo.Mssv,
    AnswerText: "Pub/sub giup worker phat su kien ma khong can biet dich vu nao se nhan.");

var response = await submissionHttp.PostAsJsonAsync("/api/submissions", request);
if (response.StatusCode != HttpStatusCode.Accepted)
{
    Console.WriteLine($"{StudentInfo.Tag} Nop bai that bai: {(int)response.StatusCode} {response.StatusCode}");
    return;
}

var accepted = await response.Content.ReadFromJsonAsync<SubmissionAcceptedResponse>();
Console.WriteLine($"{StudentInfo.Tag} [{DateTime.Now:HH:mm:ss}] Da nop submission {accepted!.SubmissionId}, status={accepted.Status}");

// Bước 4: vào nhóm theo dõi bài nộp này
await connection.InvokeAsync("WatchSubmission", accepted.SubmissionId);
Console.WriteLine($"{StudentInfo.Tag} Dang theo doi submission:{accepted.SubmissionId}, cho toi da 15 giay...");

// Bước 5: chờ thông báo (hoặc hết giờ)
var finished = await Task.WhenAny(gradedNotification.Task, Task.Delay(TimeSpan.FromSeconds(15)));
if (finished != gradedNotification.Task)
{
    Console.WriteLine($"{StudentInfo.Tag} Qua thoi gian cho thong bao SubmissionGraded.");
}