using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

const string QueueName = "workshop.materials";

var factory = new ConnectionFactory { HostName = "localhost" };
await using var connection = await factory.CreateConnectionAsync();
await using var channel = await connection.CreateChannelAsync();

await channel.QueueDeclareAsync(
    queue: QueueName,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

Console.WriteLine($"[*] Worker đang lắng nghe trên '{QueueName}'. Nhấn Enter để thoát.");

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (model, ea) =>
{
    string json = Encoding.UTF8.GetString(ea.Body.ToArray());
    try
    {
        var slip = JsonSerializer.Deserialize<MaterialSlip>(json)
            ?? throw new JsonException("Dữ liệu JSON rỗng.");

        Console.WriteLine($"[Đã cấp] Mã phiếu: {slip.SlipId} | Mã mặt hàng: {slip.ItemCode} | Số lượng: {slip.Quantity}");
        await channel.BasicAckAsync(deliveryTag: ea.DeliveryTag, multiple: false);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"[Lỗi JSON] Từ chối thông điệp không hợp lệ: {ex.Message}");
        await channel.BasicRejectAsync(deliveryTag: ea.DeliveryTag, requeue: false);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Lỗi xử lý] Từ chối thông điệp: {ex.Message}");
        await channel.BasicRejectAsync(deliveryTag: ea.DeliveryTag, requeue: false);
    }
};

await channel.BasicConsumeAsync(
    queue: QueueName,
    autoAck: false,
    consumer: consumer);

Console.ReadLine();

record MaterialSlip(string SlipId, string ItemCode, int Quantity);