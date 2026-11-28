using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace SpacePulse.BuildingBlocks.Events;

/// <summary>
/// Publishes in-process integration events (design §1.2, ARCH-DEC-ITER02-2). Call only <b>after commit</b> and only from
/// the writer whose state transition won. Delivery is at-most-once; correctness never depends on it (D7).
/// </summary>
public interface IIntegrationEventPublisher
{
    Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : class;
}

/// <summary>Handler of one integration event type. Handlers must be idempotent.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Name fixed by design §1.2 (ARCH-DEC-ITER02-2); not a .NET event delegate.")]
public interface IIntegrationEventHandler<in TEvent>
    where TEvent : class
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}

/// <summary>
/// Singleton publisher: one DI scope per publish, all handlers resolved and awaited <b>sequentially</b>; each handler
/// failure is logged (event type + exception type only, no payload) and never rethrown.
/// </summary>
public sealed partial class InProcessIntegrationEventPublisher(
    IServiceScopeFactory scopeFactory,
    ILogger<InProcessIntegrationEventPublisher> logger) : IIntegrationEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : class
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await using var scope = scopeFactory.CreateAsyncScope();
        foreach (var handler in scope.ServiceProvider.GetServices<IIntegrationEventHandler<TEvent>>())
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return; // shutdown: remaining handlers are skipped (at-most-once)
            }

            try
            {
                await handler.HandleAsync(integrationEvent, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                LogHandlerFailed(logger, typeof(TEvent).Name, handler.GetType().Name, ex.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Integration event handler failed: event={EventType} handler={HandlerType} error={ErrorType}")]
    private static partial void LogHandlerFailed(ILogger logger, string eventType, string handlerType, string errorType);
}

public static class IntegrationEventsServiceCollectionExtensions
{
    /// <summary>Registers the in-process publisher once (idempotent; every module that publishes may call it).</summary>
    public static IServiceCollection AddIntegrationEvents(this IServiceCollection services)
    {
        services.TryAddSingleton<IIntegrationEventPublisher, InProcessIntegrationEventPublisher>();
        return services;
    }
}
