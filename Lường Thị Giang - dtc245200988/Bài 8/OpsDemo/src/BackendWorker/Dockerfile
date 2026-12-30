# ===== Bài 8 - Mã nguồn 8.4 (đã chỉnh): Dockerfile nhiều giai đoạn cho BackendWorker =====
# Build context = thư mục OpsDemo (xem compose.yaml: context: .)

# --- Giai đoạn 1 "build": image SDK (~1,3 GB, có trình biên dịch) ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Chép .csproj (và tệp dùng chung) TRƯỚC rồi restore: sửa code mà không thêm gói thì Docker dùng lại lớp cache này
COPY src/Shared/ Shared/
COPY src/BackendWorker/BackendWorker.csproj BackendWorker/
RUN dotnet restore BackendWorker/BackendWorker.csproj
# Chép phần code còn lại rồi publish
COPY src/BackendWorker/ BackendWorker/
RUN dotnet publish BackendWorker/BackendWorker.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# --- Giai đoạn 2 "chạy": image aspnet (~340 MB, chỉ có runtime) ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Image aspnet đã nghe sẵn cổng 8080. Giáo trình viết ENV ASPNETCORE_URLS=http://+:8080 cũng chạy được
# nhưng log sẽ có cảnh báo "Overriding HTTP_PORTS" - không phải lỗi.
ENV ASPNETCORE_HTTP_PORTS=8080
# Image aspnet không có curl -> chương trình tự khám: "dotnet BackendWorker.dll --health" (xem vùng 0 trong Program.cs)
HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=3 \
  CMD ["dotnet", "BackendWorker.dll", "--health"]
ENTRYPOINT ["dotnet", "BackendWorker.dll"]