# BÁO CÁO THỰC HÀNH BÀI 8: VẬN HÀNH HỆ THỐNG PHÂN TÁN BẰNG DOCKER COMPOSE (OpsDemo và EduSubmit)

- **Họ và tên:** Lường Thị Giang
- **MSSV:** `dtc245200988`
- **Lớp:** `CNTT K23E`
- **Học phần:** Phát triển ứng dụng phân tán (PI 8.2 và PI 8.3)
- **Nội dung thực hành:** Chạy nhiều tiến trình, đóng gói dịch vụ, theo dõi trạng thái và xử lý lỗi khi các dịch vụ giao tiếp với nhau.
- **Hạ tầng:** Docker Desktop, Docker Compose và RabbitMQ (`rabbitmq:3-management`) với hàng đợi công việc `edusubmit.grading.jobs` và Topic Exchange `edusubmit.submission.events`.
- **Công nghệ:** .NET, ASP.NET Core Web API, HttpClient, Polly và SignalR.

---

## Giới thiệu và mục tiêu thực hành

Trong Bài 7, em chạy riêng từng thành phần của EduSubmit để theo dõi quá trình từ lúc sinh viên nộp bài đến khi nhận điểm. Sang Bài 8, em dùng Docker Compose để mô tả cách khởi động các dịch vụ, các cổng kết nối và thứ tự khởi động. Mục tiêu của em là kiểm tra từng dịch vụ có hoạt động đúng hay không và xác định điều gì xảy ra với một yêu cầu khi một phần của hệ thống gặp lỗi.

Em bắt đầu với **OpsDemo**. WebApi nhận yêu cầu từ máy khách rồi gọi BackendWorker qua HTTP. Em chạy hai dịch vụ trực tiếp trên Windows, sau đó chuyển sang hai container để so sánh địa chỉ kết nối. Khi giả lập lỗi HTTP 503, phản hồi chậm và mất phản hồi sau khi tạo task, em dùng log để theo dõi số lần thử lại và kiểm tra vai trò của `Idempotency-Key` trong việc ngăn tạo task trùng.

Với **EduSubmit**, Submission.Api tiếp nhận bài và đưa công việc vào hàng đợi RabbitMQ. Grading.Worker chấm bài rồi phát sự kiện `submission.graded`. Notification.Api nhận sự kiện và gửi điểm qua SignalR đến nhóm đang theo dõi bài nộp. Em lần lượt dừng worker, dừng RabbitMQ và đổi sai địa chỉ kết nối để kiểm tra bài nào còn trong hàng đợi, khi nào máy khách hết thời gian chờ và cách khôi phục hệ thống.

[18 ca kiểm thử OpsDemo](OpsDemo/requests.http) · [9 ca kiểm thử EduSubmit](EduSubmitCompose/requests.http) · [Thư mục ảnh minh chứng](anh/)

## 1. Môi trường và lệnh chạy

| Thành phần     | Cấu hình trên máy thực hành                                                                                     |
| :------------- | :-------------------------------------------------------------------------------------------------------------- |
| Máy và công cụ | Windows, PowerShell, VS Code, REST Client                                                                       |
| Docker         | Docker Desktop, Docker Compose                                                                                  |
| RabbitMQ       | `rabbitmq:3-management`, node `rabbit@rmq-dtc245200988`                                                         |
| Định danh      | Hai tệp `.env` và hai lớp `StudentInfo` dùng cùng mã `dtc245200988`. Mã đầu tiên của mỗi hệ thống là **98801**. |

Các lệnh dưới đây chạy trong PowerShell. Mở VS Code tại thư mục `Bài 8`. Trong mỗi tệp `requests.http`, nhấn **Send Request** phía trên ca cần gửi.

### 1.1. OpsDemo chạy trực tiếp

Mở hai terminal tại `Bài 8`. Chạy BackendWorker ở terminal thứ nhất:

```powershell
dotnet run --project .\OpsDemo\src\BackendWorker
```

Chạy WebApi ở terminal thứ hai:

```powershell
dotnet run --project .\OpsDemo\src\WebApi
```

Gửi ca 4 trong [OpsDemo/requests.http](OpsDemo/requests.http). WebApi ở cổng 5000 gọi BackendWorker ở cổng 5100. Sau khi kiểm tra, nhấn `Ctrl+C` ở cả hai terminal để giải phóng cổng trước khi chạy Compose.

### 1.2. OpsDemo chạy bằng Docker Compose

```powershell
cd .\OpsDemo
docker compose up -d --build
docker compose ps
docker compose logs -f webapi
```

Gửi ca 3 để đọc cấu hình. Gửi ca 5 một lần rồi gửi ca 6 để quan sát hai lần thử lại. Nhấn `Ctrl+C` để dừng theo dõi log. Thực hiện PT1 ở mục 3 trước khi chuyển sang EduSubmit. Chạy lệnh sau tại thư mục `OpsDemo`:

```powershell
docker compose down
cd ..\EduSubmitCompose
```

### 1.3. EduSubmit chạy bằng Docker Compose

```powershell
docker compose --profile client build
docker compose up -d
docker compose ps
docker compose run --rm realtime-client
```

Máy khách thuộc profile `client`, chỉ chạy khi gọi riêng. Khi hệ thống sẵn sàng, RabbitMQ và hai API có trạng thái `healthy`. `grading-worker` hiện `Up` vì không khai báo health check HTTP.

| Dịch vụ                 | Địa chỉ trên máy thực hành | Địa chỉ trong mạng Compose     |
| :---------------------- | :------------------------- | :----------------------------- |
| Submission.Api          | http://localhost:5200      | `http://submission-api:8080`   |
| Notification.Api        | http://localhost:5300      | `http://notification-api:8080` |
| RabbitMQ                | `localhost:5672`           | `rabbitmq:5672`                |
| Trang quản trị RabbitMQ | http://localhost:15672     | `rabbitmq:15672`               |

Trong [EduSubmitCompose/requests.http](EduSubmitCompose/requests.http), gửi ca 1–3 để kiểm tra hai API. Gửi ca 4 để nộp bài, lấy `submissionId` trả về rồi cập nhật `@id`. Đợi khoảng 2–3 giây rồi gửi ca 5 để xem điểm. Ca 6 đọc trạng thái tại Submission.Api, ca 7–8 kiểm tra mã không tồn tại và JSON sai. Dành ca 9 cho PT3.

## 2. Kết quả thực hành và ảnh minh chứng

| Ảnh              | Thao tác                                         | Kết quả quan sát trên máy                                                                                                        |
| :--------------- | :----------------------------------------------- | :------------------------------------------------------------------------------------------------------------------------------- |
| [b1](anh/b1.png) | Chạy hai tiến trình, gửi `GET /api/status`       | HTTP 200. BackendWorker nhận lần gọi đầu tiên từ WebApi.                                                                         |
| [b2](anh/b2.png) | Chạy OpsDemo bằng Compose, gửi `GET /api/config` | Hai container đều `healthy`. WebApi gọi `backendworker` qua mạng nội bộ Docker Compose.                                          |
| [b3](anh/b3.png) | Giả lập hai lần HTTP 503 rồi gọi lại API         | WebApi tự động retry hai lần trước khi nhận HTTP 200.                                                                            |
| [b4](anh/b4.png) | Kiểm tra `docker compose ps` (EduSubmit)         | 4 container đang chạy (`rabbitmq`, `submission-api`, `notification-api` trạng thái `healthy`; `grading-worker` trạng thái `Up`). |
| [b5](anh/b5.png) | Nộp bài qua máy khách, kiểm tra Connections      | Bài nộp chuyển từ `Processing` sang nhận điểm 8 qua SignalR. RabbitMQ hiện kết nối của `Grading.Worker` và `Notification.Api`.   |
| [b6](anh/b6.png) | Gửi ca 4 rồi tra thông báo bằng ca 5             | Ca 4 trả HTTP 202 `Processing`. Ca 5 trả HTTP 200 với `studentId=dtc245200988`, `score=8` và `status=Graded`.                    |

### Ảnh b1–b3 · OpsDemo

![b1 – Hai tiến trình và phản hồi HTTP 200 của ca 4](anh/b1.png)

![b2 – Hai container healthy và cấu hình gọi backendworker qua mạng Compose](anh/b2.png)

![b3 – Hai lần thử lại sau lỗi 503](anh/b3.png)

### Ảnh b4–b6 · EduSubmit

![b4 – Bốn container EduSubmit và các cổng công bố](anh/b4.png)

![b5 – Máy khách nhận điểm và kết nối RabbitMQ](anh/b5.png)

![b6 – Thông báo Graded](anh/b6.png)

## 3. Bảng phá thử PT1–PT4

| Ca   | Thao tác                                                        | Dự đoán                                                                  | Kết quả thực tế                                                                                                                                                                                                                                    | Giải thích                                                                                                                         | Ảnh                                         |
| :--- | :-------------------------------------------------------------- | :----------------------------------------------------------------------- | :------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | :--------------------------------------------------------------------------------------------------------------------------------- | :------------------------------------------ |
| PT1a | Bật mất phản hồi, gửi POST không có khóa                        | Khi WebApi gửi lại, backend có thể tạo thêm task.                        | Gửi lặp không có khóa tạo ra task trùng lặp.                                                                                                                                                                                                       | Backend đã lưu task trước khi trả lỗi giả lập. Lượt gửi lại tạo task mới vì không có khóa nhận diện yêu cầu cũ.                    | [PT1a](anh/PT1a.png)                        |
| PT1b | Bật lại lỗi, gửi POST có khóa `Idempotency-Key`                 | Hai lượt gửi cùng khóa chỉ tạo một task.                                 | Chỉ tạo duy nhất một task, các lần gửi sau trả về kết quả cũ (`replay=true`).                                                                                                                                                                      | Backend tìm thấy khóa đã lưu và trả kết quả cũ thay vì tạo bản ghi mới.                                                            | [PT1b](anh/PT1b.png)                        |
| PT2  | Dừng worker, nộp ba bài, bật lại worker                         | API vẫn nhận bài, điểm đến muộn.                                         | Máy khách nộp bài **98803** chờ quá 15 giây. Nộp thêm bài (đến **98805**) vẫn nhận HTTP 202. RabbitMQ hiện `Consumers: 0`, `Ready: 3`, `Persistent: 3`. Khi worker chạy lại, worker chấm đủ **98803, 98804, 98805** theo thứ tự.                   | Đây là lỗi một phần. Broker vẫn chạy và giữ các job trong hàng đợi bền (`durable: true`). Máy khách hết hạn chờ không làm mất job. | [PT2a](anh/PT2a.png) · [PT2b](anh/PT2b.png) |
| PT3  | Dừng RabbitMQ, gửi ca 9 và kiểm tra ca 1, sau đó bật lại        | Nộp bài thất bại dù API vẫn có thể trả lời health check.                 | POST (ca 9) trả `HTTP/1.1 500 Internal Server Error`, `Content-Length: 0`. Đường dẫn `/health` (ca 1) vẫn trả `200 Healthy`. Hai API và `grading-worker` vẫn chạy. Sau khi bật lại RabbitMQ, bài mới **98809** nhận 8 điểm qua SignalR sau 2 giây. | RabbitMQ là phụ thuộc chung. API còn sống nhưng không gửi được job. Các dịch vụ tự kết nối lại sau khi broker hoạt động.           | [PT3a](anh/PT3a.png) · [PT3b](anh/PT3b.png) |
| PT4  | Đổi `RabbitMq__HostName` của `grading-worker` thành `localhost` | Worker sẽ tìm broker trong chính container của nó và không kết nối được. | Log báo `BrokerUnreachableException` → `Connection failed, host 127.0.0.1:5672` → `Connection refused`. Worker **`Exited (139)`**, 3 container khác vẫn `healthy`.                                                                                 | Đổi lại tên service `rabbitmq` rồi chạy `docker compose up -d` đã khôi phục kết nối.                                               | [PT4](anh/PT4.png)                          |

### PT1 · Thử lại POST khi mất phản hồi

Trong OpsDemo, gửi ca **11 → 12 → 13 → 16** để tắt lỗi cũ, bật `lose-reply` một lần, tạo job không khóa và đọc danh sách task. Tiếp theo, gửi **14 → 15 → 16** với `Idempotency-Key`. Đếm số task theo từng `jobId`.

![PT1a – Kết quả gửi POST không có khóa](anh/PT1a.png)

![PT1b – Kết quả gửi POST có Idempotency-Key](anh/PT1b.png)

### PT2 · Tạm dừng dịch vụ chấm bài

Các lệnh từ PT2 trở đi chạy tại `EduSubmitCompose`.

```powershell
docker compose stop grading-worker
docker compose run --rm --no-deps realtime-client
```

Tùy chọn `--no-deps` ngăn Compose bật lại worker khi chạy máy khách. Sau khi máy khách hết thời gian chờ, em gửi ca 4 thêm hai lần và xem hàng đợi `edusubmit.grading.jobs` trên RabbitMQ (`durable: true`, `Consumers: 0`, `Ready: 3`).

![PT2a – Máy khách hết thời gian chờ và ba job đang đợi](anh/PT2a.png)

```powershell
docker compose start grading-worker
Start-Sleep -Seconds 10
docker compose logs grading-worker
```

| Mã bài | Giờ trong log container | Điểm |
| :----- | :---------------------- | :--- |
| 98803  | 03:53:36                | 8    |
| 98804  | 03:53:38                | 8    |
| 98805  | 03:53:40                | 8    |

![PT2b – Worker xử lý ba bài theo thứ tự, cách nhau hai giây](anh/PT2b.png)

### PT3 · Tạm dừng RabbitMQ

```powershell
docker compose stop rabbitmq
```

Gửi ca 9 trong `requests.http` (trả về `HTTP/1.1 500 Internal Server Error`), sau đó kiểm tra `GET /health` (ca 1 vẫn trả `200 Healthy`) và xem `docker compose ps`.

![PT3a – POST trả 500 trong khi API vẫn báo Healthy](anh/PT3a.png)

Theo mã `Submission.Api`, API cần đẩy job vào RabbitMQ nên khi broker dừng, phản hồi 500 có `Content-Length: 0`. Kết quả sau khi bật lại xác nhận **bài nộp mới** được chấm bình thường.

```powershell
docker compose start rabbitmq
Start-Sleep -Seconds 30
docker compose run --rm realtime-client
```

Máy khách nộp bài **98809** lúc `[03:56:48]` (`status=Processing`) và nhận 8 điểm qua SignalR lúc `[03:56:50]`.

![PT3b – Bài 98809 nhận điểm 8 sau khi RabbitMQ hoạt động trở lại](anh/PT3b.png)

### PT4 · Dùng sai tên máy chủ

Trong [compose.yaml](EduSubmitCompose/compose.yaml), em tạm đổi duy nhất giá trị `RabbitMq__HostName` của `grading-worker` thành `localhost` rồi kiểm tra trạng thái và log.

```powershell
docker compose up -d
Start-Sleep -Seconds 5
docker compose ps -a
docker compose logs grading-worker
```

Container `edusubmit-dtc245200988-grading-worker-1` thoát với mã lỗi **`Exited (139)`**, log báo lỗi `BrokerUnreachableException` (`Connection failed, host 127.0.0.1:5672` → `Connection refused`).

![PT4 – Cấu hình localhost, lỗi kết nối và trạng thái Exited 139](anh/PT4.png)

Sau thử nghiệm, em đã khôi phục `RabbitMq__HostName: rabbitmq`, lưu tệp và chạy lại hệ thống.

```powershell
docker compose up -d
docker compose ps
```

## 4. Trả lời ba câu hỏi

### Câu 1. Image và container khác nhau thế nào?

**Image** là gói chỉ đọc chứa ứng dụng, môi trường chạy và lệnh khởi động. **Container** là một thực thể được tạo từ image, có tên, trạng thái, tiến trình và cấu hình mạng riêng. Từ một image có thể tạo nhiều container.

Trên máy em, image `edusubmit/submission-api:bai8` dùng để tạo container `edusubmit-dtc245200988-submission-api-1`. Tương tự, image `edusubmit/realtime-client:bai8` vẫn còn trong máy sau khi máy khách nhận điểm; tùy chọn `--rm` chỉ xóa container máy khách khi nó kết thúc, nên lần nộp tiếp theo có thể tạo container mới từ cùng image.

### Câu 2. Vì sao phải đặt `RabbitMq__HostName` là `rabbitmq` thay vì `localhost`?

Khi chạy ứng dụng trực tiếp trên Windows (như ở Bài 7), `localhost:5672` trỏ tới cổng mà RabbitMQ công bố trên máy thật. Khi `grading-worker` chạy trong container riêng, `localhost` trỏ về chính container worker đó. Tại đó không có RabbitMQ lắng nghe trên cổng 5672. [Ảnh PT4](anh/PT4.png) cho thấy worker kết nối tới `127.0.0.1:5672`, nhận lỗi `Connection refused` và thoát với mã `139`.

Trong mạng Compose, tên service `rabbitmq` được DNS nội bộ phân giải tới container RabbitMQ. Hai API đọc biến môi trường `RabbitMq__HostName` qua khóa cấu hình `RabbitMq:HostName`. Worker đọc trực tiếp biến môi trường này. Khi cùng dùng giá trị `rabbitmq`, các dịch vụ kết nối được tới `rabbitmq:5672` mà không cần ghi cố định địa chỉ IP.

### Câu 3. Vì sao một job thành hai task ở PT1? `Idempotency-Key` khắc phục thế nào?

PT1 mô phỏng **lỗi bỏ sót khi gửi phản hồi (send-omission)**. Backend đã tạo task nhưng giả lập mất phản hồi thành công bằng cách trả lỗi HTTP 500. WebApi nhận lỗi rồi tự động thử lại yêu cầu POST. Nếu backend không nhận ra đây là yêu cầu cũ, nó sẽ thực hiện công việc thêm lần nữa và tạo ra hai task cho cùng một job.

Khi có `Idempotency-Key`, backend lưu lại khóa của yêu cầu cùng kết quả xử lý. Ở lượt gửi lại cùng khóa, backend tìm thấy khóa đã lưu và trả lại kết quả cũ (`replay=true`) thay vì tạo task mới. Đó là tính **lũy đẳng** của thao tác tạo task theo khóa.

## 5. Dừng hệ thống

Chạy lệnh sau trong thư mục `EduSubmitCompose` để dừng và xóa các container cùng mạng Compose. Các image được giữ lại để dùng cho lần chạy sau.

```powershell
docker compose down
```
