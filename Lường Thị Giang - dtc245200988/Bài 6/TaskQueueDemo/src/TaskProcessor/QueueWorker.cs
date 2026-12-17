using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

public sealed class QueueWorker(
    IConnection connection,
    IConfiguration configuration,
    ILogger<QueueWorker> logger) : BackgroundService
{
    private readonly string _name = configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
    private readonly ushort _prefetch = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
    private int _done;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: QueueNames.TaskQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        // Đặt NGAY sau QueueDeclare, trước BasicConsume
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: _prefetch, global: false, cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.Span);
            TaskMessage? task;

            try
            {
                task = JsonSerializer.Deserialize<TaskMessage>(json);
            }
            catch
            {
                task = null;
            }

            // Tình huống 3: Thông điệp hỏng (không đọc được JSON) -> bỏ luôn
            if (task is null)
            {
                logger.LogWarning("[{W}] Thong diep hong, tu choi (nack, requeue=false): {Json}", _name, json);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            var isRedelivered = ea.Redelivered ? " (GIAO LAI)" : "";
            logger.LogInformation("[{W}] Nhan {Id}: {Name}{Redeliver} -> dang xu ly {Delay}s...", _name, task.TaskId, task.TaskName, isRedelivered, _delaySeconds);

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_delaySeconds), stoppingToken);

                // Tình huống 2: Giả lập lỗi tạm thời ở lần đầu (chứa "tam-thoi" và chưa giao lại)
                if (task.TaskName.Contains("tam-thoi", StringComparison.OrdinalIgnoreCase) && !ea.Redelivered)
                {
                    logger.LogWarning("[{W}] {Id} loi tam thoi -> nack, requeue=true (tra lai hang doi)", _name, task.TaskId);
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                    return;
                }

                // Tình huống 1: Xử lý xong -> ack
                _done++;
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
                logger.LogInformation("[{W}] Xong {Id} -> ack. Tong da xu ly: {Done}", _name, task.TaskId, _done);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "[{W}] {Id} loi tam thoi -> nack, requeue=true", _name, task.TaskId);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            }
        };

        await channel.BasicConsumeAsync(
            queue: QueueNames.TaskQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("[{W}] Dang lang nghe hang doi '{Queue}' (prefetch={Prefetch})...", _name, QueueNames.TaskQueue, _prefetch);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}