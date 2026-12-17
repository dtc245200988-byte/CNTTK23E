# Bài 6: Xử lý bất đồng bộ với hàng đợi RabbitMQ và Worker Service

- **Họ và tên:** Lường Thị Giang
- **MSSV:** dtc245200988
- **Môn học:** Phát triển ứng dụng phân tán — ICTU
- **Thư mục bài nộp:** `Bai6/` (`TaskQueueDemo/`, `AsyncQueueSubmissionSystem/` kèm `requests.http`, `README.md`, thư mục ảnh)

## 1. Vì sao `POST /api/submissions` trả về `202 Accepted` thay vì `200 OK`?

Trong xử lý đồng bộ (như Bài 5 gọi gRPC trực tiếp), request nộp bài phải giữ kết nối HTTP chờ đến khi chấm xong mới trả kết quả (`200 OK`). Cách này lộ rõ 3 hạn chế:

1. **Liên kết chặt về thời gian:** Dịch vụ chấm tắt đúng lúc nộp thì request lỗi ngay.
2. **Không chịu được tải đột biến:** Khi nhiều sinh viên nộp dồn trước hạn chót, việc chấm chạy trực tiếp dễ làm quá tải hoặc nghẽn hệ thống.
3. **Việc dài làm nghẽn luồng chính:** Chấm bài mất vài giây đến vài phút giữ kết nối mở lâu, dễ timeout hoặc rớt kết nối giữa chừng.

Ở **Bài 6**, `Submission.Api` chỉ làm đúng 3 việc rồi phản hồi ngay:

- Cấp mã `submissionId` và đặt trạng thái ban đầu là `"Processing"`.
- Đóng gói `GradingJobMessage` (JSON) và gửi vào hàng đợi bền vững `edusubmit.grading.jobs` trên RabbitMQ.
- Trả về **`202 Accepted`** kèm `submissionId`, `"Processing"` và `statusUrl` (`/api/submissions/{id}`) chỉ sau khoảng $\approx 10\text{ ms}$.

Mã `202 Accepted` có nghĩa là **hệ thống đã tiếp nhận yêu cầu và đưa vào xử lý nền**, chưa có điểm ngay; client dùng `statusUrl` để hỏi lại trạng thái sau.

## 2. Luồng xử lý 5 bước của hệ thống (`AsyncQueueSubmissionSystem`)

```
[1. Client POST] ──► [2. Submission.Api] ──► [3. RabbitMQ Queue] ──► [4. Grading.Worker] ──► [5. Client GET statusUrl]
```

1. **Client gửi bài (`POST /api/submissions`):** Gửi `SubmitAssignmentRequest` (`assignmentId`, `studentId`, `answerText`, `priority`) tới `Submission.Api`.
2. **API tiếp nhận & trả `202`:** `Submission.Api` tạo `submissionId` (trạng thái `"Processing"`), tạo `GradingJobMessage` và trả ngay `202 Accepted` + `statusUrl`.
3. **Đẩy thông điệp vào hàng đợi:** `RabbitMqPublisher` khai báo queue `edusubmit.grading.jobs` (`durable: true`) và publish payload JSON (`Persistent = true`) qua default exchange với `routingKey = "edusubmit.grading.jobs"`.
4. **Worker chấm bài nền (`Grading.Worker`):** Lắng nghe queue với `autoAck: false`, đọc message, giả lập chấm bài ($\approx 2\text{ s}$), in log `"Da cham submission..."` rồi mới gọi `BasicAckAsync` để broker xóa thông điệp.
5. **Client hỏi lại trạng thái (`GET /api/submissions/{id}`):** Kiểm tra trạng thái hiện tại qua `statusUrl` (trả `200 OK` nếu tồn tại, `404 Not Found` nếu không tồn tại).

## 3. Lệnh chạy hệ thống

### Bước 0: Khởi chạy RabbitMQ bằng Docker

```
docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

Trang quản trị RabbitMQ: `http://localhost:15672` (tài khoản mặc định `guest` / `guest`).

### Chạy `TaskQueueDemo` (PI 6.2 — gửi và nhận thông điệp cơ bản)

```
cd TaskQueueDemo
dotnet build TaskQueueDemo.slnx
dotnet run --project src/MessageSender
dotnet run --project src/TaskProcessor
```

### Chạy `AsyncQueueSubmissionSystem` (PI 6.3 — đủ các thành phần)

Mở các terminal trong thư mục `AsyncQueueSubmissionSystem`:

- **Build solution:**
  ```
  dotnet build AsyncQueueSubmissionSystem.slnx
  ```
- **Terminal chạy `Submission.Api`:**
  ```
  dotnet run --project src/Submission.Api
  ```
  _(Kiểm tra log cổng thực tế khi chạy, ví dụ `http://localhost:5000` hoặc cổng cấu hình, và đồng bộ biến `@baseUrl` trong `requests.http`)._
- **Terminal chạy `Grading.Worker`:**
  ```
  dotnet run --project src/Grading.Worker
  ```

## 4. Ý nghĩa trạng thái `Ready` và `Unacked` trên RabbitMQ

Trên tab **Queues** của RabbitMQ Management (`http://localhost:15672`):

- **`Ready`:** Số thông điệp đang nằm trong hàng đợi, chờ được giao cho consumer (khi tắt worker và gửi bài, `Ready` tăng lên; thông điệp vẫn nằm an toàn nhờ queue `durable: true` và message `Persistent = true`).
- **`Unacked`:** Số thông điệp broker đã giao (`deliver`) cho consumer nhưng **chưa nhận `ACK`** (đang được worker xử lý).
  - Nếu worker xử lý xong và gọi `BasicAckAsync`: broker xóa thông điệp, `Unacked` giảm.
  - Nếu worker sập/tắt trước khi `ACK`: broker phát hiện kết nối đóng, đưa thông điệp quay lại trạng thái `Ready` để giao lại cho worker khác hoặc worker khi bật lại (**at-least-once delivery**).

## 5. Bài tập cuối chương: BT1

### BT1 — Priority (`1..3`) và kiểm tra lỗi `400`

- Thêm trường `Priority` (mặc định `1`) vào hợp đồng dữ liệu (`SubmitAssignmentRequest` và `GradingJobMessage`).
- Kiểm tra đầu vào tại API:
  - Thiếu/trống `answerText` (hoặc `studentId`) -> trả `400 Bad Request`, không đẩy vào hàng đợi.
  - `priority` nằm ngoài khoảng `1..3` (ví dụ `priority = 9`) -> trả `400 Bad Request`.
  - `priority` hợp lệ (`1..3`, ví dụ `priority = 3`) -> trả `202 Accepted` và worker in thông tin `priority` khi chấm.

## 6. Bảng Phá thử (tối thiểu 4 dòng, 4 cột — có ca thiếu `answerText`)

| Thao tác                                                                 | Dự đoán                                                                       | Kết quả thật                                                                                                                        | Giải thích                                                                                                   |
| :----------------------------------------------------------------------- | :---------------------------------------------------------------------------- | :---------------------------------------------------------------------------------------------------------------------------------- | :----------------------------------------------------------------------------------------------------------- |
| `POST /api/submissions` thiếu `answerText` (để trống `""`)               | Bị từ chối `400 Bad Request` hoặc lỗi nếu không validate chặt trước khi xử lý | Trả `400 Bad Request` khi kiểm tra đầu vào ở API (hoặc gây lỗi/kẹt `Unacked` nếu thiếu validation và ném lỗi trước `BasicAckAsync`) | Cần kiểm tra `answerText` ngay tại cửa vào API để từ chối sớm và không đẩy dữ liệu không hợp lệ vào hàng đợi |
| `POST /api/submissions` gửi JSON hỏng cú pháp (`{ "assignmentId": 1...`) | API trả `400 Bad Request`, không vào queue                                    | Trả `400 Bad Request`, thông điệp không được đưa vào hàng đợi                                                                       | Lớp xử lý body/JSON từ chối payload sai định dạng trước khi gọi publisher                                    |
| Tắt `Grading.Worker` rồi gửi bài `POST /api/submissions`                 | API vẫn trả `202 Accepted`, queue tăng `Ready`                                | Trả `202 Accepted` ngay, `Ready` tăng trên RabbitMQ, bật worker lại thì chấm tiếp                                                   | Hàng đợi tách rời thời gian giữa producer và consumer; `durable` + `persistent` giữ việc không mất           |
| Tắt RabbitMQ (broker) rồi gọi `POST /api/submissions`                    | API báo lỗi không kết nối được tới broker                                     | Trả lỗi `500` (`BrokerUnreachableException` / lỗi kết nối RabbitMQ)                                                                 | Producer cần kết nối tới broker AMQP (cổng `5672`) để publish thông điệp                                     |
| Khai báo lại queue cùng tên nhưng khác tham số `durable`                 | Broker báo lỗi xung đột tham số                                               | Lỗi `406 PRECONDITION_FAILED` (`inequivalent arg 'durable'`)                                                                        | Hàng đợi đã tồn tại phải được khai báo với cùng tham số cấu hình                                             |

## 7. Trả lời ba câu hỏi đầu giờ

1. **Chấm một bài mất 2 giây. Cách đồng bộ (gọi và chờ) và cách hàng đợi: máy khách nhận phản hồi sau bao nhiêu mili giây?**

- Cách đồng bộ phải chờ trọn thời gian xử lý (khoảng `2.000+ ms`, ví dụ $\approx 2.018\text{ ms}$). Cách dùng hàng đợi trả về **`202 Accepted` sau khoảng** $\approx 10\text{ ms}$ (sau khi ghi nhận và đẩy job vào queue). Thời gian chấm thực tế của worker vẫn là $2\text{ giây}$ — hàng đợi không làm hàm chấm chạy nhanh hơn mà dời phần chờ ra khỏi kết nối HTTP.

2. **Dịch vụ chấm bài tắt 10 phút đúng lúc nhiều sinh viên nộp bài trước hạn. Bài nộp đi đâu, có mất không?**

- Bài nộp vẫn được API tiếp nhận (`202 Accepted`) và nằm chờ trong hàng đợi RabbitMQ (`Ready` tăng). Với queue `durable: true` và message `Persistent = true`, bài không bị mất; khi worker bật lại sẽ lấy các bài tồn đọng ra chấm tiếp.

3. **Chạy nhiều tiến trình chấm bài cùng lúc và gửi nhiều bài. Mỗi bài được chấm mấy lần, ai chấm bài nào?**

- Mỗi bài được giao cho **đúng một worker** đang rảnh xử lý (competing consumers), các worker chia nhau công việc. Nếu một worker sập trước khi `ACK`, thông điệp quay lại hàng đợi (`Ready`) và được giao lại cho worker khác (cơ chế _at-least-once_).

## 8. Ảnh kết quả minh chứng (thư mục `image/`)

Các ảnh chụp màn hình quá trình thực hành và kiểm thử được lưu trong thư mục `image/`:

- `image/B1- RabbitMQ.png` — Giao diện quản trị RabbitMQ (`localhost:15672`)
- `image/B2 tao solution.png` — Tạo solution và các project thành công
- `image/B3- hop dong dung chung.png` — Định nghĩa hợp đồng dữ liệu dùng chung
- `image/B4-MessageSender gui viec.png` — `MessageSender` gửi thông điệp vào hàng đợi
- `image/B5-Worker Service.png` — Cấu hình / khởi chạy Worker Service
- `image/B6-QueueWorker consumer.png` — Consumer nhận thông điệp trong worker
- `image/B7-worker ack nack.png` — Kiểm thử cơ chế `ACK` / `NACK` của worker
- `image/Bai6 - E1.png` — Kết quả thực hành E1
- `image/Bai6-E2E3.png` — Kết quả thực hành E2 / E3
- `image/Bai6-E4.png` — Kết quả thực hành E4
- `image/Bai6-E5.png` — Kết quả `Grading.Worker` chấm bài nền
- `image/Bai6-E6-BT1 log worker priority 3.png` — Minh chứng BT1 log worker `priority = 3`
