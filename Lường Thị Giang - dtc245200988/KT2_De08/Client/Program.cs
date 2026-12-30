using Grpc.Core;
using Grpc.Net.Client;
using WorkshopMaterials.Contracts;

Console.Write("Nhập mã mặt hàng: ");
string? itemCode = Console.ReadLine();

Console.Write("Nhập số lượng: ");
int.TryParse(Console.ReadLine(), out int quantity);

using var channel = GrpcChannel.ForAddress("http://localhost:5000");
var client = new MaterialService.MaterialServiceClient(channel);

try
{
    var reply = await client.IssueMaterialsAsync(
        new IssueMaterialsRequest
        {
            ItemCode = itemCode ?? "",
            Quantity = quantity
        },
        deadline: DateTime.UtcNow.AddSeconds(3));

    Console.WriteLine($"Cấp vật tư thành công! Mã phiếu: {reply.SlipId}");
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine("Lỗi hết hạn (DeadlineExceeded): Quá 3 giây chưa nhận được phản hồi từ Server.");
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"Lỗi dữ liệu (InvalidArgument): {ex.Status.Detail}");
}
catch (RpcException ex)
{
    Console.WriteLine($"Lỗi gRPC [{ex.StatusCode}]: {ex.Status.Detail}");
}