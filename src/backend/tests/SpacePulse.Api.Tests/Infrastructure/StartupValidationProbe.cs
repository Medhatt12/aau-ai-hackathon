using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SpacePulse.Api.Tests.Infrastructure;

/// <summary>
/// Records the outcome of the host's real <see cref="IStartupValidator"/> (the <c>ValidateOnStart</c> path run by
/// <c>Host.StartAsync</c>) without changing it: the production validator still runs and its exception is rethrown.
/// </summary>
/// <remarks>
/// Needed because WebApplicationFactory runs <c>Program</c> on its own thread: when <c>app.RunAsync()</c> fails it disposes
/// the host, and <c>DeferredHost.StartAsync</c> on the test thread can then surface a bare <see cref="ObjectDisposedException"/>
/// instead of the startup exception (DEF-006). The validator decorator records the exception before the host is disposed,
/// so the cause is observable deterministically.
/// </remarks>
public sealed class StartupValidationProbe
{
    private OptionsValidationException? failure;
    private int validateCalls;

    /// <summary>Validation exception thrown by the host's startup validator, if any.</summary>
    public OptionsValidationException? Failure => Volatile.Read(ref failure);

    /// <summary>Number of times the host invoked startup validation.</summary>
    public int ValidateCalls => Volatile.Read(ref validateCalls);

    /// <summary>Wraps the application's <see cref="IStartupValidator"/> registration (must be called after app registrations, e.g. in ConfigureTestServices).</summary>
    public void Install(IServiceCollection services)
    {
        var original = services.LastOrDefault(d => d.ServiceType == typeof(IStartupValidator))
            ?? throw new InvalidOperationException("No IStartupValidator registered: options are no longer validated on start (ValidateOnStart missing).");
        services.Remove(original);
        services.Add(ServiceDescriptor.Describe(
            typeof(IStartupValidator),
            sp => new RecordingStartupValidator(CreateInner(sp, original), this),
            original.Lifetime));
    }

    private static IStartupValidator CreateInner(IServiceProvider sp, ServiceDescriptor original) =>
        original switch
        {
            { ImplementationInstance: IStartupValidator instance } => instance,
            { ImplementationFactory: { } factory } => (IStartupValidator)factory(sp),
            { ImplementationType: { } type } => (IStartupValidator)ActivatorUtilities.CreateInstance(sp, type),
            _ => throw new InvalidOperationException("Unsupported IStartupValidator registration."),
        };

    private sealed class RecordingStartupValidator(IStartupValidator inner, StartupValidationProbe probe) : IStartupValidator
    {
        public void Validate()
        {
            Interlocked.Increment(ref probe.validateCalls);
            try
            {
                inner.Validate();
            }
            catch (Exception ex) when (Find(ex) is { } validation)
            {
                Volatile.Write(ref probe.failure, validation);
                throw;
            }
        }
    }

    /// <summary>First <see cref="OptionsValidationException"/> in an exception chain (several failing options → AggregateException).</summary>
    public static OptionsValidationException? Find(Exception? exception) => exception switch
    {
        null => null,
        OptionsValidationException validation => validation,
        AggregateException aggregate => aggregate.InnerExceptions.Select(Find).FirstOrDefault(e => e is not null),
        _ => Find(exception.InnerException),
    };
}
