using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace TaskPilot.Domain.Common.Messaging;

/// <summary>
/// Registers every concrete <see cref="IDomainEventHandler{TDomainEvent}"/> of an assembly (ADR 0086). Order is deterministic
/// (full type name, ordinal), and that is the order handlers run in for one event.
/// </summary>
public static class DomainEventHandlerRegistration
{
    private static readonly Type HandlerInterface = typeof(IDomainEventHandler<>);

    /// <summary>
    /// Scans <paramref name="assembly"/> for non-abstract, non-generic classes and registers each closed handler interface they
    /// implement as scoped (a class implementing two handler interfaces is registered for both). Returns the services for chaining.
    /// </summary>
    public static IServiceCollection AddDomainEventHandlers(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);

        var handlers = assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            .OrderBy(t => t.FullName, StringComparer.Ordinal);

        foreach (var handler in handlers)
        {
            var interfaces = handler.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == HandlerInterface)
                .OrderBy(i => i.GetGenericArguments()[0].FullName, StringComparer.Ordinal);

            foreach (var serviceType in interfaces)
            {
                services.AddScoped(serviceType, handler);
            }
        }

        return services;
    }
}
