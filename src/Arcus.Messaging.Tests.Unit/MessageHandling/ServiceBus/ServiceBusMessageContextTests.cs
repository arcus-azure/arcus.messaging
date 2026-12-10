using System;
using System.Threading;
using System.Threading.Tasks;
using Arcus.Messaging.Abstractions.ServiceBus;
using Arcus.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus;
using Moq;
using Xunit;

namespace Arcus.Messaging.Tests.Unit.MessageHandling.ServiceBus
{
    public class ServiceBusMessageContextTests
    {
        [Fact]
        public async Task RenewMessageLockAsync_WithReceiver_RenewsReceivedMessageLock()
        {
            // Arrange
            ServiceBusReceivedMessage message = ServiceBusModelFactory.ServiceBusReceivedMessage(
                messageId: $"message-id-{Guid.NewGuid()}");
            var receiver = new Mock<ServiceBusReceiver>();
            using var cancellation = new CancellationTokenSource();

            receiver.Setup(r => r.RenewMessageLockAsync(message, cancellation.Token))
                    .Returns(Task.CompletedTask);

            ServiceBusMessageContext context = ServiceBusMessageContext.Create(
                $"job-id-{Guid.NewGuid()}",
                ServiceBusEntityType.Queue,
                receiver.Object,
                message);

            // Act
            await context.RenewMessageLockAsync(cancellation.Token);

            // Assert
            receiver.Verify(
                r => r.RenewMessageLockAsync(message, cancellation.Token),
                Times.Once);
        }
    }
}
