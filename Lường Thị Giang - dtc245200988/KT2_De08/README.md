# Bài kiểm tra số 2

Giải nén toàn bộ gói rồi mở Test02Starter.slnx. Viết bài trong ba project Client, Server và Worker theo mã đề được giao. Tự chọn vị trí, tạo hợp đồng .proto và cấu hình sinh mã cho máy khách và máy chủ.

Máy cần có .NET 10 SDK và RabbitMQ trên localhost. Trong thư mục chứa solution, chạy:

    dotnet restore Test02Starter.slnx
    dotnet build Test02Starter.slnx --no-restore

NuGet sử dụng thư mục offline-feed đi kèm. Nộp mã nguồn cả solution theo đề.
