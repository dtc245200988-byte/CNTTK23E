# Báo cáo Bài 8 – Phát triển ứng dụng phân tán

- **Họ và tên:** Lường Thị Giang
- **MSSV:** `dtc245200988`
- **Lớp:** `CNTT K23E`

---

## 1. Tổng hợp ảnh minh chứng

### Phần OpsDemo & EduSubmit
- `anh/B1.png` – Chạy 2 terminal `dotnet run` + ca 4
- `anh/B2.png` – `docker compose ps` + ca 3
- `anh/B3.png` – Ca 6 + `docker compose logs -f webapi`
- `anh/B4.png` – `docker compose ps` (EduSubmit)
- `anh/B5.png` – `docker compose run --rm realtime-client` + tab Connections
- `anh/B6.png` – Ca 5

### Phần phá thử (PT1 – PT4)
- `anh/PT1a.png`, `anh/PT1b.png` – Kiểm thử lũy đẳng với `Idempotency-Key`
- `anh/PT2a.png`, `anh/PT2b.png` – Dừng và bật lại `grading-worker`
- `anh/PT3a.png`, `anh/PT3b.png` – Dừng và bật lại `rabbitmq`
- `anh/PT4.png` – Đặt `RabbitMq__HostName: localhost` cho `grading-worker`

---

## 2. Kết quả & Giải thích các ca phá thử (PT1 – PT4)

### PT1 – OpsDemo: Kiểm thử lũy đẳng (`Idempotency-Key`)
- **Kết quả thực tế:** Khi gửi lặp lại nhiều yêu cầu `POST` có cùng `Idempotency-Key`, hệ thống nhận diện khóa trùng và không tạo bản ghi mới trùng lặp; khi dùng khóa khác thì xử lý như yêu cầu mới.
- **Giải thích:** Cơ chế lũy đẳng (idempotency) đảm bảo dù client có gửi lại request do lỗi mạng hay timeout, trạng thái hệ thống phía server vẫn chỉ thay đổi đúng một lần, tránh sinh dữ liệu rác.

### PT2 – EduSubmit: Dừng `grading-worker`
- **Quan sát thực tế (`PT2a.png`):**
  - Sau khi `docker compose stop grading-worker`, chạy `realtime-client` (với `--no-deps`) nộp bài **`98803`**, sau 15 giây báo **`Qua thoi gian cho thong bao SubmissionGraded.`**.
  - Nộp thêm 2 bài bằng ca 4 (trong đó có bài **`98805`**), `Submission.Api` vẫn trả về **`202 Accepted`**, `"status": "Processing"`.
  - Trên RabbitMQ (tab **Queues**, hàng đợi `edusubmit.grading.jobs`): `durable: true`, `Consumers: 0`, `Ready: 3`, `Total: 3`, `Persistent: 3`.
- **Quan sát sau khi bật lại (`PT2b.png`):**
  - Chạy `docker compose start grading-worker`, worker tự động kéo các bài đang chờ ra chấm lần lượt:
    - `[03:53:36] Da cham submission 98803: score=8. Da phat event submission.graded.`
    - `[03:53:38] Da cham submission 98804: score=8. Da phat event submission.graded.`
    - `[03:53:40] Da cham submission 98805: score=8. Da phat event submission.graded.`
- **Giải thích:** Nhờ kiến trúc giao tiếp bất đồng bộ qua hàng đợi bền (`durable: true`, message `Persistent`), khi worker sập thì API nhận bài vẫn hoạt động bình thường và bài nộp của sinh viên không bị mất mà nằm chờ an toàn cho đến khi worker sống lại.

### PT3 – EduSubmit: Dừng `rabbitmq`
- **Quan sát thực tế (`PT3a.png`):**
  - Sau khi `docker compose stop rabbitmq`, `docker compose ps` chỉ còn 3 container chạy (`grading-worker`, `notification-api`, `submission-api`) — trong đó 2 API vẫn báo **`(healthy)`**.
  - Gửi **ca 1** (`GET /health` của `Submission.Api`) vẫn trả về **`HTTP/1.1 200 OK`**, **`Healthy`**.
  - Gửi **ca 9** (nộp bài lúc RabbitMQ tắt) trả về lỗi **`HTTP/1.1 500 Internal Server Error`**.
- **Quan sát sau khi bật lại (`PT3b.png`):**
  - Sau khi `docker compose start rabbitmq` và chờ khởi động xong, chạy `docker compose run --rm realtime-client` nộp bài mới **`98809`** lúc `[03:56:48]`, chỉ 2 giây sau (`[03:56:50]`) SignalR đã nhận kết quả: **`submission 98809 da cham xong, score=8`**.
- **Giải thích:**
  - **Phụ thuộc chung:** RabbitMQ là điểm phụ thuộc chung (message broker) của toàn bộ hệ thống. Khi nó dừng, luồng giao tiếp nộp bài – chấm bài – thông báo bị đứt gãy.
  - **`/health` hỏi gì và không hỏi gì:** Endpoint `/health` của API chỉ kiểm tra tiến trình web API còn sống để phản hồi HTTP chứ **không** kiểm tra kết nối tới RabbitMQ. Vì vậy `GET /health` vẫn báo `200 Healthy` dù RabbitMQ đã chết.
  - **Tự kết nối lại:** Khi bật lại RabbitMQ, các dịch vụ đều tự động kết nối lại mà không cần khởi động lại thủ công.
  - **Bài nộp lúc RabbitMQ tắt:** Không được đẩy vào hàng đợi và bị lỗi ngay (`500 Internal Server Error`).

### PT4 – EduSubmit: Đặt `RabbitMq__HostName: localhost` cho `grading-worker`
- **Quan sát thực tế (`PT4.png`):**
  - Khi sửa `RabbitMq__HostName: rabbitmq` thành `localhost` trong khối `grading-worker` của `compose.yaml` rồi chạy `docker compose up -d`, `docker compose ps -a` cho thấy `edusubmit-dtc245200988-grading-worker-1` đã thoát với mã lỗi **`Exited (139)`**.
  - Log `grading-worker` báo lỗi: **`BrokerUnreachableException`** → **`Connection failed, host 127.0.0.1:5672`** → **`Connection refused`**.
- **Giải thích:**
  - **`localhost` trong container:** Bên trong một container Docker, `localhost` (`127.0.0.1`) luôn trỏ về **chính container đó** (`grading-worker`), không phải máy thật và cũng không phải container `rabbitmq`. Vì trong container `grading-worker` không có RabbitMQ chạy ở cổng `5672`, kết nối bị từ chối.
  - **Vì sao Bài 7 dùng `localhost` vẫn chạy:** Ở Bài 7, các tiến trình chạy trực tiếp trên máy thật (host) và RabbitMQ được publish cổng `5672` ra máy thật, nên chúng cùng chung mạng loopback `localhost`.
  - **Vai trò của tên service:** Trong Docker Compose, các container cùng mạng nội bộ tìm thấy nhau thông qua DNS nội bộ bằng **tên service** (`rabbitmq`), không dùng `localhost`.
