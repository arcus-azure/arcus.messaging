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
            DateTimeOffset initialExpiry = DateTimeOffset.UtcNow;
            DateTimeOffset renewedExpiry = initialExpiry.AddMinutes(1);
            ServiceBusReceivedMessage message = ServiceBusModelFactory.ServiceBusReceivedMessage(
                messageId: $"message-id-{Guid.NewGuid()}",
                lockedUntil: initialExpiry);
            var receiver = new Mock<ServiceBusReceiver>();
            using var cancellation = new CancellationTokenSource();

            // The SDK updates the message's internal setter after a successful renewal.
            receiver.Setup(r => r.RenewMessageLockAsync(message, cancellation.Token))
                    .Callback(() => typeof(ServiceBusReceivedMessage).GetProperty(nameof(ServiceBusReceivedMessage.LockedUntil)).SetValue(message, renewedExpiry))
                    .Returns(Task.CompletedTask);

            ServiceBusMessageContext context = ServiceBusMessageContext.Create(
                $"job-id-{Guid.NewGuid()}",
                ServiceBusEntityType.Queue,
                receiver.Object,
                message);
            var legacyContext = new AzureServiceBusMessageContext(context);
            Assert.Equal(initialExpiry, context.SystemProperties.LockedUntil);

            // Act
            await context.RenewMessageLockAsync(cancellation.Token);

            // Assert
            receiver.Verify(
                r => r.RenewMessageLockAsync(message, cancellation.Token),
                Times.Once);
            Assert.Equal(renewedExpiry, context.SystemProperties.LockedUntil);
            Assert.Equal(renewedExpiry, legacyContext.SystemProperties.LockedUntil);
        }

        [Fact]
        public async Task RenewMessageLockAsync_WithSession_TracksSessionExpiry()
        {
            DateTimeOffset initialExpiry = DateTimeOffset.UtcNow;
            DateTimeOffset expiry = initialExpiry;
            DateTimeOffset renewedExpiry = initialExpiry.AddMinutes(1);
            ServiceBusReceivedMessage message = ServiceBusModelFactory.ServiceBusReceivedMessage(
                messageId: $"message-id-{Guid.NewGuid()}",
                lockedUntil: initialExpiry.AddMinutes(-1));
            var receiver = new Mock<ServiceBusSessionReceiver>();
            using var cancellation = new CancellationTokenSource();
            receiver.SetupGet(r => r.SessionLockedUntil).Returns(() => expiry);
            receiver.Setup(r => r.RenewSessionLockAsync(cancellation.Token))
                    .Callback(() => expiry = renewedExpiry)
                    .Returns(Task.CompletedTask);
            var eventArgs = new ProcessSessionMessageEventArgs(message, receiver.Object, CancellationToken.None);
            ServiceBusMessageContext context = ServiceBusMessageContext.Create("job-id", ServiceBusEntityType.Queue, eventArgs);
            var legacyContext = new AzureServiceBusMessageContext(context);

            Assert.Equal(initialExpiry, context.SystemProperties.LockedUntil);
            await context.RenewMessageLockAsync(cancellation.Token);

            receiver.Verify(r => r.RenewSessionLockAsync(cancellation.Token), Times.Once);
            Assert.Equal(renewedExpiry, context.SystemProperties.LockedUntil);
            Assert.Equal(renewedExpiry, legacyContext.SystemProperties.LockedUntil);

            expiry = renewedExpiry.AddMinutes(1);
            Assert.Equal(expiry, context.SystemProperties.LockedUntil);
            Assert.Equal(expiry, legacyContext.SystemProperties.LockedUntil);
        }

        [Fact]
        public async Task RenewMessageLockAsync_WhenRenewalFails_PropagatesErrorAndKeepsExpiry()
        {
            DateTimeOffset initialExpiry = DateTimeOffset.UtcNow;
            ServiceBusReceivedMessage message = ServiceBusModelFactory.ServiceBusReceivedMessage(
                messageId: "message-id",
                lockedUntil: initialExpiry);
            var receiver = new Mock<ServiceBusReceiver>();
            var expected = new InvalidOperationException("Renewal failed");
            receiver.Setup(r => r.RenewMessageLockAsync(message, CancellationToken.None))
                    .ThrowsAsync(expected);
            ServiceBusMessageContext context = ServiceBusMessageContext.Create("job-id", ServiceBusEntityType.Queue, receiver.Object, message);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => context.RenewMessageLockAsync(CancellationToken.None));

            Assert.Same(expected, exception);
            Assert.Equal(initialExpiry, context.SystemProperties.LockedUntil);
        }

        [Fact]
        public async Task RenewMessageLockAsync_WhenSessionRenewalFails_PropagatesErrorAndKeepsExpiry()
        {
            DateTimeOffset initialExpiry = DateTimeOffset.UtcNow;
            ServiceBusReceivedMessage message = ServiceBusModelFactory.ServiceBusReceivedMessage(messageId: "message-id");
            var receiver = new Mock<ServiceBusSessionReceiver>();
            receiver.SetupGet(r => r.SessionLockedUntil).Returns(initialExpiry);
            var expected = new InvalidOperationException("Session renewal failed");
            receiver.Setup(r => r.RenewSessionLockAsync(CancellationToken.None)).ThrowsAsync(expected);
            var eventArgs = new ProcessSessionMessageEventArgs(message, receiver.Object, CancellationToken.None);
            ServiceBusMessageContext context = ServiceBusMessageContext.Create("job-id", ServiceBusEntityType.Queue, eventArgs);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => context.RenewMessageLockAsync(CancellationToken.None));

            Assert.Same(expected, exception);
            Assert.Equal(initialExpiry, context.SystemProperties.LockedUntil);
        }
    }
}
