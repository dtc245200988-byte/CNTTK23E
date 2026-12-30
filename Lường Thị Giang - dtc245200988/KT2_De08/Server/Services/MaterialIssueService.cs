using System.Text;
using System.Text.Json;
using Grpc.Core;
using RabbitMQ.Client;
using WorkshopMaterials.Contracts;

namespace Server.Services;

public class MaterialIssueService : MaterialService.MaterialServiceBase
{
    private const string QueueName = "workshop.materials";

    public override async Task<IssueMaterialsReply> IssueMaterials(IssueMaterialsRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.ItemCode))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Mã mặt hàng không được để trống."));
        }

        if (request.Quantity < 1)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Số lượng phải lớn hơn hoặc bằng 1."));
        }

        string slipId = Guid.NewGuid().ToString("N")[..8].ToUpper();
        var payload = new
        {
            SlipId = slipId,
            ItemCode = request.ItemCode.Trim(),
            Quantity = request.Quantity
        };
        byte[] body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));

        var factory = new ConnectionFactory { HostName = "localhost" };
        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();

        await channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);

        var props = new BasicProperties { Persistent = true };

        await channel.BasicPublishAsync(
            exchange: "",
            routingKey: QueueName,
            mandatory: false,
            basicProperties: props,
            body: body);

        return new IssueMaterialsReply { SlipId = slipId };
    }
}